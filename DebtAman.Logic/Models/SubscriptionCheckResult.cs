namespace DebtAman.Logic.Models;

/// <summary>
/// نتيجة فحص الاشتراك (أونلاين من Google Sheets أو أوفلاين من قاعدة البيانات المحلية).
/// </summary>
public class SubscriptionCheckResult
{
    /// <summary>
    /// true إذا كان يُسمح للمتجر بالدخول للتطبيق.
    /// </summary>
    public bool IsAllowed { get; set; }

    /// <summary>
    /// true إذا تم التحقق من الخادم (Google Sheets)، و false إذا تم التحقق محليًا أوفلاين.
    /// </summary>
    public bool IsFromServer { get; set; }

    /// <summary>
    /// حالة الاشتراك مثل Trial أو Monthly أو Yearly أو Suspended.
    /// </summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>
    /// تاريخ بداية الاشتراك بصيغة yyyy-MM-dd.
    /// </summary>
    public string StartDate { get; set; } = string.Empty;

    /// <summary>
    /// تاريخ انتهاء الاشتراك بصيغة yyyy-MM-dd.
    /// </summary>
    public string EndDate { get; set; } = string.Empty;

    /// <summary>
    /// رسالة عربية واضحة للمستخدم في حال المنع أو التنبيه.
    /// </summary>
    public string Message { get; set; } = string.Empty;
}
