namespace DebtAman.Logic.Models;

/// <summary>
/// ملخص بيانات الاشتراك الحالية جاهز للعرض في شاشة الإعدادات.
/// </summary>
public class SubscriptionSummary
{
    /// <summary>
    /// نوع الخطة الخام المحفوظ (مثل Trial أو Monthly أو Yearly أو Active أو Lifetime).
    /// </summary>
    public string PlanType { get; set; } = string.Empty;

    /// <summary>
    /// اسم الخطة بالعربية للعرض (مثل: فترة تجريبية، اشتراك شهري، اشتراك مدى الحياة).
    /// </summary>
    public string PlanDisplayName { get; set; } = string.Empty;

    /// <summary>
    /// نص شارة الحالة (نشط، مدى الحياة، قارب على الانتهاء، منتهي، موقوف).
    /// </summary>
    public string StatusBadgeText { get; set; } = string.Empty;

    /// <summary>
    /// تاريخ بداية الاشتراك بصيغة yyyy-MM-dd.
    /// </summary>
    public string StartDate { get; set; } = string.Empty;

    /// <summary>
    /// نص تاريخ الانتهاء للعرض (yyyy-MM-dd أو «مدى الحياة»).
    /// </summary>
    public string EndDateDisplay { get; set; } = string.Empty;

    /// <summary>
    /// نص المدة المتبقية للعرض (مثل: 28 يوم، ينتهي اليوم، مدى الحياة، منتهي).
    /// </summary>
    public string RemainingDaysText { get; set; } = string.Empty;

    /// <summary>
    /// true إذا كان الاشتراك مدى الحياة بدون تاريخ انتهاء.
    /// </summary>
    public bool IsLifetime { get; set; }

    /// <summary>
    /// true إذا كان الاشتراك مفعلاً وساريًا.
    /// </summary>
    public bool IsActive { get; set; }

    /// <summary>
    /// true إذا انتهى تاريخ صلاحية الاشتراك.
    /// </summary>
    public bool IsExpired { get; set; }

    /// <summary>
    /// true إذا بقي 5 أيام أو أقل على انتهاء الاشتراك.
    /// </summary>
    public bool IsExpiringSoon { get; set; }
}
