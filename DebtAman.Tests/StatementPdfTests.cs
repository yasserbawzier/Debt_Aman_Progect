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
