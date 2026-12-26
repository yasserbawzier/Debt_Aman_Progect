namespace DebtAman.Logic.Models;

/// <summary>
/// إعدادات الاتصال بسكربت Google Apps Script (الرابط والمفتاح السري ومهلة الانتظار).
/// تُحقن من نقطة انطلاق التطبيق لفصل الإعدادات عن كود طبقة المنطق.
/// </summary>
public class CloudSyncOptions
{
    /// <summary>
    /// رابط نشر Google Apps Script بصيغة Web App (/exec).
    /// </summary>
    public string WebAppUrl { get; set; } = string.Empty;

    /// <summary>
    /// المفتاح السري المشترك للتحقق من هوية الطلبات القادمة من التطبيق.
    /// </summary>
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>
    /// مهلة انتظار الطلبات العادية (التسجيل وفحص الاشتراك) بالثواني.
    /// </summary>
    public int RequestTimeoutSeconds { get; set; } = 15;

    /// <summary>
    /// مهلة انتظار رفع النسخة الاحتياطية المضغوطة بالثواني.
    /// </summary>
    public int BackupTimeoutSeconds { get; set; } = 180;
}
