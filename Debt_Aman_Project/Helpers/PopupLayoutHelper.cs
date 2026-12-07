namespace Debt_Aman_Project.Helpers;

/// <summary>
/// أداة مساعدة تضبط الارتفاع الأقصى لعنصر ScrollView داخل النوافذ المنبثقة ديناميكيًا؛
/// بحيث يأخذ الكنترول حجم محتواه بالضبط عندما يكون قصيرًا (بدون فراغ أسفل النافذة)،
/// ويسمح بالتمرير السلس للأسفل عندما يطول المحتوى أو تفتح لوحة المفاتيح على الجوال.
/// </summary>
public static class PopupLayoutHelper
{
    // المساحة المحجوزة للترويسة والهوامش وزر الحفظ السفلي (إن وجد).
    private const double ReservedWithFooter = 195;
    private const double ReservedWithoutFooter = 135;
    private const double MinScrollableHeight = 150;

    /// <summary>
    /// يربط حدث تغيّر حجم الكنترول ليحدّث MaximumHeightRequest لعنصر التمرير تلقائيًا.
    /// </summary>
    public static void AttachAdaptiveScrollHeight(ContentView popup, ScrollView bodyScrollView, bool hasFooterButton)
    {
        void UpdateMaxHeight()
        {
            if (popup.Height <= 0)
            {
                return;
            }

            double reserved = hasFooterButton ? ReservedWithFooter : ReservedWithoutFooter;
            bodyScrollView.MaximumHeightRequest = Math.Max(MinScrollableHeight, popup.Height - reserved);
        }

        popup.SizeChanged += (_, _) => UpdateMaxHeight();
        UpdateMaxHeight();
    }
}
