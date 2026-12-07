namespace DebtAman.Logic.Constants;

/// <summary>
/// ثوابت التصفح بالصفحات (Paging) والقيم الافتراضية المشتركة في طبقة المنطق.
/// نجمعها هنا لمنع تكرار الأرقام السحرية داخل الكود.
/// </summary>
public static class PagingConstants
{
    /// <summary>
    /// رقم أول صفحة في أي قائمة (التصفح يبدأ من الصفحة 1).
    /// </summary>
    public const int FirstPageNumber = 1;

    /// <summary>
    /// العدد الافتراضي للسجلات في الصفحة الواحدة عند جلب القوائم.
    /// </summary>
    public const int DefaultPageSize = 20;

    /// <summary>
    /// الحد الأقصى المسموح به لعدد السجلات في صفحة واحدة حمايةً للأداء.
    /// </summary>
    public const int MaxPageSize = 100;

    /// <summary>
    /// الحد الأدنى المسموح به للحد الائتماني للعميل (0 يعني بدون حد).
    /// </summary>
    public const decimal MinimumCreditLimit = 0m;
}
