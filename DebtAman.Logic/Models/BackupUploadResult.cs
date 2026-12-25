namespace DebtAman.Logic.Models;

/// <summary>
/// نتيجة عملية رفع النسخة الاحتياطية المضغوطة إلى Google Drive.
/// </summary>
public class BackupUploadResult
{
    /// <summary>
    /// true إذا تم ضغط القاعدة ورفعها بنجاح إلى Drive.
    /// </summary>
    public bool Success { get; set; }

    /// <summary>
    /// اسم ملف الـ zip المحفوظ في Google Drive.
    /// </summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>
    /// تاريخ ووقت الرفع الراجع من السكربت.
    /// </summary>
    public string UploadedAt { get; set; } = string.Empty;

    /// <summary>
    /// رسالة الخطأ العربية في حال تعذّر الرفع.
    /// </summary>
    public string ErrorMessage { get; set; } = string.Empty;

    /// <summary>
    /// بصمة بيانات القاعدة وقت الرفع (تُحفظ لتخطّي الرفع التلقائي مستقبلًا إذا لم يتغير شيء).
    /// </summary>
    public string DataFingerprint { get; set; } = string.Empty;
}
