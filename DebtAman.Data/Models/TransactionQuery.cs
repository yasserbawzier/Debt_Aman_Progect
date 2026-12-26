namespace DebtAman.Data.Models;

/// <summary>
/// كائن يجمع معاملات جلب وتصفية وبحث الحركات لتجنّب تمرير عدد كبير من المعاملات للدوال.
/// </summary>
public class TransactionQuery
{
    /// <summary>نوع التصفية (الكل / فواتير فقط / سندات قبض فقط).</summary>
    public TransactionFilter Filter { get; set; } = TransactionFilter.All;

    /// <summary>نص البحث (اسم العميل أو رقم هاتفه أو رقم الفاتورة/السند).</summary>
    public string? SearchText { get; set; }

    /// <summary>معرّف عميل محدد (اختياري؛ يُستخدم في كشف حساب عميل بعينه).</summary>
    public string? CustomerId { get; set; }

    /// <summary>تاريخ البداية للفلترة (اختياري؛ يشمل الحركات من هذا التاريخ فما فوق).</summary>
    public DateTime? FromDate { get; set; }

    /// <summary>تاريخ النهاية للفلترة (اختياري؛ يشمل الحركات حتى نهاية هذا اليوم).</summary>
    public DateTime? ToDate { get; set; }

    /// <summary>
    /// حدّ دقيق لآخر حركة إقفال (عند فلتر «من آخر إقفال») لضمان الدقة 100% حتى لو وقع الإقفال وفتح الحساب في نفس اليوم أو نفس الثانية.
    /// </summary>
    public string? AfterIssueDate { get; set; }
    public int? AfterTypeCode { get; set; }
    public int? AfterNumber { get; set; }
    public string? AfterId { get; set; }

    /// <summary>إذا كانت true تُعرض الفواتير غير المسدّدة بالكامل فقط لهذا العميل.</summary>
    public bool UnpaidInvoicesOnly { get; set; }

    /// <summary>تصفية الحركات حسب نوع الحساب: null = الكل، Customer = العملاء فقط، Supplier = الموردين فقط.</summary>
    public CustomerAccountType? AccountType { get; set; }

    /// <summary>رقم الصفحة المطلوبة (يبدأ من 1).</summary>
    public int PageNumber { get; set; } = 1;

    /// <summary>عدد الحركات في الصفحة الواحدة (الافتراضي 20).</summary>
    public int PageSize { get; set; } = 20;
}
