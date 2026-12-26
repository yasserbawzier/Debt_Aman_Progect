using DebtAman.Data.Models;
using DebtAman.Logic.Models;
using DebtAman.Logic.Services;
using Xunit;

namespace DebtAman.Tests;

/// <summary>
/// اختبارات تقسيم كشف حساب العميل PDF إلى أجزاء مستقلة بحد أقصى 7 صفحات لكل ملف لتفادي حد أندرويد (10 صفحات).
/// </summary>
public class StatementPdfTests
{
    [Fact]
    public void BuildStatementParts_SmallStatement_ProducesSinglePartWithinAndroidLimit()
    {
        var service = new StatementPdfService();
        StatementPdfData data = CreateSampleStatementData(transactionCount: 10);

        List<StatementPdfPart> parts = service.BuildStatementParts(data, "محمد_أحمد");

        Assert.Single(parts);
        Assert.Equal(1, parts[0].PageCount);
        Assert.Single(parts[0].HtmlBatches);
        Assert.Contains("كشف حساب", parts[0].FullHtml, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildStatementParts_LargeStatement300Transactions_SplitsIntoIndependent7PageMaxFiles()
    {
        var service = new StatementPdfService();
        StatementPdfData data = CreateSampleStatementData(transactionCount: 300);

        List<StatementPdfPart> parts = service.BuildStatementParts(data, "سالم_خالد");

        // 300 حركة ÷ 105 حركة للملف = 3 ملفات مستقلة (105 + 105 + 90).
        Assert.Equal(3, parts.Count);
        foreach (StatementPdfPart part in parts)
        {
            Assert.InRange(part.PageCount, 1, 7);
            Assert.InRange(part.HtmlBatches.Count, 1, 2);
            Assert.Contains($"الجزء {part.PartNumber} من 3", part.FullHtml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void FormatInvoiceMessage_QuickInvoice_HasCleanMultiLineLayout()
    {
        var service = new MessageTemplateService();
        var invoice = new TransactionItem
        {
            Id = Guid.NewGuid().ToString(),
            Type = TransactionType.Invoice,
            Number = 105,
            CustomerName = "محمد أحمد",
            Amount = 15000m,
            SettledAmount = 5000m,
            IssueDate = "2026-12-14T12:00:00",
            Notes = "مقاضي اليوم"
        };

        string message = service.FormatInvoiceMessage(null, invoice, null, "بقالة الخير");

        Assert.Contains("• رقم الفاتورة: #INV-105\n", message, StringComparison.Ordinal);
        Assert.Contains("• الإجمالي: 15,000 ر.ي\n", message, StringComparison.Ordinal);
        Assert.Contains("• المتبقي: 10,000 ر.ي", message, StringComparison.Ordinal);
        Assert.Contains("ملاحظة: مقاضي اليوم", message, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatReceiptAndCustomerMessages_HaveCleanMultiLineLayout()
    {
        var service = new MessageTemplateService();
        var bond = new TransactionItem
        {
            Id = Guid.NewGuid().ToString(),
            Type = TransactionType.PaymentBond,
            Number = 202,
            CustomerName = "سالم خالد",
            Amount = 8000m,
            IssueDate = "2026-12-14T14:00:00",
            Notes = "دفعة نقدية"
        };
        var customer = new Customer
        {
            Id = Guid.NewGuid().ToString(),
            Name = "سالم خالد",
            Balance = 12000m
        };

        string receiptMsg = service.FormatReceiptMessage(null, bond, "بقالة الخير");
        string customerMsg = service.FormatCustomerMessage(null, customer, "بقالة الخير");

        Assert.Contains("• رقم السند: #RC-202\n", receiptMsg, StringComparison.Ordinal);
        Assert.Contains("• المبلغ المستلم: 8,000 ر.ي\n", receiptMsg, StringComparison.Ordinal);
        Assert.Contains("ملاحظة: دفعة نقدية", receiptMsg, StringComparison.Ordinal);

        Assert.Contains("• الحالة: عليك رصيد\n", customerMsg, StringComparison.Ordinal);
        Assert.Contains("• المبلغ: 12,000 ر.ي", customerMsg, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatSupplierMessage_InvertsBalanceStatusPhrase()
    {
        var service = new MessageTemplateService();
        var supplierWithCredit = new Customer
        {
            Id = Guid.NewGuid().ToString(),
            Name = "مورد الخير",
            AccountType = CustomerAccountType.Supplier,
            Balance = 12000m
        };
        var supplierOwingUs = new Customer
        {
            Id = Guid.NewGuid().ToString(),
            Name = "مورد الخير",
            AccountType = CustomerAccountType.Supplier,
            Balance = -5000m
        };

        string creditMsg = service.FormatCustomerMessage(null, supplierWithCredit, "بقالة الخير");
        string debtMsg = service.FormatCustomerMessage(null, supplierOwingUs, "بقالة الخير");

        Assert.Contains("• الحالة: لك رصيد\n", creditMsg, StringComparison.Ordinal);
        Assert.Contains("• الحالة: عليك رصيد\n", debtMsg, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatInvoiceMessage_DetailedInvoice_ListsTwoLineItemsBeforeTotals()
    {
        var service = new MessageTemplateService();
        var invoice = new TransactionItem
        {
            Id = Guid.NewGuid().ToString(),
            Type = TransactionType.Invoice,
            Number = 108,
            CustomerName = "علي عبدالله",
            Amount = 10000m,
            SettledAmount = 2000m,
            IssueDate = "2026-12-14T15:00:00",
            IsDetailed = true
        };
        var items = new List<InvoiceItem>
        {
            new() { ItemName = "أرز", Quantity = 2m, UnitPrice = 3500m },
            new() { ItemName = "سكر", Quantity = 1m, UnitPrice = 3000m }
        };

        string message = service.FormatInvoiceMessage(null, invoice, items, "بقالة الخير");

        int itemsIndex = message.IndexOf("الأصناف:", StringComparison.Ordinal);
        int summaryIndex = message.IndexOf("الملخص المالي:", StringComparison.Ordinal);

        Assert.True(itemsIndex >= 0 && summaryIndex > itemsIndex);
        Assert.Contains("• أرز", message, StringComparison.Ordinal);
        Assert.Contains("2 × 3,500 = 7,000 ر.ي", message, StringComparison.Ordinal);
        Assert.Contains("• الإجمالي: 10,000 ر.ي", message, StringComparison.Ordinal);
        Assert.Contains("• المدفوع: 2,000 ر.ي", message, StringComparison.Ordinal);
        Assert.Contains("• المتبقي: 8,000 ر.ي", message, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildStatementPdfParts_SupplierMultiPart_PreservesSupplierLabelsAndDirection()
    {
        var service = new StatementPdfService();
        StatementPdfData data = CreateSampleStatementData(120);
        data.AccountType = CustomerAccountType.Supplier;

        List<StatementPdfPart> parts = service.BuildStatementParts(data, "مورد_تجريبي");

        Assert.Equal(2, parts.Count);
        foreach (StatementPdfPart part in parts)
        {
            Assert.Contains("بيانات المورد", part.FullHtml, StringComparison.Ordinal);
            Assert.DoesNotContain("بيانات العميل", part.FullHtml, StringComparison.Ordinal);
            Assert.Contains("الرصيد المستحق للمورد", part.FullHtml, StringComparison.Ordinal);
            Assert.Contains("له</td>", part.FullHtml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void BuildStatementPdfParts_SupplierSinglePart_UsesSupplierStatementTitle()
    {
        var service = new StatementPdfService();
        StatementPdfData data = CreateSampleStatementData(5);
        data.AccountType = CustomerAccountType.Supplier;

        List<StatementPdfPart> parts = service.BuildStatementParts(data, "مورد_تجريبي");

        Assert.Single(parts);
        Assert.Equal("كشف حساب المورد", parts[0].DisplayTitle);
    }

    [Fact]
    public void BuildStatementHtml_UnpaidOnlyWithPartialPayment_ShowsPaidColumnAndAccurateRunningBalance()
    {
        var service = new StatementPdfService();
        var data = new StatementPdfData
        {
            StoreName = "بقالة الخير",
            CustomerName = "أحمد سالم",
            IsUnpaidOnly = true,
            Transactions =
            [
                new TransactionItem
                {
                    Id = Guid.NewGuid().ToString(),
                    Type = TransactionType.Invoice,
                    Number = 101,
                    Amount = 10000m,
                    SettledAmount = 4000m,
                    IssueDate = "2026-11-10T10:00:00",
                    CustomerName = "أحمد سالم"
                },
                new TransactionItem
                {
                    Id = Guid.NewGuid().ToString(),
                    Type = TransactionType.Invoice,
                    Number = 102,
                    Amount = 5000m,
                    SettledAmount = 0m,
                    IssueDate = "2026-11-12T10:00:00",
                    CustomerName = "أحمد سالم"
                }
            ],
            TotalInvoices = 15000m,
            TotalPayments = 4000m,
            NetBalance = 11000m
        };

        string html = service.BuildStatementHtml(data);

        Assert.Contains("المسدّد", html, StringComparison.Ordinal);
        Assert.Contains("4,000 ر.ي", html, StringComparison.Ordinal);
        Assert.Contains("6,000 ر.ي عليه", html, StringComparison.Ordinal);
        Assert.Contains("11,000 ر.ي عليه", html, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatStatementTextMessage_SupportsCustomerSupplierUnpaidAndTruncatesLongLists()
    {
        var templateService = new MessageTemplateService();
        StatementPdfData supplierData = CreateSampleStatementData(30);
        supplierData.AccountType = CustomerAccountType.Supplier;
        supplierData.CustomerName = "مورد الخير";
        supplierData.IsUnpaidOnly = false;

        string supplierMsg = templateService.FormatStatementTextMessage(null, supplierData);
        Assert.Contains("مرحباً مورد الخير", supplierMsg, StringComparison.Ordinal);
        Assert.Contains("إجمالي الفواتير", supplierMsg, StringComparison.Ordinal);
        Assert.Contains("إجمالي السداد", supplierMsg, StringComparison.Ordinal);
        Assert.Contains("لك رصيد", supplierMsg, StringComparison.Ordinal);
        Assert.DoesNotContain("الحركات:", supplierMsg, StringComparison.Ordinal);
        Assert.DoesNotContain("#INV-", supplierMsg, StringComparison.Ordinal);

        string customWithTransactions = templateService.FormatStatementTextMessage(
            MessageTemplateService.LegacySupplierStatementTemplate,
            supplierData);
        Assert.Contains("... وعدد 5 حركة أقدم", customWithTransactions, StringComparison.Ordinal);

        var unpaidData = new StatementPdfData
        {
            StoreName = "بقالة الخير",
            CustomerName = "خالد علي",
            AccountType = CustomerAccountType.Customer,
            IsUnpaidOnly = true,
            Transactions =
            [
                new TransactionItem
                {
                    Type = TransactionType.Invoice,
                    Number = 201,
                    Amount = 10000m,
                    SettledAmount = 3000m,
                    IssueDate = "2026-12-01T10:00:00",
                    CustomerName = "خالد علي"
                }
            ],
            TotalInvoices = 10000m,
            TotalPayments = 3000m,
            NetBalance = 7000m
        };

        string unpaidMsg = templateService.FormatStatementTextMessage(null, unpaidData);
        Assert.Contains("الفواتير غير المسددة", unpaidMsg, StringComparison.Ordinal);
        Assert.Contains("10,000", unpaidMsg, StringComparison.Ordinal);
        Assert.Contains("3,000", unpaidMsg, StringComparison.Ordinal);
        Assert.Contains("7,000", unpaidMsg, StringComparison.Ordinal);
        Assert.DoesNotContain("الحركات:", unpaidMsg, StringComparison.Ordinal);
    }

    private static StatementPdfData CreateSampleStatementData(int transactionCount)
    {
        var transactions = new List<TransactionItem>(transactionCount);
        decimal totalInvoices = 0m;
        decimal totalPayments = 0m;

        for (int i = 1; i <= transactionCount; i++)
        {
            bool isInvoice = i % 3 != 0;
            decimal amount = isInvoice ? 1000m : 500m;
            if (isInvoice) totalInvoices += amount;
            else totalPayments += amount;

            transactions.Add(new TransactionItem
            {
                Id = Guid.NewGuid().ToString(),
                Type = isInvoice ? TransactionType.Invoice : TransactionType.PaymentBond,
                Number = 100 + i,
                Amount = amount,
                IssueDate = "2026-12-01T10:00:00",
                CustomerName = "عميل تجريبي",
                Notes = $"حركة رقم {i}"
            });
        }

        return new StatementPdfData
        {
            StoreName = "بقالة الخير",
            StorePhone = "736664065",
            CustomerName = "عميل تجريبي",
            CustomerPhone = "771234567",
            PeriodFromText = "2026-11-01",
            PeriodToText = "2026-12-14",
            Transactions = transactions,
            TotalInvoices = totalInvoices,
            TotalPayments = totalPayments,
            NetBalance = totalInvoices - totalPayments
        };
    }
}
