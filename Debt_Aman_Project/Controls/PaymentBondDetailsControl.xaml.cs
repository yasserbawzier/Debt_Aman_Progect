using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
using DebtAman.Logic.Helpers;

namespace Debt_Aman_Project.Controls;

/// <summary>
/// كنترول النافذة المنبثقة لتفاصيل سند القبض؛ يعرض بيانات السند والمبلغ بالريال اليمني وأزرار التواصل والحذف.
/// لا يتصل بأي Service أو قاعدة بيانات، بل يستقبل بيانات الحركة عبر Load ويبلّغ الصفحة عبر الأحداث.
/// </summary>
public partial class PaymentBondDetailsControl : ContentView
{
    // ثوابت النصوص والعملة (الريال اليمني).
    private static string CurrencySuffix => CurrencyHelper.Symbol;
    private const string NoPhoneText = "بدون رقم هاتف";
    private const string NoNotesText = "لا توجد ملاحظات";

    // حركة سند القبض المعروضة حاليًا.
    private TransactionItem? _currentBond;

    /// <summary>حدث عند الضغط على «إرسال رسالة واتساب».</summary>
    public event EventHandler<TransactionItem>? WhatsAppClicked;

    /// <summary>حدث عند الضغط على «إرسال رسالة SMS».</summary>
    public event EventHandler<TransactionItem>? SmsClicked;

    /// <summary>حدث عند الضغط على «تعديل».</summary>
    public event EventHandler<TransactionItem>? EditClicked;

    /// <summary>حدث عند الضغط على «حذف».</summary>
    public event EventHandler<TransactionItem>? DeleteClicked;

    /// <summary>حدث عند إغلاق النافذة بزر X أو بالضغط على الخلفية المظللة.</summary>
    public event EventHandler? Closed;

    /// <summary>
    /// يهيئ كنترول تفاصيل سند القبض ويحمّل الأيقونات.
    /// </summary>
    public PaymentBondDetailsControl()
    {
        InitializeComponent();
        InitializeIcons();
        PopupLayoutHelper.AttachAdaptiveScrollHeight(this, BodyScrollView, hasFooterButton: false);
    }

    /// <summary>
    /// يعبّئ النافذة المنبثقة ببيانات سند القبض.
    /// </summary>
    /// <param name="bondTransaction">بيانات حركة سند القبض المراد عرضها.</param>
    public void Load(TransactionItem bondTransaction)
    {
        _currentBond = bondTransaction;

        TitleLabel.Text = $"تفاصيل {AccountTypeLabels.BondDefinite(bondTransaction.AccountType)}";
        SubtitleLabel.Text = $"{AccountTypeLabels.BondIndefinite(bondTransaction.AccountType)} مالي معتمد";
        AccountNameFieldLabel.Text = AccountTypeLabels.NameField(bondTransaction.AccountType);
        AccountPhoneFieldLabel.Text = AccountTypeLabels.PhoneField(bondTransaction.AccountType);
        BondCodeLabel.Text = $"#RC-{bondTransaction.Number}";
        AmountLabel.Text = $"{bondTransaction.Amount:N0} {CurrencySuffix}";
        CustomerNameLabel.Text = bondTransaction.CustomerName;
        DateLabel.Text = bondTransaction.IssueDate.Length >= 10
            ? bondTransaction.IssueDate[..10]
            : bondTransaction.IssueDate;
        PhoneLabel.Text = string.IsNullOrWhiteSpace(bondTransaction.CustomerPhone)
            ? NoPhoneText
            : bondTransaction.CustomerPhone;
        NotesLabel.Text = string.IsNullOrWhiteSpace(bondTransaction.Notes)
            ? NoNotesText
            : bondTransaction.Notes;
    }

    private void InitializeIcons()
    {
        CloseIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Close");
        BannerIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Payments");
        PersonIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Person");
        CalendarIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Calendar");
        PhoneIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Call");
        NotesIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Notes");
        WhatsAppIconPath.Data = IconGeometryHelper.GetGeometry("Icon_WhatsApp");
        SmsIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Notes");
        EditIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Edit");
        DeleteIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Delete");
    }

    private void OnWhatsAppTapped(object? sender, TappedEventArgs e)
    {
        if (_currentBond is not null) WhatsAppClicked?.Invoke(this, _currentBond);
    }

    private void OnSmsTapped(object? sender, TappedEventArgs e)
    {
        if (_currentBond is not null) SmsClicked?.Invoke(this, _currentBond);
    }

    private void OnEditTapped(object? sender, TappedEventArgs e)
    {
        if (_currentBond is not null) EditClicked?.Invoke(this, _currentBond);
    }

    private void OnDeleteTapped(object? sender, TappedEventArgs e)
    {
        if (_currentBond is not null) DeleteClicked?.Invoke(this, _currentBond);
    }

    private void OnCloseTapped(object? sender, TappedEventArgs e) => Closed?.Invoke(this, EventArgs.Empty);

    private void OnBackdropTapped(object? sender, TappedEventArgs e) => Closed?.Invoke(this, EventArgs.Empty);
}
