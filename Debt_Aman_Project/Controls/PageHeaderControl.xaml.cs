namespace Debt_Aman_Project.Controls;

/// <summary>
/// كنترول الترويسة العلوية القابل لإعادة الاستخدام؛ يعرض شعار التطبيق وعنوان الصفحة والنص الفرعي.
/// لا يتصل بقاعدة البيانات ولا بأي Service، بل يستقبل بياناته من الصفحة عبر دالة Load.
/// </summary>
public partial class PageHeaderControl : ContentView
{
    /// <summary>
    /// يهيئ مكونات ترويسة الصفحة.
    /// </summary>
    public PageHeaderControl()
    {
        // نهيئ عناصر XAML الخاصة بالكنترول.
        InitializeComponent();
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
}
