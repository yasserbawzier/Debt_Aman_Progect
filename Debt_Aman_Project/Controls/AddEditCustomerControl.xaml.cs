using System.Globalization;
using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Services;

namespace Debt_Aman_Project.Controls;

/// <summary>
/// كنترول إضافة وتعديل العميل كشاشة منبثقة؛ يحتوي على enum الوضع والكونستركتور ودالة SaveAsync
/// التي تحدد تلقائيًا هل العملية إضافة جديدة أم تعديل وتنفّذها عبر ICustomerService.
/// </summary>
public partial class AddEditCustomerControl : ContentView
{
    /// <summary>
    /// يحدد وضع عمل الكنترول: إضافة عميل جديد أو تعديل عميل موجود.
    /// </summary>
    public enum CustomerFormMode
    {
        /// <summary>وضع إضافة عميل جديد.</summary>
        Add,

        /// <summary>وضع تعديل عميل موجود.</summary>
        Edit
    }

    // خدمة العملاء من طبقة المنطق لتنفيذ الإضافة أو التعديل.
    private CustomerService? _customerService;

    // العميل الجاري تعديله حاليًا (يكون null في حالة إضافة عميل جديد).
    private Customer? _editingCustomer;

    // نوع الحساب الحالي (عميل أو مورد) وحارسا منع تكرار الحفظ ومنتقي جهات الاتصال.
    private CustomerAccountType _accountType = CustomerAccountType.Customer;
    private bool _isSaving;
    private bool _isPickingContact;
    private const double BusyOpacity = 0.6;

    /// <summary>
    /// الوضع الحالي للكنترول (Add للإضافة أو Edit للتعديل).
    /// </summary>
    public CustomerFormMode Mode { get; private set; } = CustomerFormMode.Add;

    /// <summary>
    /// حدث يُطلق بعد نجاح الحفظ في قاعدة البيانات ويمرّر بيانات العميل للصفحة لتحديث العرض.
    /// </summary>
    public event EventHandler<Customer>? Saved;

    /// <summary>
    /// حدث يُطلق عند ضغط المستخدم على زر الإغلاق X أو الخلفية المظللة.
    /// </summary>
    public event EventHandler? Cancelled;

    /// <summary>
    /// يهيئ كنترول إضافة وتعديل العميل بوضع الإضافة الافتراضي (مطلوب لاستخدامه داخل XAML).
    /// </summary>
    public AddEditCustomerControl()
    {
        // نهيئ عناصر XAML الخاصة بالكنترول.
        InitializeComponent();

        // نرسم الأيقونات من قاموس الأيقونات الموحّد.
        InitializeIcons();
        PopupLayoutHelper.AttachAdaptiveScrollHeight(this, BodyScrollView, hasFooterButton: true);

        // نفعّل تنسيق فواصل الآلاف على حقل سقف الدين فقط (بدون رقم الجوال).
        EntryDigitFormattingHelper.AttachAmountFormatting(CreditLimitEntry);
    }

    /// <summary>
    /// يهيئ الكنترول مباشرةً بخدمة العملاء وببيانات عميل للتعديل أو بـ null للإضافة الجديدة.
    /// </summary>
    /// <param name="customerService">واجهة خدمة العملاء في طبقة المنطق.</param>
    /// <param name="customerToEdit">بيانات العميل المراد تعديله، أو null لإضافة عميل جديد.</param>
    public AddEditCustomerControl(CustomerService customerService, Customer? customerToEdit = null) : this()
    {
        // نضبط الخدمة والوضع ونعبّئ الحقول تلقائيًا.
        Load(customerService, customerToEdit);
    }

    /// <summary>
    /// يجهّز الكنترول للإضافة (عند تمرير null) أو للتعديل (عند تمرير بيانات عميل) ويضع التركيز على الاسم.
    /// </summary>
    /// <param name="customerService">واجهة خدمة العملاء في طبقة المنطق.</param>
    /// <param name="customerToEdit">بيانات العميل المراد تعديله، أو null لإضافة عميل جديد.</param>
    public void Load(
        CustomerService customerService,
        Customer? customerToEdit = null,
        CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        // نحفظ خدمة العملاء والعميل المراد تعديله ونوع الحساب ونعيد حالة الحارس ونخفي أي خطأ سابق.
        _customerService = customerService;
        _editingCustomer = customerToEdit;
        _accountType = customerToEdit?.AccountType ?? accountType;
        _isSaving = false;
        SaveButtonBorder.Opacity = 1;
        CreditLimitCurrencyLabel.Text = CurrencyHelper.Symbol;
        ErrorLabel.Text = string.Empty;
        ErrorLabel.IsVisible = false;

        // نضبط العناوين والحقول حسب وضع الإضافة أو التعديل.
        if (customerToEdit is null)
        {
            ApplyAddMode();
        }
        else
        {
            ApplyEditMode(customerToEdit);
        }

        // نضع مؤشر الكتابة تلقائيًا داخل حقل اسم العميل ونفتح لوحة المفاتيح فور ظهور النافذة المنبثقة.
        KeyboardHelper.FocusWithKeyboard(NameEntry);
    }

