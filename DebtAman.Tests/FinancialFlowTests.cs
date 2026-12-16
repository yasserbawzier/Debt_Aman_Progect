using DebtAman.Data.Models;
using Xunit;

namespace DebtAman.Tests;

/// <summary>
/// اختبارات المنطق المالي: الفواتير السريعة والتفصيلية، توزيع سندات القبض (FIFO)، الرصيد، ومنع التضارب المتزامن.
/// </summary>
public class FinancialFlowTests
{
    [Fact]
    public async Task QuickAndDetailedInvoices_AndFifoPaymentBond_CalculateExactBalances()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        Customer customer = await scope.CustomerService.AddAsync(new Customer
        {
            Name = "محمد أحمد",
            Phone = "771234567",
            CreditLimit = 100000m
        });

        // فاتورة سريعة بقيمة 10,000 وفاتورة تفصيلية بقيمة (2 × 3,500) + (1 × 3,000) = 10,000.
        Invoice inv1 = await scope.InvoiceService.AddQuickAsync(new Invoice
        {
            CustomerId = customer.Id,
            Total = 10000m,
            Notes = "فاتورة سريعة"
        });

        Invoice inv2 = await scope.InvoiceService.AddDetailedAsync(new Invoice
        {
            CustomerId = customer.Id,
            Notes = "فاتورة تفصيلية",
            Items =
            [
                new InvoiceItem { ItemName = "أرز", Quantity = 2m, UnitPrice = 3500m },
                new InvoiceItem { ItemName = "سكر", Quantity = 1m, UnitPrice = 3000m }
            ]
        });

        Assert.Equal(10000m, inv2.Total);
        Assert.Equal(inv1.InvoiceNumber + 1, inv2.InvoiceNumber);

        // سند قبض بقيمة 15,000 يجب أن يسدد الفاتورة الأولى بالكامل (10,000) وجزءًا من الثانية (5,000).
        PaymentBond bond = await scope.PaymentBondService.AddAsync(new PaymentBond
        {
            CustomerId = customer.Id,
            Amount = 15000m,
            Notes = "دفعة نقدية"
        });

        Assert.Equal(15000m, bond.AllocatedAmount);

        Customer refreshed = await GetCustomerByIdAsync(scope, customer.Id);
        Assert.Equal(5000m, refreshed.Balance);

