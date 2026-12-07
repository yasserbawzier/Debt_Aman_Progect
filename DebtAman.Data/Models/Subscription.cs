namespace DebtAman.Data.Models;

/// <summary>
/// كلاس يمثّل بيانات الاشتراك والترخيص المحلي من جدول Subscriptions.
/// </summary>
public class Subscription
{
    /// <summary>
    /// المعرّف الفريد للاشتراك بصيغة GUID.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// نوع الخطة (Trial، Monthly، Yearly، Lifetime).
    /// </summary>
    public string PlanType { get; set; } = string.Empty;

    /// <summary>
    /// تاريخ بداية الاشتراك بصيغة ISO8601.
    /// </summary>
    public string StartDate { get; set; } = string.Empty;

    /// <summary>
    /// تاريخ انتهاء الاشتراك بصيغة ISO8601.
    /// </summary>
    public string EndDate { get; set; } = string.Empty;

    /// <summary>
    /// true تعني الاشتراك المعتمد حاليًا.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// آخر تاريخ فُتح فيه التطبيق لمنع التلاعب بساعة الجوال.
    /// </summary>
    public string LastCheckDate { get; set; } = string.Empty;
}
