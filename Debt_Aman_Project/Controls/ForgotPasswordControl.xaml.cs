using Debt_Aman_Project.Helpers;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Services;

namespace Debt_Aman_Project.Controls;

/// <summary>
/// كنترول منبثق لاستعادة كلمة المرور عبر التحقق من رقم المتجر المسجل واعتماد كلمة المرور الجديدة.
/// </summary>
public partial class ForgotPasswordControl : ContentView
{
    /// <summary>
    /// حدث يُطلق بعد اعتماد كلمة المرور الجديدة بنجاح لتغلق الصفحة الكنترول.
    /// </summary>
    public event EventHandler? PasswordResetSucceeded;

    /// <summary>
    /// حدث يُطلق عند إغلاق الكنترول دون حفظ.
    /// </summary>
    public event EventHandler? Cancelled;

    // مرجع خدمة المتجر المُمرّر من الصفحة عبر دالة Load.
    private StoreService? _storeService;

    // مهلة قصيرة لوضع المؤشر تلقائيًا على حقل رقم المتجر عند الفتح.
    private const int FocusDelayMs = 120;

    // علم يمنع تكرار تنفيذ الحفظ عند الضغط السريع.
    private bool _isSaving;

    /// <summary>
    /// يهيئ الكنترول ويحمّل الأيقونات الرسومية.
    /// </summary>
    public ForgotPasswordControl()
    {
        // نبني عناصر XAML الخاصة بالكنترول.
        InitializeComponent();

        // نربط الأيقونات المتجهة من قاموس Icons.xaml.
        InitializeIcons();
        PopupLayoutHelper.AttachAdaptiveScrollHeight(this, BodyScrollView, hasFooterButton: true);
    }

