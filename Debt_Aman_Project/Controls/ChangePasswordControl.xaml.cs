using Debt_Aman_Project.Helpers;
using DebtAman.Logic.Services;

namespace Debt_Aman_Project.Controls;

/// <summary>
/// كنترول منبثق لتغيير الرمز السري من شاشة الإعدادات؛ يتحقق من الرمز القديم ثم يعتمد الرمز الجديد.
/// </summary>
public partial class ChangePasswordControl : ContentView
{
    /// <summary>
    /// حدث يُطلق بعد حفظ الرمز الجديد بنجاح.
    /// </summary>
    public event EventHandler? PasswordChanged;

    /// <summary>
    /// حدث يُطلق عند إغلاق الكنترول دون حفظ.
    /// </summary>
    public event EventHandler? Cancelled;

    private StoreService? _storeService;
    private bool _isSaving;

    public ChangePasswordControl()
    {
        InitializeComponent();
        InitializeIcons();
        PopupLayoutHelper.AttachAdaptiveScrollHeight(this, BodyScrollView, hasFooterButton: true);
    }

    /// <summary>
    /// يهيئ الكنترول بخدمة المتجر ويفرّغ الحقول ويضع المؤشر مباشرة في خانة الرمز القديم.
    /// </summary>
    public void Load(StoreService storeService)
    {
        _storeService = storeService;
        CurrentPasswordEntry.Text = string.Empty;
        NewPasswordEntry.Text = string.Empty;
        ConfirmPasswordEntry.Text = string.Empty;
        CurrentPasswordEntry.IsPassword = true;
        NewPasswordEntry.IsPassword = true;
        ConfirmPasswordEntry.IsPassword = true;
        CurrentEyeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Visibility");
        NewEyeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Visibility");
        ConfirmEyeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Visibility");
        HideError();

        KeyboardHelper.FocusWithKeyboard(CurrentPasswordEntry);
    }

    private void InitializeIcons()
    {
        HeaderIconPath.Data = IconGeometryHelper.GetGeometry("Icon_LockReset");
        CloseIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Close");
        CurrentLockIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Lock");
        NewLockIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Lock");
        ConfirmLockIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Lock");
        CurrentEyeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Visibility");
        NewEyeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Visibility");
        ConfirmEyeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Visibility");
        SaveIconPath.Data = IconGeometryHelper.GetGeometry("Icon_CheckCircle");
    }

    private void OnCurrentPasswordCompleted(object? sender, EventArgs e) => NewPasswordEntry.Focus();

    private void OnNewPasswordCompleted(object? sender, EventArgs e) => ConfirmPasswordEntry.Focus();

    private async void OnConfirmPasswordCompleted(object? sender, EventArgs e) => await SaveAsync();

    private void OnToggleCurrentVisibilityTapped(object? sender, TappedEventArgs e)
        => ToggleEntryVisibility(CurrentPasswordEntry, CurrentEyeIconPath);

    private void OnToggleNewVisibilityTapped(object? sender, TappedEventArgs e)
        => ToggleEntryVisibility(NewPasswordEntry, NewEyeIconPath);

    private void OnToggleConfirmVisibilityTapped(object? sender, TappedEventArgs e)
        => ToggleEntryVisibility(ConfirmPasswordEntry, ConfirmEyeIconPath);

    private static void ToggleEntryVisibility(Entry entry, Microsoft.Maui.Controls.Shapes.Path eyeIcon)
    {
        entry.IsPassword = !entry.IsPassword;
        string iconKey = entry.IsPassword ? "Icon_Visibility" : "Icon_VisibilityOff";
        eyeIcon.Data = IconGeometryHelper.GetGeometry(iconKey);
    }

    private async void OnSaveTapped(object? sender, TappedEventArgs e) => await SaveAsync();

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
            await _storeService.ChangePasswordVerifiedAsync(
                CurrentPasswordEntry.Text ?? string.Empty,
                NewPasswordEntry.Text ?? string.Empty,
                ConfirmPasswordEntry.Text ?? string.Empty);

            KeyboardHelper.HideKeyboard(CurrentPasswordEntry, NewPasswordEntry, ConfirmPasswordEntry);
            PasswordChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            ShowError(ex.Message);
        }
        catch (Exception)
        {
            ShowError("تعذّر تحديث الرمز السري حاليًا. يرجى المحاولة مرة أخرى.");
        }
        finally
        {
            _isSaving = false;
        }
    }

    private void OnCloseTapped(object? sender, TappedEventArgs e)
    {
        KeyboardHelper.HideKeyboard(CurrentPasswordEntry, NewPasswordEntry, ConfirmPasswordEntry);
        Cancelled?.Invoke(this, EventArgs.Empty);
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorBanner.IsVisible = true;
    }

    private void HideError()
    {
        ErrorBanner.IsVisible = false;
        ErrorLabel.Text = string.Empty;
    }
}
