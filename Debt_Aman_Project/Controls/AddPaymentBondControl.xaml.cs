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
    // خدمة سندات القبض من طبقة المنطق والعميل المختار حاليًا وحارس منع تكرار الحفظ.
    private PaymentBondService? _paymentBondService;
    private Customer? _customer;
    private PaymentBond? _editingBond;
    private bool _isSaving;
    private const double BusyOpacity = 0.6;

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

        // نفعّل تنسيق فواصل الآلاف على حقل قيمة السند.
        EntryDigitFormattingHelper.AttachAmountFormatting(AmountEntry);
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
        _editingBond = null;
        _isSaving = false;
        SaveButtonBorder.Opacity = 1;
        bool isSupplier = AccountTypeLabels.IsSupplier(customer.AccountType);
        TitleLabel.Text = isSupplier ? "إضافة سند سداد" : "إضافة سند قبض";
        SubtitleLabel.Text = isSupplier ? "تسجيل دفعة مالية مسدّدة للمورد" : "تسجيل دفعة مالية مستلمة";
        HeroTitleLabel.Text = isSupplier ? "سند سداد جديد" : "سند قبض جديد";
        HeroSubtitleLabel.Text = isSupplier ? "سجّل المبلغ المسدّد وأضف بيانات السند" : "سجّل المبلغ المستلم وأضف بيانات السند";
        AccountNameFieldLabel.Text = AccountTypeLabels.NameField(customer.AccountType);
        AmountCurrencyLabel.Text = CurrencyHelper.Symbol;
        SaveButtonLabel.Text = "حفظ";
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
    /// يجهّز النافذة لتعديل سند قبض حالي مع تعبئة مبلغه وملاحظاته.
    /// </summary>
    public void LoadForEdit(PaymentBondService paymentBondService, Customer customer, PaymentBond existingBond)
    {
        _paymentBondService = paymentBondService;
        _customer = customer;
        _editingBond = existingBond;
        _isSaving = false;
        SaveButtonBorder.Opacity = 1;
        bool isSupplier = AccountTypeLabels.IsSupplier(customer.AccountType);
        TitleLabel.Text = isSupplier ? $"تعديل سند سداد #RC-{existingBond.BondNumber}" : $"تعديل سند قبض #RC-{existingBond.BondNumber}";
        SubtitleLabel.Text = "تعديل مبلغ وملاحظات السند";
        HeroTitleLabel.Text = "تعديل السند";
        HeroSubtitleLabel.Text = "عدّل مبلغ أو ملاحظات السند ثم احفظ التعديلات";
        AccountNameFieldLabel.Text = AccountTypeLabels.NameField(customer.AccountType);
        AmountCurrencyLabel.Text = CurrencyHelper.Symbol;
        SaveButtonLabel.Text = "حفظ التعديل";
        CustomerNameLabel.Text = customer.Name;
        AmountEntry.Text = Math.Round(existingBond.Amount, 0, MidpointRounding.AwayFromZero).ToString("N0", CultureInfo.InvariantCulture);
        NotesEntry.Text = existingBond.Notes ?? string.Empty;
        ErrorLabel.Text = string.Empty;
        ErrorLabel.IsVisible = false;

        KeyboardHelper.FocusWithKeyboard(AmountEntry);
    }

    /// <summary>
    /// يحفظ سند القبض ويوزّعه تلقائيًا على فواتير العميل المفتوحة عبر PaymentBondService.
    /// </summary>
    public async Task<bool> SaveAsync()
    {
        // نمنع تكرار تسجيل السند عند الضغط السريع مرتين (Double-Tap).
        if (_isSaving)
        {
            return false;
        }

        ErrorLabel.IsVisible = false;

        if (_paymentBondService is null || _customer is null)
        {
            ShowError("تعذّر تجهيز بيانات الحساب أو خدمة السندات.");
            return false;
        }

        if (!DigitNormalizer.TryParseAmount(AmountEntry.Text, out decimal amount) || amount <= 0m)
        {
            ShowError("يرجى إدخال قيمة سند صحيحة أكبر من صفر.");
            AmountEntry.Focus();
            return false;
        }

        _isSaving = true;
        SaveButtonBorder.Opacity = BusyOpacity;
        try
        {
            if (_editingBond is not null)
            {
                var editedBond = new PaymentBond
                {
                    Id = _editingBond.Id,
                    BondNumber = _editingBond.BondNumber,
                    CustomerId = _editingBond.CustomerId,
                    IssueDate = _editingBond.IssueDate,
                    Amount = amount,
                    Notes = NotesEntry.Text
                };

                return await ExecuteSaveAsync(() => _paymentBondService!.UpdateAsync(editedBond));
            }

            var bond = new PaymentBond
            {
                CustomerId = _customer.Id,
                Amount = amount,
                Notes = NotesEntry.Text
            };

            return await ExecuteSaveAsync(() => _paymentBondService!.AddAsync(bond));
        }
        finally
        {
            SaveButtonBorder.Opacity = 1;
            _isSaving = false;
        }
    }

    /// <summary>
    /// ينفّذ الحفظ أو التعديل عبر PaymentBondService ويعالج أي أخطاء ويطلق حدث Saved عند النجاح.
    /// </summary>
    private async Task<bool> ExecuteSaveAsync(Func<Task<PaymentBond>> saveAction)
    {
        try
        {
            PaymentBond savedBond = await saveAction();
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

    private void OnAmountCompleted(object? sender, EventArgs e) => NotesEntry.Focus();

    private async void OnNotesCompleted(object? sender, EventArgs e) => await SaveAsync();

    private async void OnSaveTapped(object? sender, TappedEventArgs e) => await SaveAsync();

    private void OnCloseTapped(object? sender, TappedEventArgs e)
    {
        if (_isSaving)
        {
            return;
        }

        KeyboardHelper.HideKeyboard(AmountEntry, NotesEntry);
        Cancelled?.Invoke(this, EventArgs.Empty);
    }

    private void OnBackdropTapped(object? sender, TappedEventArgs e)
    {
        if (_isSaving)
        {
            return;
        }

        KeyboardHelper.HideKeyboard(AmountEntry, NotesEntry);
        Cancelled?.Invoke(this, EventArgs.Empty);
    }
}