        Invoice? refreshedInv1 = await scope.InvoiceService.GetByIdWithItemsAsync(inv1.Id);
        Invoice? refreshedInv2 = await scope.InvoiceService.GetByIdWithItemsAsync(inv2.Id);
        Assert.Equal(10000m, refreshedInv1!.PaidAmount);
        Assert.Equal(5000m, refreshedInv2!.PaidAmount);
    }

    [Fact]
    public async Task OverpaymentCreditBalance_AutoAllocatesToNextInvoice()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        Customer customer = await scope.CustomerService.AddAsync(new Customer
        {
            Name = "سالم خالد",
            Phone = "772345678",
            CreditLimit = 50000m
        });

        // سداد مقدم بقيمة 8,000 (رصيد دائن للعميل -8,000).
        await scope.PaymentBondService.AddAsync(new PaymentBond
        {
            CustomerId = customer.Id,
            Amount = 8000m
        });

        // فاتورة جديدة بقيمة 5,000 يجب أن تُسدّد تلقائيًا بالكامل من الرصيد الدائن ويبقى للعميل -3,000.
        Invoice invoice = await scope.InvoiceService.AddQuickAsync(new Invoice
        {
            CustomerId = customer.Id,
            Total = 5000m
        });

        Invoice? refreshedInv = await scope.InvoiceService.GetByIdWithItemsAsync(invoice.Id);
        Customer refreshedCustomer = await GetCustomerByIdAsync(scope, customer.Id);

        Assert.Equal(5000m, refreshedInv!.PaidAmount);
        Assert.Equal(-3000m, refreshedCustomer.Balance);
    }

    [Fact]
    public async Task ConcurrentPaymentBonds_DoNotDuplicateNumbersOrOverAllocateInvoice()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        Customer customer = await scope.CustomerService.AddAsync(new Customer
        {
            Name = "علي عبدالله",
            Phone = "773456789",
            CreditLimit = 50000m
        });

        Invoice invoice = await scope.InvoiceService.AddQuickAsync(new Invoice
        {
            CustomerId = customer.Id,
            Total = 5000m
        });

        // نحاكي حفظ سندين بالتوازي بقيمة 4,000 لكل منهما على فاتورة قيمتها 5,000.
        Task<PaymentBond> task1 = scope.PaymentBondService.AddAsync(new PaymentBond { CustomerId = customer.Id, Amount = 4000m });
        Task<PaymentBond> task2 = scope.PaymentBondService.AddAsync(new PaymentBond { CustomerId = customer.Id, Amount = 4000m });
        PaymentBond[] bonds = await Task.WhenAll(task1, task2);

        // يجب أن تكون أرقام السندات مختلفة، ولا يتجاوز المسدّد في الفاتورة قيمتها (5,000).
        Assert.NotEqual(bonds[0].BondNumber, bonds[1].BondNumber);

        Invoice? refreshedInvoice = await scope.InvoiceService.GetByIdWithItemsAsync(invoice.Id);
        Customer refreshedCustomer = await GetCustomerByIdAsync(scope, customer.Id);
        Assert.Equal(5000m, refreshedInvoice!.PaidAmount);
        Assert.Equal(-3000m, refreshedCustomer.Balance);
    }

    private static async Task<Customer> GetCustomerByIdAsync(TestDatabaseScope scope, string customerId)
    {
        List<Customer> customers = await scope.CustomerService.GetPagedAsync(1, 100);
        return customers.Single(c => c.Id == customerId);
    }

    [Fact]
    public async Task SoftDeleteInvoiceAndBond_RecalculatesCustomerBalanceAccurately()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        Customer customer = await scope.CustomerService.AddAsync(new Customer
        {
            Name = "فهد عمر",
            Phone = "775678901",
            CreditLimit = 80000m
        });

        Invoice inv = await scope.InvoiceService.AddQuickAsync(new Invoice { CustomerId = customer.Id, Total = 20000m });
        PaymentBond bond = await scope.PaymentBondService.AddAsync(new PaymentBond { CustomerId = customer.Id, Amount = 7000m });

        // بعد فاتورة 20,000 وسند 7,000 يجب أن يكون الرصيد 13,000.
        Assert.Equal(13000m, (await GetCustomerByIdAsync(scope, customer.Id)).Balance);

        // حذف السند يعيد الرصيد إلى 20,000 ويصفّر المسدّد من الفاتورة.
        await scope.PaymentBondService.SoftDeleteAsync(bond.Id);
        Assert.Equal(20000m, (await GetCustomerByIdAsync(scope, customer.Id)).Balance);
        Assert.Equal(0m, (await scope.InvoiceService.GetByIdWithItemsAsync(inv.Id))!.PaidAmount);

        // حذف الفاتورة يعيد الرصيد إلى 0.
        await scope.InvoiceService.SoftDeleteAsync(inv.Id);
        Assert.Equal(0m, (await GetCustomerByIdAsync(scope, customer.Id)).Balance);
    }

    [Fact]
    public async Task ConcurrentInvoices_DoNotDuplicateNumbers()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        Customer customer = await scope.CustomerService.AddAsync(new Customer
        {
            Name = "ناصر سعيد",
            Phone = "776789012",
            CreditLimit = 100000m
        });

        Task<Invoice> invTask1 = scope.InvoiceService.AddQuickAsync(new Invoice { CustomerId = customer.Id, Total = 2000m });
        Task<Invoice> invTask2 = scope.InvoiceService.AddQuickAsync(new Invoice { CustomerId = customer.Id, Total = 3000m });
        Invoice[] invoices = await Task.WhenAll(invTask1, invTask2);

        Assert.NotEqual(invoices[0].InvoiceNumber, invoices[1].InvoiceNumber);
        Assert.Equal(5000m, (await GetCustomerByIdAsync(scope, customer.Id)).Balance);
    }

    [Fact]
    public async Task CreditLimitWarning_TriggersOnlyWhenExceeded()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        var customer = new Customer { Name = "خالد عمر", Balance = 90000m, CreditLimit = 100000m };

        Assert.Null(scope.InvoiceService.BuildCreditLimitWarningMessage(customer, 10000m));
        Assert.NotNull(scope.InvoiceService.BuildCreditLimitWarningMessage(customer, 15000m));
    }
}
