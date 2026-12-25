using System.Globalization;

namespace Debt_Aman_Project.Helpers;

/// <summary>
/// أداة مساعدة لحفظ واسترجاع مواعيد آخر نسخة احتياطية وآخر مزامنة سحابية يومية في Preferences.
/// </summary>
public static class BackupSyncPreferences
{
    // مفتاح عرض وقت آخر مزامنة أو نسخة محلية في شاشة الإعدادات.
    private const string LastBackupDateKey = "last_backup_date";

    // مفتاح حفظ تاريخ اليوم (yyyy-MM-dd) لآخر مزامنة سحابية ناجحة لضمان رفعها مرة يوميًا على الأقل.
    private const string LastCloudBackupDayKey = "last_cloud_backup_day";

    // مفتاح حفظ بصمة بيانات قاعدة البيانات لآخر مزامنة سحابية ناجحة لتفادي الرفع عند عدم حدوث تغييرات.
    private const string LastCloudBackupFingerprintKey = "last_cloud_backup_fingerprint";

    // مفاتيح تتبّع النسخة الاحتياطية اليومية المحفوظة في مجلد التنزيلات بالجوال (Downloads/AmanAlDoyoon).
    private const string LastDeviceBackupDayKey = "last_device_backup_day";
    private const string LastDeviceBackupFingerprintKey = "last_device_backup_fingerprint";

    // صيغة تاريخ اليوم القياسية.
    private const string DayFormat = "yyyy-MM-dd";

    /// <summary>
    /// يجلب نص وقت آخر نسخة/مزامنة للعرض في شاشة الإعدادات.
    /// </summary>
    public static string GetLastBackupDisplayDate()
    {
        return Preferences.Default.Get(LastBackupDateKey, "لم يتم الحفظ بعد");
    }

    /// <summary>
    /// يجلب تاريخ يوم آخر مزامنة سحابية ناجحة (بصيغة yyyy-MM-dd) أو نصًا فارغًا إذا لم تتم بعد.
    /// </summary>
    public static string GetLastCloudBackupDay()
    {
        return Preferences.Default.Get(LastCloudBackupDayKey, string.Empty);
    }

    /// <summary>
    /// يجلب بصمة بيانات قاعدة البيانات لآخر مزامنة سحابية ناجحة أو نصًا فارغًا إذا لم تُحفظ بعد.
    /// </summary>
    public static string GetLastCloudBackupFingerprint()
    {
        return Preferences.Default.Get(LastCloudBackupFingerprintKey, string.Empty);
    }

    /// <summary>
    /// يجلب تاريخ يوم آخر نسخة يومية في مجلد التنزيلات بالجوال (yyyy-MM-dd).
    /// </summary>
    public static string GetLastDeviceBackupDay()
    {
        return Preferences.Default.Get(LastDeviceBackupDayKey, string.Empty);
    }

    /// <summary>
    /// يجلب بصمة بيانات قاعدة البيانات لآخر نسخة محفوظة في مجلد التنزيلات بالجوال.
    /// </summary>
    public static string GetLastDeviceBackupFingerprint()
    {
        return Preferences.Default.Get(LastDeviceBackupFingerprintKey, string.Empty);
    }

    /// <summary>
    /// يسجّل نجاح حفظ النسخة اليومية في مجلد التنزيلات بالجوال مع بصمة البيانات.
    /// </summary>
    public static void MarkDeviceBackupSucceeded(string dataFingerprint)
    {
        Preferences.Default.Set(LastDeviceBackupDayKey, DateTime.Today.ToString(DayFormat, CultureInfo.InvariantCulture));
        if (!string.IsNullOrWhiteSpace(dataFingerprint))
        {
            Preferences.Default.Set(LastDeviceBackupFingerprintKey, dataFingerprint);
        }
    }

    /// <summary>
    /// يسجّل نجاح المزامنة السحابية اليومية ويحدّث وقت آخر مزامنة وبصمة البيانات المحفوظة.
    /// </summary>
    public static void MarkCloudBackupSucceeded(string uploadedAt, string? dataFingerprint = null)
    {
        string displayTime = string.IsNullOrWhiteSpace(uploadedAt)
            ? DateTime.Now.ToString("yyyy-MM-dd  HH:mm", CultureInfo.InvariantCulture)
            : uploadedAt;

        Preferences.Default.Set(LastBackupDateKey, displayTime);
        Preferences.Default.Set(LastCloudBackupDayKey, DateTime.Today.ToString(DayFormat, CultureInfo.InvariantCulture));

        if (!string.IsNullOrWhiteSpace(dataFingerprint))
        {
            Preferences.Default.Set(LastCloudBackupFingerprintKey, dataFingerprint);
        }
    }

    /// <summary>
    /// يسجّل وقت إنشاء نسخة محلية فقط دون اعتبارها بديلاً عن المزامنة السحابية اليومية.
    /// </summary>
    public static void MarkLocalBackupSucceeded(string displayDate)
    {
        Preferences.Default.Set(LastBackupDateKey, displayDate);
    }

    /// <summary>
    /// يمسح مواعيد النسخ الاحتياطي والمزامنة اليومية عند حذف الحساب.
    /// </summary>
    public static void Clear()
    {
        Preferences.Default.Remove(LastBackupDateKey);
        Preferences.Default.Remove(LastCloudBackupDayKey);
        Preferences.Default.Remove(LastCloudBackupFingerprintKey);
        Preferences.Default.Remove(LastDeviceBackupDayKey);
        Preferences.Default.Remove(LastDeviceBackupFingerprintKey);
    }
}
