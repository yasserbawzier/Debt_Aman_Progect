using DebtAman.Data.Models;

namespace DebtAman.Logic.Models;

/// <summary>
/// كائن البيانات الكامل المطلوب لتوليد ملف كشف الحساب بصيغة PDF.
/// </summary>
public class StatementPdfData
{
    /// <summary>
    /// اسم المتجر المسجل الظاهر في بيانات المنشأة.
    /// </summary>
    public string StoreName { get; set; } = string.Empty;

    /// <summary>
    /// رقم التواصل الخاص بالمتجر.
    /// </summary>
    public string StorePhone { get; set; } = string.Empty;

    /// <summary>
    /// اسم العميل صاحب كشف الحساب.
    /// </summary>
    public string CustomerName { get; set; } = string.Empty;

    /// <summary>
    /// نوع الحساب صاحب الكشف (عميل أو مورد) لضبط المسميات داخل التقرير.
    /// </summary>
    public CustomerAccountType AccountType { get; set; } = CustomerAccountType.Customer;

    /// <summary>
    /// رقم هاتف العميل.
    /// </summary>
    public string CustomerPhone { get; set; } = string.Empty;

    /// <summary>
    /// بداية فترة كشف الحساب بصيغة yyyy-MM-dd.
    /// </summary>
    public string PeriodFromText { get; set; } = string.Empty;

    /// <summary>
    /// نهاية فترة كشف الحساب بصيغة yyyy-MM-dd.
    /// </summary>
    public string PeriodToText { get; set; } = string.Empty;

    /// <summary>
    /// true إذا كان الكشف مخصصًا للفواتير غير المسددة فقط.
    /// </summary>
    public bool IsUnpaidOnly { get; set; }

    /// <summary>
    /// تاريخ ووقت إصدار الكشف.
    /// </summary>
    public DateTime GeneratedAt { get; set; } = DateTime.Now;

    /// <summary>
    /// قائمة الحركات المرتبة من الأقدم للأحدث لحساب الرصيد التراكمي.
    /// </summary>
    public List<TransactionItem> Transactions { get; set; } = new();

    /// <summary>
    /// إجمالي الفواتير ضمن الكشف.
    /// </summary>
    public decimal TotalInvoices { get; set; }

    /// <summary>
    /// إجمالي السدادات ضمن الكشف.
    /// </summary>
    public decimal TotalPayments { get; set; }

    /// <summary>
    /// الرصيد الصافي (إجمالي الفواتير - إجمالي السدادات).
    /// </summary>
    public decimal NetBalance { get; set; }

    /// <summary>
    /// بايتات شعار التطبيق (app_logo.png) لعرضه في ترويسة الكشف.
    /// </summary>
    public byte[]? LogoBytes { get; set; }

    /// <summary>
    /// ملخص مختصر لمنتجات كل فاتورة تفصيلية (معرّف الفاتورة ← «المنتج (الكمية)، ...»).
    /// </summary>
    public Dictionary<string, string> DetailedInvoiceSummaries { get; set; } = new();
}
