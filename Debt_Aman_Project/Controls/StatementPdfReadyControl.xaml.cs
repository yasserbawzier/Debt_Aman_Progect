namespace Debt_Aman_Project.Controls;

/// <summary>
/// كنترول منبثق صغير يظهر بعد تصدير كشف الحساب PDF لتمكين مشاركته مباشرة عبر واتساب،
/// وعند الضغط خارجه يُغلق وتقوم الصفحة بحذف الملف المؤقت تلقائيًا.
/// </summary>
public partial class StatementPdfReadyControl : ContentView
{
    /// <summary>
    /// حدث يُطلق عند الضغط على زر «إرسال كشف حساب واتساب».
    /// </summary>
    public event EventHandler? ShareRequested;

    /// <summary>
    /// حدث يُطلق عند الضغط على زر «عرض ملف PDF».
    /// </summary>
    public event EventHandler? ViewPdfRequested;

    /// <summary>
    /// حدث يُطلق عند الضغط خارج الكنترول لإغلاقه وحذف الملف المؤقت.
    /// </summary>
    public event EventHandler? Dismissed;

    /// <summary>
    /// يهيئ الكنترول ويحمّل الأيقونات المتجهة.
    /// </summary>
    public StatementPdfReadyControl()
    {
        InitializeComponent();

        CheckIconPath.Data = IconGeometryHelper.GetGeometry("Icon_CheckCircle");
        WhatsAppIconPath.Data = IconGeometryHelper.GetGeometry("Icon_WhatsApp");
        PdfIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Summarize");
    }

    /// <summary>
    /// يعرض اسم العميل داخل الكنترول قبل إظهاره.
    /// </summary>
    public void Load(string customerName)
    {
        CustomerNameLabel.Text = customerName;
    }

    private void OnShareWhatsAppTapped(object? sender, TappedEventArgs e)
    {
        ShareRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnViewPdfTapped(object? sender, TappedEventArgs e)
    {
        ViewPdfRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnDismissTapped(object? sender, TappedEventArgs e)
    {
        Dismissed?.Invoke(this, EventArgs.Empty);
    }
}
