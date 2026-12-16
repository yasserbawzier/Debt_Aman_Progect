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
    /// يسجّل نجاح المزامنة السحابية اليومية ويحدّث وقت آخر مزامنة المعروض.
    /// </summary>
    public static void MarkCloudBackupSucceeded(string uploadedAt)
    {
        string displayTime = string.IsNullOrWhiteSpace(uploadedAt)
            ? DateTime.Now.ToString("yyyy-MM-dd  HH:mm", CultureInfo.InvariantCulture)
            : uploadedAt;

        Preferences.Default.Set(LastBackupDateKey, displayTime);
        Preferences.Default.Set(LastCloudBackupDayKey, DateTime.Today.ToString(DayFormat, CultureInfo.InvariantCulture));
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
    }
}