    /// <summary>
    /// دالة عامة تنفّذ الحفظ مباشرةً: إذا كان الوضع Add تضيف عميلًا جديدًا، وإذا كان Edit تعدّل العميل الحالي.
    /// </summary>
    /// <returns>true إذا نجح الحفظ، وfalse إذا فشل التحقق أو حدث خطأ.</returns>
    public async Task<bool> SaveAsync()
    {
        // نمنع تكرار الحفظ عند الضغط السريع مرتين (Double-Tap).
        if (_isSaving)
        {
            return false;
        }

        // نخفي رسالة الخطأ السابقة قبل محاولة الحفظ الجديدة.
        ErrorLabel.IsVisible = false;

        if (_customerService is null)
        {
            ShowError("تعذّر الاتصال بخدمة الحسابات. يرجى إعادة فتح النافذة.");
            return false;
        }

        // نقرأ قيمة الحد الائتماني، وإذا كان الحقل فارغًا نعتبرها 0.
        if (!TryParseCreditLimit(out decimal creditLimit))
        {
            ShowError("يرجى إدخال رقم صحيح في حقل سقف الدين.");
            CreditLimitEntry.Focus();
            return false;
        }

        _isSaving = true;
        SaveButtonBorder.Opacity = BusyOpacity;
        try
        {
            // نجهّز كائن العميل من مدخلات المستخدم ثم ننفّذ الإضافة أو التعديل حسب Mode.
            Customer customer = BuildCustomerFromInputs(creditLimit);
            return await ExecuteSaveAsync(customer);
        }
        finally
        {
            SaveButtonBorder.Opacity = 1;
            _isSaving = false;
        }
    }

    /// <summary>
    /// ينفّذ الإضافة الجديدة أو التعديل عبر ICustomerService حسب Mode ويعرض أي رسالة خطأ للمستخدم.
    /// </summary>
    private async Task<bool> ExecuteSaveAsync(Customer customer)
    {
        try
        {
            if (Mode == CustomerFormMode.Add)
            {
                await _customerService!.AddAsync(customer);
            }
            else
            {
                await _customerService!.UpdateAsync(customer);
            }

            // نخفي لوحة المفاتيح تلقائيًا بعد الحفظ ثم نبلّغ الصفحة لتغلق النافذة وتحدّث القائمة.
            KeyboardHelper.HideKeyboard(NameEntry, PhoneEntry, CreditLimitEntry);
            Saved?.Invoke(this, customer);
            return true;
        }
        catch (ArgumentException ex)
        {
            ShowError(ex.Message);
            return false;
        }
        catch (Exception)
        {
            ShowError($"حدث خطأ أثناء حفظ بيانات {AccountTypeLabels.RoleDefinite(_accountType)}. يرجى المحاولة مرة أخرى.");
            return false;
        }
    }

    /// <summary>
    /// يجمع مدخلات الحقول في كائن Customer مع الحفاظ على معرّف العميل في وضع التعديل.
    /// </summary>
    private Customer BuildCustomerFromInputs(decimal creditLimit)
    {
        return new Customer
        {
            Id = Mode == CustomerFormMode.Edit ? (_editingCustomer?.Id ?? string.Empty) : string.Empty,
            CreatedAt = Mode == CustomerFormMode.Edit ? (_editingCustomer?.CreatedAt ?? string.Empty) : string.Empty,
            AccountType = _accountType,
            Name = NameEntry.Text ?? string.Empty,
            Phone = PhoneEntry.Text,
            CreditLimit = creditLimit
        };
    }

    /// <summary>
    /// يجهّز العناوين ويفرّغ الحقول لوضع إضافة عميل أو مورد جديد.
    /// </summary>
    private void ApplyAddMode()
    {
        bool isSupplier = _accountType == CustomerAccountType.Supplier;
        Mode = CustomerFormMode.Add;
        PopupTitleLabel.Text = isSupplier ? "إضافة مورد" : "إضافة عميل";
        PopupSubtitleLabel.Text = isSupplier ? "تسجيل مورد جديد في دفتر الديون" : "تسجيل عميل جديد في السجل";
        HeroTitleLabel.Text = isSupplier ? "مورد جديد" : "عميل جديد";
        HeroSubtitleLabel.Text = isSupplier ? "أدخل بيانات المورد لفتح حساب له" : "أدخل بيانات العميل لفتح حساب له";
        NameFieldLabel.Text = isSupplier ? "اسم المورد" : "اسم العميل";
        PhoneFieldLabel.Text = isSupplier ? "رقم المورد" : "رقم العميل";
        SaveButtonLabel.Text = "حفظ";
        HeroIconPath.Data = IconGeometryHelper.GetGeometry("Icon_PersonAdd");
        NameEntry.Text = string.Empty;
        PhoneEntry.Text = string.Empty;
        CreditLimitEntry.Text = string.Empty;
    }

