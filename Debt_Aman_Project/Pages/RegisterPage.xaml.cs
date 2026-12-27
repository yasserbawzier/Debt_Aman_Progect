using Debt_Aman_Project.Controls;
using Debt_Aman_Project.Helpers;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Services;

namespace Debt_Aman_Project.Pages;

/// <summary>
/// شاشة تسجيل حساب متجر جديد؛ تستقبل اسم المتجر ورقمه وكلمة المرور وتحفظها وترفعها لـ Google Sheets.
/// </summary>
public partial class RegisterPage : ContentPage
{
    // خدمة المزامنة السحابية التي تتحقق أونلاين وتسجّل المتجر واشتراكه التجريبي.
    private readonly CloudSyncService _cloudSyncService;

    // خدمة بدء التشغيل لضمان جاهزية قاعدة البيانات قبل التسجيل.
    private readonly AppStartupService _appStartupService;

    // شفافية الزر أثناء تنفيذ الطلب لإعطاء إشعار بصري بالانتظار.
    private const double BusyButtonOpacity = 0.65;

    // علم يمنع تكرار استدعاء الحفظ عند الضغط المزدوج السريع.
    private bool _isSubmitting;
    private string _selectedCurrencyCode = CurrencyHelper.YemeniRialCode;

    /// <summary>
    /// يهيئ شاشة التسجيل ويحمّل مسارات الأيقونات من قاموس الموارد.
    /// </summary>
    public RegisterPage(CloudSyncService cloudSyncService, AppStartupService appStartupService)
    {
        // نبني عناصر XAML الخاصة بالصفحة.
        InitializeComponent();

        // نحفظ مراجع خدمات طبقة المنطق المحقونة.
        _cloudSyncService = cloudSyncService;
        _appStartupService = appStartupService;

        // نربط الأيقونات الرسومية بحقول الإدخال وزر الدخول.
        InitializeIcons();
        PageKeyboardScrollHelper.Attach(this, PageScrollView);
    }

    /// <summary>
    /// يُستدعى عند ظهور الصفحة لتفريغ كلمة المرور وضمان جاهزية قاعدة البيانات.
    /// </summary>
    protected override async void OnAppearing()
    {
        // نستدعي السلوك الافتراضي لظهور الصفحة.
        base.OnAppearing();

        // نفرّغ حقل كلمة المرور للأمان عند العودة للشاشة.
        PasswordEntry.Text = string.Empty;

        try
        {
            // نضمن تهيئة جداول قاعدة البيانات قبل أي عملية تسجيل.
            await _appStartupService.InitializeAppAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر تهيئة قاعدة البيانات المحلية.", "حسناً");
        }
    }

    /// <summary>
    /// يحمّل مسارات الأيقونات المتجهة لعناصر الشاشة.
    /// </summary>
    private void InitializeIcons()
    {
        // نربط كل Path بمفتاح الأيقونة المقابل في Icons.xaml.
        StoreIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Storefront");
        PhoneIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Call");
        LockIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Lock");
        EyeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Visibility");
        LoginButtonIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Login");
    }

    /// <summary>
    /// ينقّي حقل رقم المتجر ليقبل الأرقام فقط ويحوّل الأرقام العربية إلى إنجليزية فورًا.
    /// </summary>
    private void OnStorePhoneTextChanged(object? sender, TextChangedEventArgs e)
    {
        // نتجاوز المعالجة إذا كان النص فارغًا.
        if (string.IsNullOrEmpty(e.NewTextValue))
        {
            return;
        }

        // نطبّع الأرقام ونحتفظ بالخانات الرقمية فقط.
        string normalized = DigitNormalizer.NormalizeToEnglishDigits(e.NewTextValue);
        string digitsOnly = new string(normalized.Where(char.IsDigit).ToArray());

        if (StorePhoneEntry.Text != digitsOnly)
        {
            EntryDigitFormattingHelper.DeferSanitizedTextUpdate(StorePhoneEntry, digitsOnly);
        }
    }

    /// <summary>
    /// ينتقل بالمؤشر من اسم المتجر إلى رقم المتجر عند ضغط Enter.
    /// </summary>
    private void OnStoreNameCompleted(object? sender, EventArgs e)
    {
        // ننقل التركيز لحقل رقم المتجر.
        StorePhoneEntry.Focus();
    }

    /// <summary>
    /// ينتقل بالمؤشر من رقم المتجر إلى كلمة المرور عند ضغط Enter.
    /// </summary>
    private void OnStorePhoneCompleted(object? sender, EventArgs e)
    {
        // ننقل التركيز لحقل كلمة المرور.
        PasswordEntry.Focus();
    }

    /// <summary>
    /// ينفّذ التسجيل مباشرة عند ضغط Enter داخل حقل كلمة المرور.
    /// </summary>
    private async void OnPasswordCompleted(object? sender, EventArgs e)
    {
        // نستدعي عملية حفظ الحساب الجديد.
        await SubmitRegistrationAsync();
    }

    /// <summary>
    /// يبدّل إظهار أو إخفاء نص كلمة المرور ويغيّر أيقونة العين.
    /// </summary>
    private void OnTogglePasswordVisibilityTapped(object? sender, TappedEventArgs e)
    {
        // نعكس حالة الإخفاء ونحدّث أيقونة العين بما يطابق الحالة الجديدة.
        PasswordEntry.IsPassword = !PasswordEntry.IsPassword;
        string iconKey = PasswordEntry.IsPassword ? "Icon_Visibility" : "Icon_VisibilityOff";
        EyeIconPath.Data = IconGeometryHelper.GetGeometry(iconKey);

        // نعيد حقل كلمة المرور للتركيز حتى تبقى الكتابة مرئية فوق الكيبورد.
        Dispatcher.Dispatch(() => PasswordEntry.Focus());
    }

