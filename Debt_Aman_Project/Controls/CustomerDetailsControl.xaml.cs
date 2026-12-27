using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
using DebtAman.Logic.Helpers;

namespace Debt_Aman_Project.Controls;

/// <summary>
/// كنترول النافذة المنبثقة لتفاصيل العميل؛ يعرض بطاقة الرصيد الملونة وبيانات العميل وأزرار الإجراءات.
/// لا يتصل بالـ Services ولا بقاعدة البيانات، بل يستقبل العميل عبر Load ويبلّغ الصفحة عبر الأحداث.
/// </summary>
public partial class CustomerDetailsControl : ContentView
{
    // نصوص العملة والبدائل المعتمدة (الريال اليمني).
    private static string CurrencySuffix => CurrencyHelper.Symbol;
    private const string NoPhoneText = "بدون رقم هاتف";

    // ألوان الجانب الأيمن الغامق لبطاقة الرصيد حسب الحالة.
    private static readonly Color RedAccentColor = Color.FromArgb("#8E1010");
    private static readonly Color BlueAccentColor = Color.FromArgb("#163AA3");
    private static readonly Color GreenAccentColor = Color.FromArgb("#004E37");

    // العميل المعروض حاليًا داخل النافذة المنبثقة.
    private Customer? _currentCustomer;

    /// <summary>حدث عند الضغط على زر «اتصال».</summary>
    public event EventHandler<Customer>? CallClicked;

    /// <summary>حدث عند الضغط على زر «إرسال رسالة واتساب».</summary>
    public event EventHandler<Customer>? WhatsAppClicked;

    /// <summary>حدث عند الضغط على زر «إرسال رسالة SMS».</summary>
    public event EventHandler<Customer>? SmsClicked;

    /// <summary>حدث عند الضغط على زر «تعديل العميل».</summary>
    public event EventHandler<Customer>? EditClicked;

    /// <summary>حدث عند الضغط على زر «حذف العميل».</summary>
    public event EventHandler<Customer>? DeleteClicked;

    /// <summary>حدث عند إغلاق النافذة (بزر X أو بالضغط على الخلفية المظللة).</summary>
    public event EventHandler? Closed;

    /// <summary>
    /// يهيئ كنترول تفاصيل العميل ويحمّل الأيقونات الثابتة.
    /// </summary>
    public CustomerDetailsControl()
    {
        // نهيئ عناصر XAML الخاصة بالكنترول.
        InitializeComponent();

        // نرسم الأيقونات من قاموس Icons.xaml.
        InitializeIcons();
        PopupLayoutHelper.AttachAdaptiveScrollHeight(this, BodyScrollView, hasFooterButton: false);
    }

    /// <summary>
    /// يعبّئ النافذة ببيانات العميل ويضبط لون بطاقة الرصيد حسب حالته المالية.
    /// </summary>
    /// <param name="customer">بيانات العميل المراد عرض تفاصيله.</param>
    public void Load(Customer customer, string lastPaymentDateText = "", string lastPaymentElapsedText = "", bool isOverdue = false)
    {
        // نحفظ العميل الحالي لإرساله مع الأحداث عند الضغط على الأزرار.
        _currentCustomer = customer;

        // نضبط المسميات تلقائيًا حسب نوع الحساب (عميل / مورد).
        bool isSupplier = customer.AccountType == CustomerAccountType.Supplier;
        DetailsTitleLabel.Text = isSupplier ? "تفاصيل المورد" : "تفاصيل العميل";
        DetailsSubtitleLabel.Text = isSupplier ? "بيانات المورد والرصيد الحالي" : "بيانات العميل والرصيد الحالي";
        DetailsSectionLabel.Text = isSupplier ? "بيانات المورد" : "بيانات العميل";
        NameFieldLabel.Text = isSupplier ? "اسم المورد" : "اسم العميل";
        PhoneFieldLabel.Text = isSupplier ? "رقم المورد" : "رقم العميل";
        EditButtonLabel.Text = isSupplier ? "تعديل المورد" : "تعديل العميل";
        DeleteButtonLabel.Text = isSupplier ? "حذف المورد" : "حذف العميل";

        // نعرض الاسم والهاتف والحد الائتماني بالريال اليمني.
        NameLabel.Text = customer.Name;
        PhoneLabel.Text = string.IsNullOrWhiteSpace(customer.Phone) ? NoPhoneText : customer.Phone;
        CreditLimitLabel.Text = $"{customer.CreditLimit:N0} {CurrencySuffix}";

        // نعرض سطر آخر سداد (التاريخ يمينًا والمدة يسارًا) مع تمييزه بالأحمر عند التأخر.
        ApplyLastPaymentStyle(lastPaymentDateText, lastPaymentElapsedText, isOverdue);

        // نعرض الرصيد بالقيمة المطلقة ونضبط لون بطاقة الرصيد حسب نوع الحساب.
        decimal displayAmount = Math.Abs(customer.Balance);
        BalanceLabel.Text = $"{displayAmount:N0} {CurrencySuffix}";
        ApplyBalanceBannerStyle(customer.Balance, customer.AccountType);
    }

