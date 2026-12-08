namespace DebtAman.Data.Models;

/// <summary>
/// كلاس يمثّل بيانات المتجر وقفل الأمان المحلي من جدول Stores.
/// </summary>
public class Store
{
    /// <summary>
    /// المعرّف الفريد للمحل بصيغة GUID.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// اسم المحل أو المتجر الظاهر في الفواتير والرسائل.
    /// </summary>
    public string StoreName { get; set; } = string.Empty;

    /// <summary>
    /// رقم هاتف التاجر للتعريف بحسابه.
    /// </summary>
    public string StorePhone { get; set; } = string.Empty;

    /// <summary>
    /// الرمز السري المشفر (SHA256) لقفل وفتح التطبيق أوفلاين.
    /// </summary>
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>
    /// حالة تفعيل حساب المتجر.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// يوثّق موافقة صاحب المتجر على سياسة الخصوصية وشروط الاستخدام عند إنشاء الحساب.
    /// </summary>
    public bool PrivacyPolicyAccepted { get; set; }

    /// <summary>
    /// تاريخ ووقت موافقة صاحب المتجر على سياسة الخصوصية بصيغة ISO8601.
    /// </summary>
    public string? PrivacyPolicyAcceptedAt { get; set; }
}
