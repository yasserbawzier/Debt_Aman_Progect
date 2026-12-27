using DebtAman.Data.Models;

namespace DebtAman.Logic.Helpers;

/// <summary>
/// مصدر موحّد لحساب إجمالي الصنف وإجمالي الفاتورة التفصيلية وعرض سطر العملية:
/// - إذا كانت الكمية أقل من 1 (مثل ربع 0.25 أو نص 0.5 أو ثلاثة أرباع 0.75): يُعتمد السعر المُدخل كإجمالي الصنف مباشرةً بدون ضرب.
/// - إذا كانت الكمية 1 فأكثر (مثل 1 أو 1.5 أو 2): يُحسب الإجمالي بضرب الكمية × السعر.
/// </summary>
public static class InvoiceItemCalculator
{
    public static bool IsDirectPriceQuantity(decimal quantity)
        => quantity > 0m && quantity < 1m;

    public static decimal CalculateLineTotal(decimal quantity, decimal unitPrice)
    {
        decimal rawTotal = IsDirectPriceQuantity(quantity)
            ? unitPrice
            : quantity * unitPrice;

        return Math.Round(rawTotal, 0, MidpointRounding.AwayFromZero);
    }

    public static decimal CalculateInvoiceTotal(IEnumerable<InvoiceItem> items)
    {
        decimal total = 0m;
        foreach (InvoiceItem item in items)
        {
            total += CalculateLineTotal(item.Quantity, item.UnitPrice);
        }

        return total;
    }

    /// <summary>
    /// ينسّق سطر تفاصيل الصنف للواتساب وSMS:
    /// - للكسور أقل من 1: «0.25 = 300 ر.ي» (سعر مباشر بدون ضرب).
    /// - لـ 1 فأكثر: «2 × 3,500 = 7,000 ر.ي».
    /// </summary>
    public static string FormatLineOperation(decimal quantity, decimal unitPrice, string? currencySuffix = null)
    {
        string symbol = string.IsNullOrWhiteSpace(currencySuffix) ? CurrencyHelper.Symbol : currencySuffix;
        decimal lineTotal = CalculateLineTotal(quantity, unitPrice);
        return IsDirectPriceQuantity(quantity)
            ? $"{quantity:0.##} = {lineTotal:N0} {symbol}"
            : $"{quantity:0.##} × {unitPrice:N0} = {lineTotal:N0} {symbol}";
    }

    /// <summary>
    /// ينسّق ملخص الصنف المختصر لجدول كشف الحساب PDF:
    /// - للكسور أقل من 1: «طماطم (0.25=300)».
    /// - لـ 1 فأكثر: «أرز (3,500*2=7,000)».
    /// </summary>
    public static string FormatPdfItemSummary(string itemName, decimal quantity, decimal unitPrice)
    {
        decimal lineTotal = CalculateLineTotal(quantity, unitPrice);
        return IsDirectPriceQuantity(quantity)
            ? $"{itemName} ({quantity:0.##}={lineTotal:N0})"
            : $"{itemName} ({unitPrice:N0}*{quantity:0.##}={lineTotal:N0})";
    }
}
