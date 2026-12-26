using Debt_Aman_Project.Helpers;

namespace Debt_Aman_Project.Controls;

/// <summary>
/// كنترول الترويسة العلوية القابل لإعادة الاستخدام؛ يعرض شعار التطبيق وعنوان الصفحة والنص الفرعي
/// مع أزرار الوصول السريع للدعم الفني عبر واتساب وقناة الشروحات على يوتيوب.
/// لا يتصل بقاعدة البيانات ولا بأي Service، بل يستقبل بياناته من الصفحة عبر دالة Load.
/// </summary>
public partial class PageHeaderControl : ContentView
{
    private const string SupportWhatsAppUrl = "https://wa.me/967736664065";
    private const string YouTubeChannelUrl = "https://www.youtube.com/@%D8%A3%D9%85%D8%A7%D9%86_%D8%A7%D9%84%D8%AF%D9%8A%D9%88%D9%86";

    private bool _isOpeningExternalLink;

    /// <summary>
    /// يهيئ مكونات ترويسة الصفحة ويحمّل أيقونات الدعم الفني والقناة.
    /// </summary>
    public PageHeaderControl()
    {
        // نهيئ عناصر XAML الخاصة بالكنترول.
        InitializeComponent();

        // نرسم أيقونتي واتساب ويوتيوب من قاموس Icons.xaml.
        InitializeIcons();
    }

    /// <summary>
    /// يعبّئ عنوان الصفحة والنص الفرعي الظاهر أسفله.
    /// </summary>
    /// <param name="title">عنوان الصفحة مثل «العملاء».</param>
    /// <param name="subtitle">النص الفرعي مثل «9 عملاء مسجلين».</param>
    public void Load(string title, string subtitle)
    {
        // نعرض عنوان الصفحة.
        TitleLabel.Text = title;

        // نعرض النص الفرعي أسفل العنوان.
        SubtitleLabel.Text = subtitle;
    }

    private void InitializeIcons()
    {
        WhatsAppIconPath.Data = IconGeometryHelper.GetGeometry("Icon_WhatsApp");
        YouTubeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_YouTube");
    }

    private async void OnWhatsAppTapped(object? sender, TappedEventArgs e)
    {
        await OpenExternalLinkAsync(
            SupportWhatsAppUrl,
            "PageHeaderControl.OnWhatsAppTapped",
            "تعذّر فتح محادثة واتساب للدعم الفني. يرجى التأكد من تثبيت التطبيق أو المحاولة لاحقًا.");
    }

    private async void OnYouTubeTapped(object? sender, TappedEventArgs e)
    {
        await OpenExternalLinkAsync(
            YouTubeChannelUrl,
            "PageHeaderControl.OnYouTubeTapped",
            "تعذّر فتح قناة أمان الديون على يوتيوب. يرجى المحاولة لاحقًا.");
    }

    private async Task OpenExternalLinkAsync(string url, string context, string errorMessage)
    {
        if (_isOpeningExternalLink)
        {
            return;
        }

        _isOpeningExternalLink = true;
        try
        {
            await SafeUiHelper.RunSafeAsync(
                () => Launcher.Default.OpenAsync(new Uri(url)),
                context,
                Shell.Current?.CurrentPage,
                errorMessage);
        }
        finally
        {
            _isOpeningExternalLink = false;
        }
    }
}
