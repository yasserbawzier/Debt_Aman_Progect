namespace DebtAman.Logic.Models;

/// <summary>
/// يمثل ملف PDF مستقلًا (جزءًا واحدًا) من كشف حساب العميل بحد أقصى 7 صفحات لكل ملف،
/// لتفادي حد أندرويد المعروف الذي ينتج صفحات فارغة بعد الصفحة العاشرة.
/// </summary>
public class StatementPdfPart
{
    /// <summary>
    /// رقم هذا الجزء بدءًا من 1.
    /// </summary>
    public int PartNumber { get; set; }

    /// <summary>
    /// العدد الإجمالي لملفات كشف الحساب الناتجة.
    /// </summary>
    public int TotalParts { get; set; }

    /// <summary>
    /// عدد الصفحات في هذا الملف المستقل (بحد أقصى 7 صفحات).
    /// </summary>
    public int PageCount { get; set; }

    /// <summary>
    /// عنوان العرض المختصر في شاشة كشف الحساب (مثل: «كشف الحساب — الجزء 1»).
    /// </summary>
    public string DisplayTitle { get; set; } = string.Empty;

    /// <summary>
    /// وصف عدد الحركات والصفحات في هذا الملف (مثل: «105 حركة (1 – 105) • 7 صفحات»).
    /// </summary>
    public string Subtitle { get; set; } = string.Empty;

    /// <summary>
    /// اسم الملف المقترح عند الحفظ أو المشاركة.
    /// </summary>
    public string SuggestedFileName { get; set; } = string.Empty;

    /// <summary>
    /// دفعات HTML مقسمة (حتى 4 صفحات لكل دفعة) للرسم الآمن على أندرويد بدقة 2x.
    /// </summary>
    public List<string> HtmlBatches { get; set; } = new();

    /// <summary>
    /// مستند HTML الكامل لهذا الجزء (يُستخدم على ويندوز WebView2).
    /// </summary>
    public string FullHtml { get; set; } = string.Empty;
}
