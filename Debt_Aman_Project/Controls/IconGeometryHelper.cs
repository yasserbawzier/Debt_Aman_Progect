using Microsoft.Maui.Controls.Shapes;

namespace Debt_Aman_Project.Controls;

/// <summary>
/// أداة مساعدة بسيطة تحوّل نص مسار الأيقونة من قاموس Icons.xaml إلى كائن Geometry جاهز للرسم.
/// </summary>
public static class IconGeometryHelper
{
    // محوّل MAUI القياسي لتحويل نص مسار SVG إلى كائن Geometry.
    private static readonly PathGeometryConverter Converter = new();

    /// <summary>
    /// يجلب مسار الأيقونة من موارد التطبيق باستخدام مفتاحها ويحوّله إلى Geometry.
    /// </summary>
    /// <param name="iconResourceKey">مفتاح الأيقونة في Icons.xaml مثل Icon_Search.</param>
    /// <returns>كائن Geometry جاهز لوضعه في خاصية Data لعنصر Path.</returns>
    public static Geometry? GetGeometry(string iconResourceKey)
    {
        // نبحث عن نص المسار داخل موارد التطبيق المحمّلة.
        if (Application.Current?.Resources.TryGetValue(iconResourceKey, out object? value) != true)
        {
            return null;
        }

        // نتحقق أن القيمة نص غير فارغ قبل التحويل.
        if (value is not string pathData || string.IsNullOrWhiteSpace(pathData))
        {
            return null;
        }

        // نحوّل نص مسار SVG إلى Geometry ونرجعه.
        return Converter.ConvertFromInvariantString(pathData) as Geometry;
    }
}
