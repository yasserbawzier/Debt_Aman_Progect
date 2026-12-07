namespace DebtAman.Data.Models;

/// <summary>
/// كلاس يمثّل سند قبض (سداد) واحد من جدول PaymentBonds مع إجمالي المبلغ الموزّع المحسوب لحظيًا.
/// </summary>
public class PaymentBond
{
    /// <summary>
    /// المعرّف الفريد للسند بصيغة GUID.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// رقم السند التسلسلي الظاهر للتاجر والعميل (يبدأ من 100).
    /// </summary>
    public int BondNumber { get; set; }

    /// <summary>
    /// معرّف العميل المسدّد.
    /// </summary>
    public string CustomerId { get; set; } = string.Empty;

    /// <summary>
    /// المبلغ المدفوع نقدًا بالريال اليمني.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// إجمالي المبلغ الموزّع من هذا السند على الفواتير (محسوب لحظيًا بـ SUM من PaymentAllocations).
    /// </summary>
    public decimal AllocatedAmount { get; set; }

    /// <summary>
    /// ملاحظة وبيان السند (اختياري).
    /// </summary>
    public string? Notes { get; set; }

    /// <summary>
    /// علامة الحذف الناعم؛ true تعني أن السند ملغى منطقيًا.
    /// </summary>
    public bool IsDeleted { get; set; }

    /// <summary>
    /// تاريخ إصدار السند بصيغة ISO8601.
    /// </summary>
    public string IssueDate { get; set; } = string.Empty;

    /// <summary>
    /// تفاصيل توزيع مبلغ السند على الفواتير؛ تُعبّأ عند إنشاء السند أو جلب تفاصيله.
    /// </summary>
    public List<PaymentAllocation>? Allocations { get; set; }
}