    /// <summary>
    /// يجهّز العناوين ويعبّئ الحقول ببيانات العميل أو المورد لوضع التعديل.
    /// </summary>
    private void ApplyEditMode(Customer customer)
    {
        bool isSupplier = _accountType == CustomerAccountType.Supplier;
        Mode = CustomerFormMode.Edit;
        PopupTitleLabel.Text = isSupplier ? "تعديل المورد" : "تعديل العميل";
        PopupSubtitleLabel.Text = isSupplier ? "تحديث بيانات المورد وسقف الدين" : "تحديث بيانات العميل وسقف الدين";
        HeroTitleLabel.Text = customer.Name;
        HeroSubtitleLabel.Text = isSupplier ? "عدّل بيانات المورد وسقف الدين" : "عدّل بيانات العميل وسقف الدين";
        NameFieldLabel.Text = isSupplier ? "اسم المورد" : "اسم العميل";
        PhoneFieldLabel.Text = isSupplier ? "رقم المورد" : "رقم العميل";
        SaveButtonLabel.Text = "حفظ التعديلات";
        HeroIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Edit");
        NameEntry.Text = customer.Name;
        PhoneEntry.Text = customer.Phone ?? string.Empty;
        CreditLimitEntry.Text = customer.CreditLimit > 0m
            ? DigitNormalizer.FormatAmountWithCommas(customer.CreditLimit.ToString("0", CultureInfo.InvariantCulture))
            : string.Empty;
    }

    /// <summary>
    /// يعرض رسالة خطأ واضحة للمستخدم داخل الكنترول.
    /// </summary>
    public void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }

    /// <summary>
    /// يضبط مسارات جميع الأيقونات الظاهرة داخل النافذة المنبثقة.
    /// </summary>
    private void InitializeIcons()
    {
        CloseIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Close");
        HeroIconPath.Data = IconGeometryHelper.GetGeometry("Icon_PersonAdd");
        NameIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Person");
        PhoneIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Call");
        PickContactIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Contacts");
        CreditLimitIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Speed");
        SaveIconPath.Data = IconGeometryHelper.GetGeometry("Icon_CheckCircle");
    }

    /// <summary>
    /// يحوّل الأرقام العربية المكتوبة في حقل رقم الجوال إلى أرقام إنجليزية لحظيًا بدون فواصل.
    /// </summary>
    private void OnNumericEntryTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is not Entry entry || string.IsNullOrEmpty(e.NewTextValue))
        {
            return;
        }

        string normalized = DigitNormalizer.NormalizeToEnglishDigits(e.NewTextValue);
        if (normalized != e.NewTextValue)
        {
            EntryDigitFormattingHelper.DeferSanitizedTextUpdate(entry, normalized);
        }
    }

    private async void OnPickContactTapped(object? sender, TappedEventArgs e)
    {
        if (_isSaving || _isPickingContact)
        {
            return;
        }

        _isPickingContact = true;
        try
        {
            await SafeUiHelper.RunSafeAsync(async () =>
            {
                PickedContactResult? contact = await PlatformContactPicker.PickContactAsync();
                if (contact is null)
                {
                    return;
                }

                if (!string.IsNullOrWhiteSpace(contact.Phone))
                {
                    PhoneEntry.Text = contact.Phone;
                }

                if (string.IsNullOrWhiteSpace(NameEntry.Text) && !string.IsNullOrWhiteSpace(contact.Name))
                {
                    NameEntry.Text = contact.Name;
                }
            }, nameof(OnPickContactTapped));
        }
        finally
        {
            _isPickingContact = false;
        }
    }

    private void OnNameEntryCompleted(object? sender, EventArgs e)
    {
        PhoneEntry.Focus();
    }

    private void OnPhoneEntryCompleted(object? sender, EventArgs e)
    {
        CreditLimitEntry.Focus();
    }

    private async void OnCreditLimitEntryCompleted(object? sender, EventArgs e)
    {
        await SaveAsync();
    }

    private async void OnSaveTapped(object? sender, TappedEventArgs e)
    {
        await SaveAsync();
    }

    private bool TryParseCreditLimit(out decimal creditLimit)
    {
        string rawText = (CreditLimitEntry.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(rawText))
        {
            creditLimit = 0m;
            return true;
        }

        return DigitNormalizer.TryParseAmount(rawText, out creditLimit);
    }

    private void OnCloseTapped(object? sender, TappedEventArgs e)
    {
        if (_isSaving)
        {
            return;
        }

        KeyboardHelper.HideKeyboard(NameEntry, PhoneEntry, CreditLimitEntry);
        Cancelled?.Invoke(this, EventArgs.Empty);
    }

    private void OnBackdropTapped(object? sender, TappedEventArgs e)
    {
        if (_isSaving)
        {
            return;
        }

        KeyboardHelper.HideKeyboard(NameEntry, PhoneEntry, CreditLimitEntry);
        Cancelled?.Invoke(this, EventArgs.Empty);
    }
}