    /// <summary>
    /// يعرض تاريخ آخر سداد يمينًا والمدة المنقضية يسارًا ويلوّن الشريط بالأحمر الفاتح عند التأخر.
    /// </summary>
    private void ApplyLastPaymentStyle(string dateText, string elapsedText, bool isOverdue)
    {
        LastPaymentBanner.IsVisible = !string.IsNullOrWhiteSpace(dateText);
        LastPaymentLabel.Text = dateText;
        LastPaymentElapsedLabel.Text = elapsedText;
        LastPaymentElapsedLabel.IsVisible = !string.IsNullOrWhiteSpace(elapsedText);

        Color bgColor = GetColorResource(isOverdue ? "ErrorRedContainer" : "LightSurfaceLowest");
        Color strokeColor = GetColorResource(isOverdue ? "ErrorRed" : "LightOutlineVariant");
        Color textColor = GetColorResource(isOverdue ? "ErrorRed" : "LightOnSurface");
        Color elapsedColor = GetColorResource(isOverdue ? "ErrorRed" : "LightOnSurfaceVariant");

        LastPaymentBanner.BackgroundColor = bgColor;
        LastPaymentBanner.Stroke = strokeColor;
        LastPaymentLabel.TextColor = textColor;
        LastPaymentElapsedLabel.TextColor = elapsedColor;
        LastPaymentIconPath.Fill = textColor;
    }

    /// <summary>
    /// يضبط لون ونص بطاقة الرصيد حسب نوع الحساب (عميل / مورد).
    /// </summary>
    private void ApplyBalanceBannerStyle(decimal balance, CustomerAccountType accountType)
    {
        string statusText = AccountTypeLabels.BalanceStatusLabel(balance, accountType);

        if (balance > 0m)
        {
            SetBannerVisuals("ErrorRed", RedAccentColor, "Icon_CallMade", statusText);
            return;
        }

        if (balance < 0m)
        {
            SetBannerVisuals("CreditBlue", BlueAccentColor, "Icon_CallReceived", statusText);
            return;
        }

        SetBannerVisuals("SuccessGreen", GreenAccentColor, "Icon_CheckCircle", statusText);
    }

    /// <summary>
    /// يطبّق ألوان وأيقونة ونص حالة بطاقة الرصيد.
    /// </summary>
    private void SetBannerVisuals(string mainColorKey, Color accentColor, string iconKey, string statusText)
    {
        BalanceCardBorder.BackgroundColor = GetColorResource(mainColorKey);
        BalanceAccentBox.BackgroundColor = accentColor;
        StatusIconPath.Data = IconGeometryHelper.GetGeometry(iconKey);
        StatusTextLabel.Text = statusText;
    }

    /// <summary>
    /// يحمّل جميع الأيقونات الثابتة داخل الكنترول من قاموس Icons.xaml.
    /// </summary>
    private void InitializeIcons()
    {
        CloseIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Close");
        WalletIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Wallet");
        PersonIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Person");
        PhoneFieldIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Call");
        LastPaymentIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Payments");
        CreditLimitIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Speed");
        CallButtonIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Call");
        WhatsAppIconPath.Data = IconGeometryHelper.GetGeometry("Icon_WhatsApp");
        SmsIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Notes");
        EditIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Edit");
        DeleteIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Delete");
    }

    /// <summary>
    /// يجلب لونًا من موارد التطبيق باستخدام مفتاحه.
    /// </summary>
    private static Color GetColorResource(string key)
    {
        if (Application.Current?.Resources.TryGetValue(key, out object? value) == true && value is Color color)
        {
            return color;
        }

        return Colors.Black;
    }

    private void OnCallTapped(object? sender, TappedEventArgs e)
    {
        if (_currentCustomer is not null) CallClicked?.Invoke(this, _currentCustomer);
    }

    private void OnWhatsAppTapped(object? sender, TappedEventArgs e)
    {
        if (_currentCustomer is not null) WhatsAppClicked?.Invoke(this, _currentCustomer);
    }

    private void OnSmsTapped(object? sender, TappedEventArgs e)
    {
        if (_currentCustomer is not null) SmsClicked?.Invoke(this, _currentCustomer);
    }

    private void OnEditTapped(object? sender, TappedEventArgs e)
    {
        if (_currentCustomer is not null) EditClicked?.Invoke(this, _currentCustomer);
    }

    private void OnDeleteTapped(object? sender, TappedEventArgs e)
    {
        if (_currentCustomer is not null) DeleteClicked?.Invoke(this, _currentCustomer);
    }

    private void OnCloseTapped(object? sender, TappedEventArgs e)
    {
        Closed?.Invoke(this, EventArgs.Empty);
    }

    private void OnBackdropTapped(object? sender, TappedEventArgs e)
    {
        Closed?.Invoke(this, EventArgs.Empty);
    }
}
