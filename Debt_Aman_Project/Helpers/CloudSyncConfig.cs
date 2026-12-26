using DebtAman.Logic.Models;

namespace Debt_Aman_Project.Helpers;

/// <summary>
/// ملف إعدادات المزامنة السحابية في مكان واحد لسهولة تحديث الرابط أو المفتاح السري دون تعديل طبقة المنطق.
/// ملاحظة أمنية: تجنّب رفع هذا الملف لمستودع عام بعد تغيير المفتاح السري للإنتاج.
/// </summary>
public static class CloudSyncConfig
{
    /// <summary>
    /// يبني كائن إعدادات الاتصال بسكربت Google Apps Script.
    /// </summary>
    public static CloudSyncOptions CreateOptions()
    {
        return new CloudSyncOptions
        {
            WebAppUrl = "https://script.google.com/macros/s/AKfycbwPUA6QDjDynnMJtdZ2m_G5fezP3jydQ6dsBMqtDt-IMfdLIzXm6yynKkeipIYJOGIjHw/exec",
            SecretKey = "DebtAman_Secret_2026_ChangeMe",
            RequestTimeoutSeconds = 15,
            BackupTimeoutSeconds = 180
        };
    }
}
