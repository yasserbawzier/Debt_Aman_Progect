namespace DebtAman.Data.Models;

/// <summary>
/// كلاس يمثّل فاتورة واحدة من جدول Invoices مع المبلغ المسدّد المحسوب لحظيًا من التوزيعات.
/// المبلغ المسدّد لا يُخزّن كعمود في الجدول، بل يُحسب بـ SUM من جدول PaymentAllocations.
/// </summary>
public class Invoice
{
    /// <summary>
    /// المعرّف الفريد للفاتورة بصيغة GUID.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// رقم الفاتورة التسلسلي الظاهر للتاجر والعميل (يبدأ من 100).
    /// </summary>
    public int InvoiceNumber { get; set; }

    /// <summary>
    /// معرّف العميل صاحب الفاتورة.
    /// </summary>
    public string CustomerId { get; set; } = string.Empty;

    /// <summary>
    /// إجمالي مبلغ الفاتورة بالريال اليمني.
    /// </summary>
    public decimal Total { get; set; }

    /// <summary>
    /// إجمالي المبلغ المسدّد من هذه الفاتورة (محسوب لحظيًا بـ SUM من PaymentAllocations).
    /// </summary>
    public decimal PaidAmount { get; set; }

    /// <summary>
    /// بيان الفاتورة أو ملاحظة التسجيل السريع (اختياري).
    /// </summary>
    public string? Notes { get; set; }

    /// <summary>
    /// نوع الفاتورة؛ false تعني فاتورة سريعة بدون أصناف، وtrue تعني فاتورة تفصيلية بأصناف.
    /// </summary>
    public bool IsDetailed { get; set; }

    /// <summary>
    /// علامة الحذف الناعم؛ true تعني أن الفاتورة ملغية منطقيًا.
    /// </summary>
    public bool IsDeleted { get; set; }

    /// <summary>
    /// تاريخ إصدار الفاتورة بصيغة ISO8601.
    /// </summary>
    public string IssueDate { get; set; } = string.Empty;

    /// <summary>
    /// قائمة أصناف الفاتورة التفصيلية؛ تكون null في الفاتورة السريعة أو عند جلب القوائم المختصرة،
    /// وتُعبّأ عند إنشاء فاتورة تفصيلية أو جلب تفاصيل الفاتورة وكشف الحساب.
    /// </summary>
    public List<InvoiceItem>? Items { get; set; }
}
