using DebtAman.Data.Database;
using DebtAman.Data.Models;
using DebtAman.Data.Repositories;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Services;
using Microsoft.Data.Sqlite;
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

    [Fact]
    public async Task EditInvoice_IncreaseAndDecreaseAmount_RecalculatesFifoAllocationsAndBalance()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        Customer customer = await scope.CustomerService.AddAsync(new Customer
        {
            Name = "فؤاد صالح",
            Phone = "777111222",
            CreditLimit = 100000m
        });

        Invoice inv1 = await scope.InvoiceService.AddQuickAsync(new Invoice
        {
            CustomerId = customer.Id,
            Total = 10000m,
            IssueDate = "2026-12-01T10:00:00"
        });
        Invoice inv2 = await scope.InvoiceService.AddQuickAsync(new Invoice
        {
            CustomerId = customer.Id,
            Total = 10000m,
            IssueDate = "2026-12-02T10:00:00"
        });
        await scope.PaymentBondService.AddAsync(new PaymentBond
        {
            CustomerId = customer.Id,
            Amount = 12000m,
            IssueDate = "2026-12-03T10:00:00"
        });

        // خفض الفاتورة الأولى من 10,000 إلى 6,000 يجب أن يرحّل فائض 4,000 إلى الثانية.
        await scope.InvoiceService.UpdateQuickAsync(new Invoice
        {
            Id = inv1.Id,
            CustomerId = customer.Id,
            InvoiceNumber = inv1.InvoiceNumber,
            IssueDate = inv1.IssueDate,
            Total = 6000m,
            Notes = "تعديل تخفيض"
        });

        Assert.Equal(6000m, (await scope.InvoiceService.GetByIdWithItemsAsync(inv1.Id))!.PaidAmount);
        Assert.Equal(6000m, (await scope.InvoiceService.GetByIdWithItemsAsync(inv2.Id))!.PaidAmount);
        Assert.Equal(4000m, (await scope.CustomerService.GetByIdAsync(customer.Id))!.Balance);

        // رفع الفاتورة الأولى إلى 15,000 يجب أن يسحب كامل الـ 12,000 إليها وتعود الثانية إلى 0 مدفوع.
        await scope.InvoiceService.UpdateQuickAsync(new Invoice
        {
            Id = inv1.Id,
            CustomerId = customer.Id,
            InvoiceNumber = inv1.InvoiceNumber,
            IssueDate = inv1.IssueDate,
            Total = 15000m,
            Notes = "تعديل زيادة"
        });

        Assert.Equal(12000m, (await scope.InvoiceService.GetByIdWithItemsAsync(inv1.Id))!.PaidAmount);
        Assert.Equal(0m, (await scope.InvoiceService.GetByIdWithItemsAsync(inv2.Id))!.PaidAmount);
        Assert.Equal(13000m, (await scope.CustomerService.GetByIdAsync(customer.Id))!.Balance);
    }

    [Fact]
    public async Task EditDetailedInvoice_UpdatesItemsTotalAndFifoAllocations()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        Customer customer = await scope.CustomerService.AddAsync(new Customer
        {
            Name = "عادل حسن",
            Phone = "777333444",
            CreditLimit = 100000m
        });

        Invoice inv = await scope.InvoiceService.AddDetailedAsync(new Invoice
        {
            CustomerId = customer.Id,
            IssueDate = "2026-12-01T10:00:00",
            Items =
            [
                new InvoiceItem { ItemName = "أرز", Quantity = 2m, UnitPrice = 3000m },
                new InvoiceItem { ItemName = "سكر", Quantity = 1m, UnitPrice = 2000m }
            ]
        });
        await scope.PaymentBondService.AddAsync(new PaymentBond
        {
            CustomerId = customer.Id,
            Amount = 7000m,
            IssueDate = "2026-12-02T10:00:00"
        });

        // تعديل الأصناف إلى إجمالي 5,000 فقط (دقيق 2×2000 + شاي 1×1000).
        Invoice updated = await scope.InvoiceService.UpdateDetailedAsync(new Invoice
        {
            Id = inv.Id,
            CustomerId = customer.Id,
            InvoiceNumber = inv.InvoiceNumber,
            IssueDate = inv.IssueDate,
            Notes = "تعديل أصناف",
            Items =
            [
                new InvoiceItem { ItemName = "دقيق", Quantity = 2m, UnitPrice = 2000m },
                new InvoiceItem { ItemName = "شاي", Quantity = 1m, UnitPrice = 1000m }
            ]
        });

        Assert.Equal(5000m, updated.Total);

        Invoice? fetched = await scope.InvoiceService.GetByIdWithItemsAsync(inv.Id);
        Assert.NotNull(fetched);
        Assert.Equal(5000m, fetched!.Total);
        Assert.Equal(5000m, fetched.PaidAmount);
        Assert.Equal(2, fetched.Items!.Count);
        Assert.Contains(fetched.Items, i => i.ItemName == "دقيق" && i.Quantity == 2m && i.UnitPrice == 2000m);
        Assert.Contains(fetched.Items, i => i.ItemName == "شاي" && i.Quantity == 1m && i.UnitPrice == 1000m);
        Assert.Equal(-2000m, (await scope.CustomerService.GetByIdAsync(customer.Id))!.Balance);
    }

    [Fact]
    public async Task EditPaymentBond_IncreaseAndDecreaseAmount_RecalculatesFifoAllocationsAndBalance()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        Customer customer = await scope.CustomerService.AddAsync(new Customer
        {
            Name = "منصور عبدالله",
            Phone = "777555666",
            CreditLimit = 100000m
        });

        Invoice inv1 = await scope.InvoiceService.AddQuickAsync(new Invoice
        {
            CustomerId = customer.Id,
            Total = 10000m,
            IssueDate = "2026-12-01T10:00:00"
        });
        Invoice inv2 = await scope.InvoiceService.AddQuickAsync(new Invoice
        {
            CustomerId = customer.Id,
            Total = 10000m,
            IssueDate = "2026-12-02T10:00:00"
        });
        PaymentBond bond = await scope.PaymentBondService.AddAsync(new PaymentBond
        {
            CustomerId = customer.Id,
            Amount = 15000m,
            IssueDate = "2026-12-03T10:00:00"
        });

        // خفض السند إلى 8,000.
        PaymentBond lowered = await scope.PaymentBondService.UpdateAsync(new PaymentBond
        {
            Id = bond.Id,
            CustomerId = customer.Id,
            BondNumber = bond.BondNumber,
            IssueDate = bond.IssueDate,
            Amount = 8000m,
            Notes = "تصحيح مبلغ السند"
        });

        Assert.Equal(8000m, lowered.AllocatedAmount);
        Assert.Equal(8000m, (await scope.InvoiceService.GetByIdWithItemsAsync(inv1.Id))!.PaidAmount);
        Assert.Equal(0m, (await scope.InvoiceService.GetByIdWithItemsAsync(inv2.Id))!.PaidAmount);
        Assert.Equal(12000m, (await scope.CustomerService.GetByIdAsync(customer.Id))!.Balance);

        // رفع السند إلى 22,000 (فائض 2,000 رصيد دائن للعميل).
        PaymentBond raised = await scope.PaymentBondService.UpdateAsync(new PaymentBond
        {
            Id = bond.Id,
            CustomerId = customer.Id,
            BondNumber = bond.BondNumber,
            IssueDate = bond.IssueDate,
            Amount = 22000m,
            Notes = "تحديث مبلغ السند"
        });

        Assert.Equal(20000m, raised.AllocatedAmount);
        Assert.Equal(10000m, (await scope.InvoiceService.GetByIdWithItemsAsync(inv1.Id))!.PaidAmount);
        Assert.Equal(10000m, (await scope.InvoiceService.GetByIdWithItemsAsync(inv2.Id))!.PaidAmount);
        Assert.Equal(-2000m, (await scope.CustomerService.GetByIdAsync(customer.Id))!.Balance);
    }

    [Fact]
    public async Task EditInvoiceNotesOnly_PreservesExistingAllocationsAndBalance()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        Customer customer = await scope.CustomerService.AddAsync(new Customer
        {
            Name = "جمال ناصر",
            Phone = "777888999",
            CreditLimit = 100000m
        });

        Invoice inv = await scope.InvoiceService.AddQuickAsync(new Invoice
        {
            CustomerId = customer.Id,
            Total = 10000m,
            Notes = "ملاحظة قديمة",
            IssueDate = "2026-12-01T10:00:00"
        });
        await scope.PaymentBondService.AddAsync(new PaymentBond
        {
            CustomerId = customer.Id,
            Amount = 6000m,
            IssueDate = "2026-12-02T10:00:00"
        });

        await scope.InvoiceService.UpdateQuickAsync(new Invoice
        {
            Id = inv.Id,
            CustomerId = customer.Id,
            InvoiceNumber = inv.InvoiceNumber,
            IssueDate = inv.IssueDate,
            Total = 10000m,
            Notes = "ملاحظة محدّثة"
        });

        Invoice? fetched = await scope.InvoiceService.GetByIdWithItemsAsync(inv.Id);
        Assert.Equal("ملاحظة محدّثة", fetched!.Notes);
        Assert.Equal(6000m, fetched.PaidAmount);
        Assert.Equal(4000m, (await scope.CustomerService.GetByIdAsync(customer.Id))!.Balance);
    }

    [Fact]
    public async Task LegacyDatabaseMigration_AddsAccountTypeColumn_AndKeepsExistingCustomersAsCustomer()
    {
        string tempDbPath = Path.Combine(Path.GetTempPath(), $"debtaman_legacy_{Guid.NewGuid():N}.db");
        try
        {
            var factory = new SqliteConnectionFactory(tempDbPath);

            // نحاكي قاعدة بيانات قديمة من الإصدار 1.0 بدون عمود AccountType في جدول Customers.
            await using (SqliteConnection conn = await factory.CreateOpenConnectionAsync())
            {
                await using SqliteCommand cmd = conn.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE "Customers" (
                      "id" TEXT PRIMARY KEY,
                      "Name" TEXT NOT NULL,
                      "Phone" TEXT,
                      "CreditLimit" INTEGER DEFAULT 0,
                      "IsDeleted" BOOLEAN NOT NULL DEFAULT 0,
                      "CreatedAt" TEXT NOT NULL DEFAULT '',
                      "UpdatedAt" TEXT NOT NULL DEFAULT ''
                    );
                    INSERT INTO "Customers" ("id", "Name", "Phone", "CreditLimit", "IsDeleted", "CreatedAt", "UpdatedAt")
                    VALUES ('legacy-cust-1', 'عميل قديم', '771000111', 50000, 0, '2026-01-01T10:00:00', '2026-01-01T10:00:00');
                    """;
                await cmd.ExecuteNonQueryAsync();
            }

            // نشغّل التهيئة التلقائية للقاعدة (كما يحدث عند تثبيت التحديث فوق النسخة القديمة).
            var initializer = new DatabaseInitializer(factory);
            await initializer.InitializeAsync();

            var customerRepo = new CustomerRepository(factory);
            var invoiceRepo = new InvoiceRepository(factory);

            // نتأكد أن العميل القديم ما زال موجودًا ومصنّفًا كعميل (Customer = 0).
            Customer? legacyCustomer = await customerRepo.GetByIdAsync("legacy-cust-1");
            Assert.NotNull(legacyCustomer);
            Assert.Equal("عميل قديم", legacyCustomer!.Name);
            Assert.Equal(CustomerAccountType.Customer, legacyCustomer.AccountType);

            // نضيف موردًا جديدًا بفاتورة ونتأكد أنه معزول عن قائمة العملاء وعن تقرير ديون العملاء.
            var supplier = new Customer
            {
                Id = Guid.NewGuid().ToString(),
                Name = "مورد الجملة",
                Phone = "772000222",
                CreditLimit = 0m,
                AccountType = CustomerAccountType.Supplier,
                CreatedAt = "2026-12-25T10:00:00",
                UpdatedAt = "2026-12-25T10:00:00"
            };
            await customerRepo.AddAsync(supplier);
            await invoiceRepo.AddQuickAsync(new Invoice
            {
                Id = Guid.NewGuid().ToString(),
                CustomerId = supplier.Id,
                Total = 25000m,
                IssueDate = "2026-12-25T10:05:00"
            });

            Assert.Equal(1, await customerRepo.GetActiveCountAsync(CustomerAccountType.Customer));
            Assert.Equal(1, await customerRepo.GetActiveCountAsync(CustomerAccountType.Supplier));

            List<Customer> debtorsReport = await customerRepo.GetAllDebtorsForReportAsync();
            Assert.DoesNotContain(debtorsReport, c => c.Id == supplier.Id);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(tempDbPath))
            {
                File.Delete(tempDbPath);
            }
        }
    }

    [Fact]
    public async Task AddInvoiceOrBond_RoundingToZero_IsRejected()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        Customer customer = await scope.CustomerService.AddAsync(new Customer
        {
            Name = "حساب اختبار التقريب",
            Phone = "770001122",
            CreditLimit = 0m
        });

        await Assert.ThrowsAsync<ArgumentException>(() => scope.InvoiceService.AddQuickAsync(new Invoice
        {
            CustomerId = customer.Id,
            Total = 0.4m
        }));

        await Assert.ThrowsAsync<ArgumentException>(() => scope.InvoiceService.AddDetailedAsync(new Invoice
        {
            CustomerId = customer.Id,
            Items = [new InvoiceItem { ItemName = "بهار", Quantity = 1m, UnitPrice = 0.4m }]
        }));

        await Assert.ThrowsAsync<ArgumentException>(() => scope.PaymentBondService.AddAsync(new PaymentBond
        {
            CustomerId = customer.Id,
            Amount = 0.4m
        }));
    }

    [Fact]
    public void SupplierMessagesAndLabels_UseConsistentSupplierWording()
    {
        var templateService = new MessageTemplateService();

        var supplierBond = new TransactionItem
        {
            Type = TransactionType.PaymentBond,
            AccountType = CustomerAccountType.Supplier,
            CustomerName = "مورد الأغذية",
            Number = 12,
            Amount = 50000m,
            IssueDate = "2026-12-25T10:00:00"
        };
        string receiptMsg = templateService.FormatReceiptMessage(null, supplierBond, "بقالة الخير");
        Assert.Contains("تم تسديد دفعة مالية", receiptMsg, StringComparison.Ordinal);
        Assert.Contains("المبلغ المسدّد", receiptMsg, StringComparison.Ordinal);

        var supplierInvoice = new TransactionItem
        {
            Type = TransactionType.Invoice,
            AccountType = CustomerAccountType.Supplier,
            CustomerName = "مورد الأغذية",
            Number = 7,
            Amount = 20000m,
            SettledAmount = 5000m,
            IssueDate = "2026-12-25T10:00:00",
            IsDetailed = false
        };
        string invoiceMsg = templateService.FormatInvoiceMessage(null, supplierInvoice, null, "بقالة الخير");
        Assert.Contains("تم تسجيل فاتورة مشتريات", invoiceMsg, StringComparison.Ordinal);

        Assert.Equal("مسدّد بالكامل", AccountTypeLabels.BalanceStatusLabel(0m, CustomerAccountType.Supplier));
        Assert.Equal("مسدّد بالكامل", AccountTypeLabels.BalanceStatusLabel(0m, CustomerAccountType.Customer));
        Assert.Equal("له", AccountTypeLabels.BalanceDirectionWord(1000m, CustomerAccountType.Supplier));
        Assert.Equal("عليه", AccountTypeLabels.BalanceDirectionWord(-1000m, CustomerAccountType.Supplier));
    }

    [Fact]
    public async Task AddDetailedInvoice_FractionalUnderOneUsesDirectPrice_AndOneOrMoreMultiplies()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        Customer customer = await scope.CustomerService.AddAsync(new Customer
        {
            Name = "عميل اختبار الكسور",
            Phone = "770009988",
            CreditLimit = 0m
        });

        Invoice saved = await scope.InvoiceService.AddDetailedAsync(new Invoice
        {
            CustomerId = customer.Id,
            Items =
            [
                new InvoiceItem { ItemName = "طماطم", Quantity = 0.25m, UnitPrice = 300m },
                new InvoiceItem { ItemName = "سكر", Quantity = 0.5m, UnitPrice = 500m },
                new InvoiceItem { ItemName = "أرز", Quantity = 1.5m, UnitPrice = 1000m },
                new InvoiceItem { ItemName = "زيت", Quantity = 2m, UnitPrice = 1000m }
            ]
        });

        // 300 + 500 + (1.5 × 1000 = 1500) + (2 × 1000 = 2000) = 4300
        Assert.Equal(4300m, saved.Total);

        Invoice? fetched = await scope.InvoiceService.GetByIdWithItemsAsync(saved.Id);
        Assert.NotNull(fetched);
        Assert.Contains(fetched!.Items!, i => i.ItemName == "طماطم" && i.Quantity == 0.25m && i.UnitPrice == 300m);
        Assert.Equal("0.25 = 300 ر.ي", InvoiceItemCalculator.FormatLineOperation(0.25m, 300m));
        Assert.Equal("1.5 × 1,000 = 1,500 ر.ي", InvoiceItemCalculator.FormatLineOperation(1.5m, 1000m));
        Assert.Equal("طماطم (0.25=300)", InvoiceItemCalculator.FormatPdfItemSummary("طماطم", 0.25m, 300m));
    }

    [Fact]
    public async Task GetLastClosureRange_MultipleCyclesSameDayAndOverpayment_ReturnsExactBalance()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        Customer customer = await scope.CustomerService.AddAsync(new Customer
        {
            Name = "حساب اختبار الإقفال",
            Phone = "770011223",
            CreditLimit = 0m
        });

        // الدورة 1 (أُقفلت في 2026-11-01).
        await scope.InvoiceService.AddQuickAsync(new Invoice { CustomerId = customer.Id, Total = 5000m, IssueDate = "2026-10-20T10:00:00" });
        await scope.PaymentBondService.AddAsync(new PaymentBond { CustomerId = customer.Id, Amount = 5000m, IssueDate = "2026-11-01T10:00:00" });

        // الدورة 2 (أُقفلت في 2026-12-01 الساعة 10:00).
        await scope.InvoiceService.AddQuickAsync(new Invoice { CustomerId = customer.Id, Total = 8000m, IssueDate = "2026-11-15T10:00:00" });
        await scope.PaymentBondService.AddAsync(new PaymentBond { CustomerId = customer.Id, Amount = 8000m, IssueDate = "2026-12-01T10:00:00" });

        // الدورة 3 (تبدأ في نفس يوم الإقفال الساعة 15:00 + سداد بالزيادة + فاتورة أخيرة).
        await scope.InvoiceService.AddQuickAsync(new Invoice { CustomerId = customer.Id, Total = 4000m, IssueDate = "2026-12-01T15:00:00" });
        await scope.PaymentBondService.AddAsync(new PaymentBond { CustomerId = customer.Id, Amount = 6000m, IssueDate = "2026-12-05T10:00:00" }); // رصيد = -2,000 (له فلوس)
        await scope.InvoiceService.AddQuickAsync(new Invoice { CustomerId = customer.Id, Total = 3500m, IssueDate = "2026-12-10T10:00:00" }); // رصيد نهائي = +1,500

        var range = await scope.TransactionService.GetLastClosureRangeAsync(customer.Id);
        Assert.NotNull(range);
        Assert.True(range!.HasPreviousClosure);
        Assert.False(range.IsCurrentlySettled);
        Assert.Equal(new DateTime(2026, 12, 1), range.FromDate);
        Assert.Equal(new DateTime(2026, 12, 10), range.ToDate);

        List<TransactionItem> rows = await scope.TransactionService.GetCustomerStatementForExportAsync(new TransactionQuery
        {
            CustomerId = customer.Id,
            FromDate = range.FromDate,
            ToDate = range.ToDate,
            AfterIssueDate = range.AfterIssueDate,
            AfterTypeCode = range.AfterTypeCode,
            AfterNumber = range.AfterNumber,
            AfterId = range.AfterId
        });

        Assert.Equal(3, rows.Count);
        decimal totalInv = rows.Where(r => r.Type == TransactionType.Invoice).Sum(r => r.Amount);
        decimal totalPay = rows.Where(r => r.Type == TransactionType.PaymentBond).Sum(r => r.Amount);
        Assert.Equal(1500m, totalInv - totalPay);

        // الآن لو أُقفل الحساب بالكامل (الرصيد = 0) يجب أن يعرض آخر دورة كاملة فقط (4 حركات) وصافيها 0.
        await scope.PaymentBondService.AddAsync(new PaymentBond { CustomerId = customer.Id, Amount = 1500m, IssueDate = "2026-12-15T10:00:00" });
        var settledRange = await scope.TransactionService.GetLastClosureRangeAsync(customer.Id);
        Assert.NotNull(settledRange);
        Assert.True(settledRange!.HasPreviousClosure);
        Assert.True(settledRange.IsCurrentlySettled);

        List<TransactionItem> settledRows = await scope.TransactionService.GetCustomerStatementForExportAsync(new TransactionQuery
        {
            CustomerId = customer.Id,
            FromDate = settledRange.FromDate,
            ToDate = settledRange.ToDate,
            AfterIssueDate = settledRange.AfterIssueDate,
            AfterTypeCode = settledRange.AfterTypeCode,
            AfterNumber = settledRange.AfterNumber,
            AfterId = settledRange.AfterId
        });

        Assert.Equal(4, settledRows.Count);
        decimal sInv = settledRows.Where(r => r.Type == TransactionType.Invoice).Sum(r => r.Amount);
        decimal sPay = settledRows.Where(r => r.Type == TransactionType.PaymentBond).Sum(r => r.Amount);
        Assert.Equal(0m, sInv - sPay);
    }

    [Fact]
    public async Task SearchItemSuggestions_ReturnsMatchingNamesWithLatestPriceOrderedByFrequency()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        Customer customer = await scope.CustomerService.AddAsync(new Customer
        {
            Name = "عميل اختبار الاقتراحات",
            Phone = "770022334",
            CreditLimit = 0m
        });

        await scope.InvoiceService.AddDetailedAsync(new Invoice
        {
            CustomerId = customer.Id,
            Items =
            [
                new InvoiceItem { ItemName = "طماطم بلدي", Quantity = 1m, UnitPrice = 400m },
                new InvoiceItem { ItemName = "طحين أبيض", Quantity = 1m, UnitPrice = 1800m }
            ]
        });

        await scope.InvoiceService.AddDetailedAsync(new Invoice
        {
            CustomerId = customer.Id,
            Items =
            [
                new InvoiceItem { ItemName = "طماطم بلدي", Quantity = 1m, UnitPrice = 550m }
            ]
        });

        List<(string ItemName, decimal LastUnitPrice)> suggestions = await scope.InvoiceService.SearchItemSuggestionsAsync("ط");
        Assert.Equal(2, suggestions.Count);
        Assert.Equal("طماطم بلدي", suggestions[0].ItemName);
        Assert.Equal(550m, suggestions[0].LastUnitPrice);
        Assert.Equal("طحين أبيض", suggestions[1].ItemName);
        Assert.Equal(1800m, suggestions[1].LastUnitPrice);

        List<(string ItemName, decimal LastUnitPrice)> empty = await scope.InvoiceService.SearchItemSuggestionsAsync("   ");
        Assert.Empty(empty);
    }
}
