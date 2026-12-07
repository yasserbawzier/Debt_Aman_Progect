namespace Debt_Aman_Project.Helpers;

/// <summary>
/// أداة مساعدة لتوليد وحفظ معرّف فريد وثابت للجهاز داخل Preferences
/// يُستخدم لربط اشتراك المتجر بالجهاز في Google Sheets.
/// </summary>
public static class DeviceIdHelper
{
    // مفتاح حفظ معرّف الجهاز داخل تفضيلات التطبيق المحلية.
    private const string DeviceIdPreferenceKey = "debt_aman_device_id";

    /// <summary>
    /// يجلب معرّف الجهاز المحفوظ، أو يولّد معرّفًا جديدًا ويحفظه لأول مرة.
    /// </summary>
    public static string GetOrCreateDeviceId()
    {
        // نبحث أولاً عن معرّف محفوظ مسبقًا لهذا الجهاز.
        string existingId = Preferences.Default.Get(DeviceIdPreferenceKey, string.Empty);
        if (!string.IsNullOrWhiteSpace(existingId))
        {
            return existingId;
        }

        // نولّد معرّفًا فريدًا ونحفظه ليبقى ثابتًا في جميع طلبات هذا الجهاز.
        string newDeviceId = Guid.NewGuid().ToString("N");
        Preferences.Default.Set(DeviceIdPreferenceKey, newDeviceId);
        return newDeviceId;
    }
}
