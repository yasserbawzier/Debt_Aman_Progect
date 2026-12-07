namespace DebtAman.Data.Models;

/// <summary>
/// كلاس يمثّل عملية توزيع (تقفيل) لمبلغ من سند قبض على فاتورة محددة في جدول PaymentAllocations.
/// </summary>
public class PaymentAllocation
{
    /// <summary>
    /// المعرّف الفريد لعملية التوزيع بصيغة GUID.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// معرّف سند القبض الذي خُصص منه المبلغ.
    /// </summary>
    public string PaymentBondId { get; set; } = string.Empty;

    /// <summary>
    /// معرّف الفاتورة التي خُصص لها المبلغ.
    /// </summary>
    public string InvoiceId { get; set; } = string.Empty;

    /// <summary>
    /// المبلغ المخصّص من السند لهذه الفاتورة بالريال اليمني (يجب أن يكون أكبر من صفر).
    /// </summary>
    public decimal AllocatedAmount { get; set; }

    /// <summary>
    /// علامة الحذف الناعم؛ true تعني أن التوزيع ملغى منطقيًا.
    /// </summary>
    public bool IsDeleted { get; set; }
}