    /// <summary>
    /// يهيّئ الكنترول بخدمة المتجر ويفرّغ الحقول السابقة ويضع المؤشر على رقم المتجر.
    /// </summary>
    public void Load(StoreService storeService)
    {
        // نحفظ مرجع خدمة المتجر ونعيد ضبط الحالة الافتراضية للحقول.
        _storeService = storeService;
        StorePhoneEntry.Text = string.Empty;
        NewPasswordEntry.Text = string.Empty;
        ConfirmPasswordEntry.Text = string.Empty;
        NewPasswordEntry.IsPassword = true;
        ConfirmPasswordEntry.IsPassword = true;
        NewEyeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Visibility");
        ConfirmEyeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Visibility");
        HideError();

        // نضع المؤشر في خانة رقم المتجر فور فتح النافذة.
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(FocusDelayMs), () => StorePhoneEntry.Focus());
    }

    /// <summary>
    /// يحمّل مسارات الأيقونات من قاموس الموارد.
    /// </summary>
    private void InitializeIcons()
    {
        HeaderIconPath.Data = IconGeometryHelper.GetGeometry("Icon_LockReset");
        CloseIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Close");
        PhoneIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Call");
        NewLockIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Lock");
        ConfirmLockIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Lock");
        NewEyeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Visibility");
        ConfirmEyeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Visibility");
        SaveIconPath.Data = IconGeometryHelper.GetGeometry("Icon_CheckCircle");
    }

    /// <summary>
    /// ينقّي حقل رقم المتجر ليقبل الأرقام فقط ويحوّل الأرقام العربية إلى إنجليزية.
    /// </summary>
    private void OnStorePhoneTextChanged(object? sender, TextChangedEventArgs e)
    {
        HideError();
        if (string.IsNullOrEmpty(e.NewTextValue))
        {
            return;
        }

        string normalized = DigitNormalizer.NormalizeToEnglishDigits(e.NewTextValue);
        string digitsOnly = new string(normalized.Where(char.IsDigit).ToArray());

        if (StorePhoneEntry.Text != digitsOnly)
        {
            EntryDigitFormattingHelper.DeferSanitizedTextUpdate(StorePhoneEntry, digitsOnly);
        }
    }

    /// <summary>
    /// ينقل المؤشر من رقم المتجر إلى كلمة المرور الجديدة عند ضغط Enter.
    /// </summary>
    private void OnStorePhoneCompleted(object? sender, EventArgs e)
    {
        NewPasswordEntry.Focus();
    }

    /// <summary>
    /// ينقل المؤشر من كلمة المرور الجديدة إلى تأكيد كلمة المرور عند ضغط Enter.
    /// </summary>
    private void OnNewPasswordCompleted(object? sender, EventArgs e)
    {
        ConfirmPasswordEntry.Focus();
    }

    /// <summary>
    /// ينفّذ الحفظ مباشرة عند ضغط Enter في خانة تأكيد كلمة المرور.
    /// </summary>
    private async void OnConfirmPasswordCompleted(object? sender, EventArgs e)
    {
        await SaveAsync();
    }

    /// <summary>
    /// يبدّل إظهار وإخفاء كلمة المرور الجديدة.
    /// </summary>
    private void OnToggleNewPasswordVisibilityTapped(object? sender, TappedEventArgs e)
    {
        ToggleEntryVisibility(NewPasswordEntry, NewEyeIconPath);
    }

    /// <summary>
    /// يبدّل إظهار وإخفاء تأكيد كلمة المرور الجديدة.
    /// </summary>
    private void OnToggleConfirmPasswordVisibilityTapped(object? sender, TappedEventArgs e)
    {
        ToggleEntryVisibility(ConfirmPasswordEntry, ConfirmEyeIconPath);
    }

    /// <summary>
    /// دالة مشتركة لعكس حالة إخفاء أي حقل كلمة مرور وتحديث أيقونة العين الخاصة به.
    /// </summary>
    private static void ToggleEntryVisibility(Entry entry, Microsoft.Maui.Controls.Shapes.Path eyeIcon)
    {
        entry.IsPassword = !entry.IsPassword;
        string iconKey = entry.IsPassword ? "Icon_Visibility" : "Icon_VisibilityOff";
        eyeIcon.Data = IconGeometryHelper.GetGeometry(iconKey);
    }

    /// <summary>
    /// يُستدعى عند الضغط على زر اعتماد كلمة المرور الجديدة.
    /// </summary>
    private async void OnSaveTapped(object? sender, TappedEventArgs e)
    {
        await SaveAsync();
    }

    /// <summary>
    /// يطلب من خدمة المتجر التحقق من رقم المتجر واعتماد كلمة المرور الجديدة.
    /// </summary>
    private async Task SaveAsync()
    {
        if (_isSaving || _storeService is null)
        {
            return;
        }

        HideError();
        _isSaving = true;
        try
        {
            // نمرّر رقم المتجر وكلمة المرور الجديدة وتأكيدها لطبقة المنطق.
            await _storeService.ResetPasswordByStorePhoneAsync(
                StorePhoneEntry.Text ?? string.Empty,
                NewPasswordEntry.Text ?? string.Empty,
                ConfirmPasswordEntry.Text ?? string.Empty);

            // نخبر الصفحة بنجاح اعتماد كلمة المرور الجديدة.
            PasswordResetSucceeded?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            ShowError(ex.Message);
        }
        catch (Exception)
        {
            ShowError("تعذّر تحديث كلمة المرور حاليًا. يرجى المحاولة مرة أخرى.");
        }
        finally
        {
            _isSaving = false;
        }
    }

    /// <summary>
    /// يُستدعى عند ضغط زر X أو الخلفية المظللة لإغلاق النافذة.
    /// </summary>
    private void OnCloseTapped(object? sender, TappedEventArgs e)
    {
        Cancelled?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// يعرض رسالة خطأ واضحة داخل الكنترول.
    /// </summary>
    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorBanner.IsVisible = true;
    }

    /// <summary>
    /// يخفي شريط الخطأ داخل الكنترول.
    /// </summary>
    private void HideError()
    {
        ErrorBanner.IsVisible = false;
        ErrorLabel.Text = string.Empty;
    }
}
