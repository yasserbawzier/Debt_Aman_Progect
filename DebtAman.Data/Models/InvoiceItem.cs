namespace DebtAman.Data.Models;

/// <summary>
/// كلاس يمثّل صنفًا واحدًا داخل فاتورة تفصيلية من جدول InvoiceItems.
/// يُستخدم فقط عندما تكون الفاتورة تفصيلية (IsDetailed = true).
/// </summary>
public class InvoiceItem
{
    /// <summary>
    /// المعرّف الفريد للصنف بصيغة GUID.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// معرّف الفاتورة التي ينتمي إليها هذا الصنف.
    /// </summary>
    public string InvoiceId { get; set; } = string.Empty;

    /// <summary>
    /// اسم الصنف أو السلعة.
    /// </summary>
    public string ItemName { get; set; } = string.Empty;

    /// <summary>
    /// الكمية (يدعم الكسور مثل 1.5 كجم).
    /// </summary>
    public decimal Quantity { get; set; } = 1m;

    /// <summary>
    /// سعر الوحدة (الحبة أو الكيلو) بالريال اليمني.
    /// </summary>
    public decimal UnitPrice { get; set; }

    /// <summary>
    /// علامة الحذف الناعم؛ true تعني أن الصنف ملغى منطقيًا.
    /// </summary>
    public bool IsDeleted { get; set; }
}
