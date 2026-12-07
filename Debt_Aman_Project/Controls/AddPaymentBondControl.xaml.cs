using System.Globalization;
using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Services;

namespace Debt_Aman_Project.Controls;

/// <summary>
/// كنترول النافذة المنبثقة لإضافة سند قبض (سداد) جديد للعميل.
/// يدعم التنقل السريع بزر Enter (القيمة ← الملاحظات ← الحفظ) والتوزيع التلقائي عبر PaymentBondService.
/// </summary>
public partial class AddPaymentBondControl : ContentView
{
    // خدمة سندات القبض من طبقة المنطق والعميل المختار حاليًا.
    private PaymentBondService? _paymentBondService;
    private Customer? _customer;

    /// <summary>
    /// حدث يُطلق بعد نجاح حفظ سند القبض وتوزيعه في قاعدة البيانات.
    /// </summary>
    public event EventHandler<PaymentBond>? Saved;

    /// <summary>
    /// حدث يُطلق عند إغلاق النافذة المنبثقة بزر X أو بالضغط على الخلفية المظللة.
    /// </summary>
    public event EventHandler? Cancelled;

    /// <summary>
    /// يهيئ كنترول سند القبض ويحمّل الأيقونات.
    /// </summary>
    public AddPaymentBondControl()
    {
        InitializeComponent();
        InitializeIcons();
        PopupLayoutHelper.AttachAdaptiveScrollHeight(this, BodyScrollView, hasFooterButton: true);
    }

    /// <summary>
    /// يجهّز النافذة لعميل محدد ويضع التركيز (Focus) تلقائيًا داخل حقل قيمة السند.
    /// </summary>
    /// <param name="paymentBondService">خدمة سندات القبض في طبقة المنطق.</param>
    /// <param name="customer">العميل المسدّد.</param>
    public void Load(PaymentBondService paymentBondService, Customer customer)
    {
        _paymentBondService = paymentBondService;
        _customer = customer;
        CustomerNameLabel.Text = customer.Name;

        // نفرّغ الحقول ونخفي أي رسالة خطأ سابقة.
        AmountEntry.Text = string.Empty;
        NotesEntry.Text = string.Empty;
        ErrorLabel.Text = string.Empty;
        ErrorLabel.IsVisible = false;

        // نضع مؤشر الكتابة تلقائيًا داخل حقل قيمة السند ونفتح لوحة المفاتيح فور ظهور النافذة المنبثقة.
        KeyboardHelper.FocusWithKeyboard(AmountEntry);
    }

    /// <summary>
    /// يحفظ سند القبض ويوزّعه تلقائيًا على فواتير العميل المفتوحة عبر PaymentBondService.
    /// </summary>
    public async Task<bool> SaveAsync()
    {
        ErrorLabel.IsVisible = false;

        if (_paymentBondService is null || _customer is null)
        {
            ShowError("تعذّر تجهيز بيانات العميل أو خدمة السندات.");
            return false;
        }

        string normalized = DigitNormalizer.NormalizeToEnglishDigits((AmountEntry.Text ?? string.Empty).Trim());
        if (!decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal amount) || amount <= 0m)
        {
            ShowError("يرجى إدخال قيمة سند صحيحة أكبر من صفر.");
            AmountEntry.Focus();
            return false;
        }

        var bond = new PaymentBond
        {
            CustomerId = _customer.Id,
            Amount = amount,
            Notes = NotesEntry.Text
        };

        return await ExecuteSaveAsync(bond);
    }

    /// <summary>
    /// ينفّذ الحفظ عبر PaymentBondService ويعالج أي أخطاء ويطلق حدث Saved عند النجاح.
    /// </summary>
    private async Task<bool> ExecuteSaveAsync(PaymentBond bond)
    {
        try
        {
            PaymentBond savedBond = await _paymentBondService!.AddAsync(bond);
            KeyboardHelper.HideKeyboard(AmountEntry, NotesEntry);
            Saved?.Invoke(this, savedBond);
            return true;
        }
        catch (ArgumentException ex)
        {
            ShowError(ex.Message);
            return false;
        }
        catch (Exception)
        {
            ShowError("حدث خطأ أثناء حفظ سند القبض. يرجى المحاولة مرة أخرى.");
            return false;
        }
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }

    private void InitializeIcons()
    {
        CloseIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Close");
        HeroIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Payments");
        CustomerIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Person");
        AmountIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Payments");
        NotesIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Notes");
        SaveIconPath.Data = IconGeometryHelper.GetGeometry("Icon_CheckCircle");
    }

    /// <summary>
    /// يمنع إدخال الأحرف في حقل قيمة السند ويحوّل الأرقام العربية لإنجليزية لحظيًا.
    /// </summary>
    private void OnAmountTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is not Entry entry || string.IsNullOrEmpty(e.NewTextValue))
        {
            return;
        }

        string normalized = DigitNormalizer.NormalizeToEnglishDigits(e.NewTextValue);
        string digitsOnly = new string(normalized.Where(char.IsDigit).ToArray());

        if (digitsOnly != e.NewTextValue)
        {
            entry.Text = digitsOnly;
            entry.CursorPosition = digitsOnly.Length;
        }
    }

    private void OnAmountCompleted(object? sender, EventArgs e) => NotesEntry.Focus();

    private async void OnNotesCompleted(object? sender, EventArgs e) => await SaveAsync();

    private async void OnSaveTapped(object? sender, TappedEventArgs e) => await SaveAsync();

    private void OnCloseTapped(object? sender, TappedEventArgs e)
    {
        KeyboardHelper.HideKeyboard(AmountEntry, NotesEntry);
        Cancelled?.Invoke(this, EventArgs.Empty);
    }

    private void OnBackdropTapped(object? sender, TappedEventArgs e)
    {
        KeyboardHelper.HideKeyboard(AmountEntry, NotesEntry);
        Cancelled?.Invoke(this, EventArgs.Empty);
    }
}