    private void OnYerCurrencyTapped(object? sender, TappedEventArgs e) => SelectCurrency(CurrencyHelper.YemeniRialCode);

    private void OnSarCurrencyTapped(object? sender, TappedEventArgs e) => SelectCurrency(CurrencyHelper.SaudiRiyalCode);

    private void SelectCurrency(string currencyCode)
    {
        _selectedCurrencyCode = currencyCode;
        bool isSar = string.Equals(currencyCode, CurrencyHelper.SaudiRiyalCode, StringComparison.OrdinalIgnoreCase);

        Color activeBg = Application.Current?.Resources.TryGetValue("BrandNavy", out object? bg) == true && bg is Color cBg ? cBg : Colors.DarkBlue;
        Color inactiveFg = Application.Current?.Resources.TryGetValue("LightOnSurfaceVariant", out object? fg) == true && fg is Color cFg ? cFg : Colors.Gray;

        YerCurrencyButton.BackgroundColor = isSar ? Colors.Transparent : activeBg;
        YerCurrencyLabel.TextColor = isSar ? inactiveFg : Colors.White;
        YerCurrencyLabel.FontFamily = isSar ? "CairoSemiBold" : "CairoBold";

        SarCurrencyButton.BackgroundColor = isSar ? activeBg : Colors.Transparent;
        SarCurrencyLabel.TextColor = isSar ? Colors.White : inactiveFg;
        SarCurrencyLabel.FontFamily = isSar ? "CairoBold" : "CairoSemiBold";
    }

    /// <summary>
    /// يُستدعى عند الضغط على زر تسجيل الدخول لإنشاء حساب المتجر الجديد.
    /// </summary>
    private async void OnRegisterTapped(object? sender, TappedEventArgs e)
    {
        // نستدعي عملية حفظ الحساب الجديد.
        await SubmitRegistrationAsync();
    }

    /// <summary>
    /// يرسل بيانات المتجر الجديد لطبقة المنطق وينقل المستخدم لشاشة العملاء عند النجاح.
    /// </summary>
    private async Task SubmitRegistrationAsync()
    {
            // نمنع الإرسال المتكرر أثناء تنفيذ العملية.
        if (_isSubmitting)
        {
            return;
        }

        _isSubmitting = true;
        RegisterButton.Opacity = BusyButtonOpacity;
        try
        {
            // نطلب من خدمة المزامنة التحقق من الرقم والموافقة على سياسة الخصوصية وحفظ المتجر واشتراكه محليًا.
            await _cloudSyncService.RegisterStoreWithSyncAsync(
                StoreNameEntry.Text ?? string.Empty,
                StorePhoneEntry.Text ?? string.Empty,
                PasswordEntry.Text ?? string.Empty,
                DeviceIdHelper.GetOrCreateDeviceId(),
                PrivacyCheckBox.IsChecked);

            // نحفظ عملة التعامل المختارة قبل الانتقال إلى الشاشة الرئيسية.
            AppFeaturePreferences.CurrencyCode = _selectedCurrencyCode;

            // نوجّه المستخدم مباشرة إلى الشاشة الرئيسية (العملاء).
            await Shell.Current.GoToAsync("//ClientsPage");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // نعرض رسالة التنبيه العربية القادمة من طبقة المنطق أو السكربت.
            await DisplayAlertAsync("تنبيه", ex.Message, "حسناً");
        }
        catch (Exception)
        {
            // نعرض رسالة عامة واضحة عند حدوث خطأ غير متوقع.
            await DisplayAlertAsync("تنبيه", "تعذّر حفظ حساب المتجر الجديد. يرجى المحاولة مرة أخرى.", "حسناً");
        }
        finally
        {
            RegisterButton.Opacity = 1;
            _isSubmitting = false;
        }
    }

    /// <summary>
    /// يفتح صفحة سياسة الخصوصية وشروط الاستخدام الرسمية في المتصفح ليقرأها صاحب المتجر قبل الموافقة.
    /// </summary>
    private async void OnOpenPrivacyPolicyTapped(object? sender, TappedEventArgs e)
    {
        try
        {
            await Launcher.Default.OpenAsync("https://debtaman.com/privacy.html");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("سياسة الخصوصية", "يمكنك الاطلاع على سياسة الخصوصية عبر الموقع: https://debtaman.com/privacy.html", "حسناً");
        }
    }

    /// <summary>
    /// ينقل المستخدم إلى شاشة تسجيل الدخول بحساب متجر حالي مع منع التحويل التلقائي والتداخل أثناء الإرسال.
    /// </summary>
    private async void OnGoToExistingAccountTapped(object? sender, TappedEventArgs e)
    {
        if (_isSubmitting)
        {
            return;
        }

        // نخبر شاشة الدخول أن الانتقال تم باختيار المستخدم ليبقى فيها حتى لو القاعدة فارغة.
        LoginPage.AllowEmptyStoreViewOnce = true;
        await SafeUiHelper.GoToRouteSafeAsync("//LoginPage");
    }
}
