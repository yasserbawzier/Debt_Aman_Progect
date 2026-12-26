namespace Debt_Aman_Project.Controls;

/// <summary>
/// كنترول شريط البحث القابل لإعادة الاستخدام في مختلف شاشات التطبيق.
/// ينفّذ البحث عند ضغط المستخدم على Enter (أو أيقونة البحث) وليس مع كل حرف.
/// </summary>
public partial class SearchBarControl : ContentView
{
    // مفاتيح أيقونات البحث والمسح في قاموس Icons.xaml وحارس المسح الصامت.
    private const string SearchIconKey = "Icon_Search";
    private const string CloseIconKey = "Icon_Close";
    private bool _isClearingSilently;

    /// <summary>
    /// حدث يُطلق عند ضغط المستخدم على Enter أو أيقونة البحث ويمرّر نص البحث للصفحة.
    /// </summary>
    public event EventHandler<string>? SearchSubmitted;

    /// <summary>
    /// حدث يُطلق عند مسح البحث (بزر X أو بتفريغ الحقل بالكامل).
    /// </summary>
    public event EventHandler? SearchCleared;

    /// <summary>
    /// يهيئ شريط البحث ويحمّل أيقونتي البحث والمسح.
    /// </summary>
    public SearchBarControl()
    {
        // نهيئ عناصر XAML الخاصة بكنترول البحث.
        InitializeComponent();

        // نرسم أيقونة البحث وأيقونة المسح من قاموس الأيقونات.
        SearchIconPath.Data = IconGeometryHelper.GetGeometry(SearchIconKey);
        ClearIconPath.Data = IconGeometryHelper.GetGeometry(CloseIconKey);
    }

    /// <summary>
    /// يضبط نص التلميح (Placeholder) الظاهر داخل مربع البحث.
    /// </summary>
    /// <param name="placeholder">النص التوضيحي مثل «ابحث باسم العميل أو رقمه...».</param>
    public void Load(string placeholder)
    {
        SearchEntry.Placeholder = placeholder;
    }

    /// <summary>
    /// يفرّغ نص البحث برمجيًا دون إطلاق حدث SearchCleared لتفادي إعادة تحميل مزدوجة عند تبديل التبويبات.
    /// </summary>
    public void ClearSilently()
    {
        _isClearingSilently = true;
        try
        {
            SearchEntry.Text = string.Empty;
            ClearButtonBorder.IsVisible = false;
        }
        finally
        {
            _isClearingSilently = false;
        }
    }

    /// <summary>
    /// يظهر أو يخفي زر المسح فقط أثناء الكتابة، وإذا فرّغ المستخدم الحقل يعيد القائمة الأصلية.
    /// </summary>
    private void OnSearchEntryTextChanged(object? sender, TextChangedEventArgs e)
    {
        string newText = e.NewTextValue ?? string.Empty;
        ClearButtonBorder.IsVisible = !string.IsNullOrEmpty(newText);

        if (_isClearingSilently)
        {
            return;
        }

        // إذا مسح المستخدم النص بالكامل بالكيبورد نرجّع القائمة الكاملة تلقائيًا.
        if (string.IsNullOrEmpty(newText) && !string.IsNullOrEmpty(e.OldTextValue))
        {
            SearchCleared?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// يُستدعى عند ضغط المستخدم على Enter في الكيبورد لتنفيذ البحث في قاعدة البيانات.
    /// </summary>
    private void OnSearchEntryCompleted(object? sender, EventArgs e)
    {
        SearchSubmitted?.Invoke(this, SearchEntry.Text ?? string.Empty);
    }

    /// <summary>
    /// يُستدعى عند الضغط على أيقونة البحث لتنفيذ البحث أيضًا.
    /// </summary>
    private void OnSearchIconTapped(object? sender, TappedEventArgs e)
    {
        SearchSubmitted?.Invoke(this, SearchEntry.Text ?? string.Empty);
    }

    /// <summary>
    /// يُستدعى عند الضغط على زر المسح X لتفريغ مربع البحث وإرجاع القائمة الكاملة.
    /// </summary>
    private void OnClearButtonTapped(object? sender, TappedEventArgs e)
    {
        ClearSilently();
        SearchCleared?.Invoke(this, EventArgs.Empty);
    }
}
