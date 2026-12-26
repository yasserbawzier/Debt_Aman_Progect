namespace DebtAman.Data.Models;

/// <summary>
/// نوع الحركة المالية في القائمة الموحّدة: فاتورة أو سند قبض.
/// </summary>
public enum TransactionType
{
    /// <summary>فاتورة مبيعات أو دين على العميل.</summary>
    Invoice,

    /// <summary>سند قبض (سداد مالي مستلم من العميل).</summary>
    PaymentBond
}

/// <summary>
/// خيارات تصفية قائمة الحركات حسب النوع.
/// </summary>
public enum TransactionFilter
{
    /// <summary>عرض جميع الحركات (الفواتير وسندات القبض معًا).</summary>
    All,

    /// <summary>عرض الفواتير فقط.</summary>
    InvoicesOnly,

    /// <summary>عرض سندات القبض فقط.</summary>
    PaymentBondsOnly
}

/// <summary>
/// كلاس يمثّل حركة مالية واحدة موحّدة (إما فاتورة أو سند قبض) لعرضها في شاشة الحركات أو كشف الحساب.
/// </summary>
public class TransactionItem
{
    /// <summary>المعرّف الفريد للفاتورة أو سند القبض (GUID).</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>نوع الحركة: فاتورة أم سند قبض.</summary>
    public TransactionType Type { get; set; }

    /// <summary>الرقم التسلسلي للفاتورة أو سند القبض (يبدأ من 100).</summary>
    public int Number { get; set; }

    /// <summary>معرّف العميل المرتبط بهذه الحركة.</summary>
    public string CustomerId { get; set; } = string.Empty;

    /// <summary>اسم العميل الظاهر في كرت الحركة.</summary>
    public string CustomerName { get; set; } = string.Empty;

    /// <summary>رقم هاتف العميل (اختياري).</summary>
    public string? CustomerPhone { get; set; }

    /// <summary>قيمة الحركة بالريال اليمني (إجمالي الفاتورة أو مبلغ سند القبض).</summary>
    public decimal Amount { get; set; }

    /// <summary>المبلغ المسدّد من الفاتورة أو الموزّع من سند القبض (محسوب بـ SUM من PaymentAllocations).</summary>
    public decimal SettledAmount { get; set; }

    /// <summary>هل الحركة فاتورة تفصيلية (تكون false للفاتورة السريعة ولسند القبض).</summary>
    public bool IsDetailed { get; set; }

    /// <summary>ملاحظات الحركة (اختيارية).</summary>
    public string? Notes { get; set; }

    /// <summary>تاريخ ووقت إصدار الحركة بصيغة ISO8601.</summary>
    public string IssueDate { get; set; } = string.Empty;

    /// <summary>نوع الحساب المرتبط بالحركة (عميل أو مورد).</summary>
    public CustomerAccountType AccountType { get; set; } = CustomerAccountType.Customer;
}
