using System.Collections.ObjectModel;
using Debt_Aman_Project.Controls;
using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
using DebtAman.Logic.Constants;
using DebtAman.Logic.Services;

namespace Debt_Aman_Project.Pages;

/// <summary>
/// شاشة العملاء الرئيسية؛ تنسّق بين الكنترولات (الرأس، البحث، البطاقات) وطبقة المنطق فقط.
/// لا تحتوي على أي استعلامات قاعدة بيانات أو حسابات أو منطق عمل.
/// </summary>
public partial class ClientsPage : ContentPage
{
    // نصوص الصفحة الثابتة لمنع النصوص السحرية.
    private const string PageTitle = "العملاء";
    private const string SearchPlaceholder = "ابحث باسم العميل أو رقمه...";
    private const string YemenCountryCode = "967";
    private const int YemenLocalPhoneLength = 9;

    // خدمات طبقة المنطق المحقونة عبر الـ Constructor.
    private readonly CustomerService _customerService;
    private readonly InvoiceService _invoiceService;
    private readonly PaymentBondService _paymentBondService;
    private readonly StoreService _storeService;
    private readonly MessageTemplateService _messageTemplateService;
    private readonly AppStartupService _appStartupService;
    private readonly IServiceProvider _serviceProvider;

    // قائمة العملاء المعروضة حاليًا في الشاشة (تُضاف إليها الدفعات الجديدة عند النزول).
    private readonly ObservableCollection<Customer> _displayedCustomers = new();

    // حالة التصفح والبحث الحالية في الشاشة.
    private int _currentPage = PagingConstants.FirstPageNumber;
    private string _currentSearchQuery = string.Empty;
    private bool _isLoading;
    private bool _hasMoreItems = true;
    private bool _isDatabaseReady;

    /// <summary>
    /// يهيئ صفحة العملاء ويستقبل خدمات طبقة المنطق عبر Dependency Injection.
    /// </summary>
    public ClientsPage(
        CustomerService customerService,
        InvoiceService invoiceService,
        PaymentBondService paymentBondService,
        StoreService storeService,
        MessageTemplateService messageTemplateService,
        AppStartupService appStartupService,
        IServiceProvider serviceProvider)
    {
        // نهيئ عناصر XAML الخاصة بالصفحة.
        InitializeComponent();

        // نحفظ مراجع خدمات طبقة المنطق ومزوّد الخدمات لفتح الصفحات الفرعية.
        _customerService = customerService;
        _invoiceService = invoiceService;
        _paymentBondService = paymentBondService;
        _storeService = storeService;
        _messageTemplateService = messageTemplateService;
        _appStartupService = appStartupService;
        _serviceProvider = serviceProvider;

        // نربط القائمة بعنصر CollectionView ونجهّز الأيقونات والكنترولات.
        CustomersCollectionView.ItemsSource = _displayedCustomers;
        InitializeStaticVisuals();
    }

    /// <summary>
    /// يضبط الأيقونات والنصوص الابتدائية للكنترولات وأزرار الشريط السفلي.
    /// </summary>
    private void InitializeStaticVisuals()
    {
        // نمرّر النصوص الابتدائية لكنترول الرأس وكنترول البحث.
        HeaderControl.Load(PageTitle, "جاري التحميل...");
        CustomerSearchControl.Load(SearchPlaceholder);

        // نرسم أيقونة زر الإضافة وأيقونات شريط التنقل السفلي من قاموس Icons.xaml.
        AddCustomerIconPath.Data = IconGeometryHelper.GetGeometry("Icon_PersonAdd");
        ClientsTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Group");
        TransactionsTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_SwapHoriz");
        SettingsTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Settings");
    }

    /// <summary>
    /// يُستدعى عند ظهور الشاشة لتحميل عدد العملاء وأول دفعة (20 عميلًا).
    /// </summary>
    protected override async void OnAppearing()
    {
        // نستدعي السلوك الافتراضي لظهور الصفحة.
        base.OnAppearing();

        // نضمن تهيئة قاعدة البيانات قبل أول استعلام ثم نحمّل البيانات.
        await EnsureDatabaseReadyAndLoadAsync();
    }

    /// <summary>
    /// يتأكد من تهيئة قاعدة البيانات مرة واحدة ثم يعيد تحميل القائمة من أول صفحة.
    /// </summary>
    private async Task EnsureDatabaseReadyAndLoadAsync()
    {
        // نلف العملية داخل try/catch لعرض رسالة واضحة للمستخدم عند أي خطأ.
        try
        {
            if (!_isDatabaseReady)
            {
                await _appStartupService.InitializeAppAsync();
                _isDatabaseReady = true;
            }

            // نحدّث عداد العملاء في الرأس ثم نحمّل الصفحة الأولى.
            await RefreshHeaderCountAsync();
            await ReloadCustomersAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر تحميل بيانات العملاء. يرجى المحاولة مرة أخرى.", "حسناً");
        }
    }

    /// <summary>
    /// يجلب العدد الإجمالي للعملاء النشطين ويعرضه في كنترول الرأس.
    /// </summary>
    private async Task RefreshHeaderCountAsync()
    {
        // نسأل طبقة المنطق عن العدد الإجمالي للعملاء المسجلين.
        int totalCount = await _customerService.GetActiveCountAsync();

        // نمرّر النص المنسّق إلى كنترول الرأس عبر Load.
        HeaderControl.Load(PageTitle, $"{totalCount} عملاء مسجلين");
    }

    /// <summary>
    /// يعيد تصفير القائمة ويحمّل الدفعة الأولى من العملاء حسب نص البحث الحالي.
    /// </summary>
    private async Task ReloadCustomersAsync()
    {
        // نعيد ضبط مؤشرات الصفحات ونفرّغ القائمة الحالية.
        _currentPage = PagingConstants.FirstPageNumber;
        _hasMoreItems = true;
        _displayedCustomers.Clear();

        // نحمّل الدفعة الأولى (20 عميلًا).
        await LoadNextPageAsync();
    }

    /// <summary>
    /// يحمّل الدفعة التالية (20 عميلًا) ويضيفها أسفل القائمة الحالية.
    /// </summary>
    private async Task LoadNextPageAsync()
    {
        // نمنع تداخل طلبين في نفس الوقت أو الطلب بعد انتهاء البيانات.
        if (_isLoading || !_hasMoreItems)
        {
            return;
        }

        _isLoading = true;
        try
        {
            // نطلب الدفعة الحالية من طبقة المنطق (عادي أو بحث بالاسم/الهاتف).
            List<Customer> batch = await _customerService.SearchAsync(_currentSearchQuery, _currentPage, PagingConstants.DefaultPageSize);

            // نضيف العملاء الجدد أسفل القائمة دون مسح السابقين.
            foreach (Customer customer in batch)
            {
                _displayedCustomers.Add(customer);
            }

            // إذا رجعت دفعة أصغر من حجم الصفحة فهذا يعني وصولنا لآخر عميل.
            _hasMoreItems = batch.Count == PagingConstants.DefaultPageSize;
            _currentPage++;
        }
        finally
        {
            // نعيد فتح إمكانية التحميل بعد انتهاء الطلب.
            _isLoading = false;
        }
    }

    /// <summary>
    /// يمرّر بيانات كل عميل إلى كنترول بطاقته عبر دالة Load عند إنشائها أو إعادة استخدامها.
    /// </summary>
    private void OnCustomerCardBindingContextChanged(object? sender, EventArgs e)
    {
        // نتحقق أن العنصر هو بطاقة عميل وأن لديه بيانات عميل ثم نستدعي Load.
        if (sender is CustomerCardControl card && card.BindingContext is Customer customer)
        {
            card.Load(customer);
        }
    }

    /// <summary>
    /// يُستدعى تلقائيًا عند نزول المستخدم لنهاية القائمة لتحميل الـ 20 عميلًا التاليين.
    /// </summary>
    private async void OnRemainingItemsThresholdReached(object? sender, EventArgs e)
    {
        // نحمّل الدفعة التالية بأمان.
        await LoadNextPageAsync();
    }

    /// <summary>
    /// يُستدعى عند ضغط المستخدم على Enter (أو أيقونة البحث) للبحث في قاعدة البيانات.
    /// </summary>
    private async void OnSearchSubmitted(object? sender, string searchText)
    {
        // نحفظ نص البحث الجديد ونعيد تحميل النتائج من قاعدة البيانات بدءًا من الصفحة 1.
        _currentSearchQuery = searchText;
        await ReloadCustomersAsync();
    }

    /// <summary>
    /// يُستدعى عند مسح البحث لإرجاع القائمة الكاملة.
    /// </summary>
    private async void OnSearchCleared(object? sender, EventArgs e)
    {
        // نفرّغ نص البحث ونعيد تحميل القائمة العادية.
        _currentSearchQuery = string.Empty;
        await ReloadCustomersAsync();
    }

    /// <summary>
    /// يُستدعى عند الضغط على زر إضافة عميل الدائري العائم لإظهار كنترول الإضافة وتجهيزه.
    /// </summary>
    private void OnAddCustomerTapped(object? sender, TappedEventArgs e)
    {
        // نظهر كنترول إضافة وتعديل العميل في وضع الإضافة ونمرّر له خدمة العملاء.
        AddEditCustomerOverlay.IsVisible = true;
        AddEditCustomerOverlay.Load(_customerService);
    }

    /// <summary>
    /// يُستدعى بعد نجاح الحفظ داخل كنترول الإضافة والتعديل لإغلاق النافذة وتحديث القائمة.
    /// </summary>
    private async void OnAddEditCustomerSaved(object? sender, Customer customer)
    {
        // نخفي النافذة ونحدّث عدد العملاء والقائمة فورًا بدون أي منطق إضافي هنا.
        AddEditCustomerOverlay.IsVisible = false;
        await RefreshHeaderCountAsync();
        await ReloadCustomersAsync();
    }

    /// <summary>
    /// يُستدعى عند ضغط زر الإغلاق داخل كنترول إضافة/تعديل العميل لإغلاقه.
    /// </summary>
    private void OnAddEditCustomerCancelled(object? sender, EventArgs e)
    {
        // نخفي كنترول الإضافة والتعديل ونعود لقائمة العملاء.
        AddEditCustomerOverlay.IsVisible = false;
    }

    /// <summary>
    /// يُستدعى عند الضغط على بطاقة عميل لفتح نافذة تفاصيل العميل المنبثقة.
    /// </summary>
    private void OnCardClicked(object? sender, Customer customer)
    {
        // نظهر كنترول تفاصيل العميل ونمرّر له بيانات العميل عبر دالة Load.
        CustomerDetailsOverlay.IsVisible = true;
        CustomerDetailsOverlay.Load(customer);
    }

    /// <summary>
    /// يُستدعى عند إغلاق نافذة تفاصيل العميل (بزر X أو بالضغط على الخلفية المظللة).
    /// </summary>
    private void OnDetailsClosed(object? sender, EventArgs e)
    {
        CustomerDetailsOverlay.IsVisible = false;
    }

    /// <summary>
    /// يفتح تطبيق الاتصال مباشرة برقم العميل.
    /// </summary>
    private async void OnDetailsCallClicked(object? sender, Customer customer)
    {
        if (string.IsNullOrWhiteSpace(customer.Phone))
        {
            await DisplayAlertAsync("تنبيه", "لا يوجد رقم هاتف مسجل لهذا العميل.", "حسناً");
            return;
        }

        if (!PhoneDialer.Default.IsSupported)
        {
            await DisplayAlertAsync("تنبيه", "الاتصال المباشر غير مدعوم على هذا الجهاز.", "حسناً");
            return;
        }

        PhoneDialer.Default.Open(customer.Phone);
    }

    /// <summary>
    /// يفتح واتساب برسالة ترحيبية جاهزة تتضمن حالة رصيد العميل.
    /// </summary>
    private async void OnDetailsWhatsAppClicked(object? sender, Customer customer)
    {
        if (string.IsNullOrWhiteSpace(customer.Phone))
        {
            await DisplayAlertAsync("تنبيه", "لا يوجد رقم هاتف مسجل لهذا العميل.", "حسناً");
            return;
        }

        try
        {
            // نبني الرسالة من قالب الإعدادات المحفوظ مع اسم المتجر الحقيقي.
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatCustomerMessage(MessageTemplateStore.GetCustomerTemplate(), customer, storeName);
            string internationalPhone = FormatPhoneForWhatsApp(customer.Phone);
            string whatsappUrl = $"https://wa.me/{internationalPhone}?text={Uri.EscapeDataString(message)}";
            await Launcher.Default.OpenAsync(whatsappUrl);
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر فتح تطبيق واتساب على هذا الجهاز.", "حسناً");
        }
    }

    /// <summary>
    /// يفتح تطبيق الرسائل القصيرة (SMS) برسالة جاهزة تتضمن حالة رصيد العميل.
    /// </summary>
    private async void OnDetailsSmsClicked(object? sender, Customer customer)
    {
        if (string.IsNullOrWhiteSpace(customer.Phone))
        {
            await DisplayAlertAsync("تنبيه", "لا يوجد رقم هاتف مسجل لهذا العميل.", "حسناً");
            return;
        }

        try
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatCustomerMessage(MessageTemplateStore.GetCustomerTemplate(), customer, storeName);
            if (Sms.Default.IsComposeSupported)
            {
                await Sms.Default.ComposeAsync(new SmsMessage(message, customer.Phone));
                return;
            }

            await Launcher.Default.OpenAsync($"sms:{customer.Phone}?body={Uri.EscapeDataString(message)}");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر فتح تطبيق الرسائل القصيرة على هذا الجهاز.", "حسناً");
        }
    }

    /// <summary>
    /// يغلق نافذة التفاصيل ويفتح كنترول الإضافة والتعديل محمّلًا ببيانات العميل الحالية.
    /// </summary>
    private void OnDetailsEditClicked(object? sender, Customer customer)
    {
        CustomerDetailsOverlay.IsVisible = false;
        AddEditCustomerOverlay.IsVisible = true;
        AddEditCustomerOverlay.Load(_customerService, customer);
    }

    /// <summary>
    /// يطلب تأكيد المستخدم ثم يحذف العميل مع جميع فواتيره وسنداته حذفًا ناعمًا.
    /// </summary>
    private async void OnDetailsDeleteClicked(object? sender, Customer customer)
    {
        bool confirmed = await DisplayAlertAsync(
            "تأكيد الحذف",
            $"هل أنت متأكد من حذف العميل «{customer.Name}» مع جميع فواتيره وسنداته؟",
            "حذف",
            "إلغاء");

        if (!confirmed)
        {
            return;
        }

        try
        {
            await _customerService.SoftDeleteAsync(customer.Id);
            CustomerDetailsOverlay.IsVisible = false;
            await RefreshHeaderCountAsync();
            await ReloadCustomersAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر حذف العميل. يرجى المحاولة مرة أخرى.", "حسناً");
        }
    }

    /// <summary>
    /// يجهّز رقم الهاتف لصيغة رابط واتساب (يضيف مفتاح اليمن 967 تلقائيًا للأرقام المحلية من 9 أرقام).
    /// </summary>
    private static string FormatPhoneForWhatsApp(string phone)
    {
        string digitsOnly = new string(phone.Where(char.IsDigit).ToArray());
        if (digitsOnly.Length == YemenLocalPhoneLength)
        {
            return YemenCountryCode + digitsOnly;
        }

        return digitsOnly;
    }

    /// <summary>
    /// يُستدعى عند الضغط على «سند قبض» داخل بطاقة عميل لفتح نافذة تسجيل سند قبض لهذا العميل.
    /// </summary>
    private void OnCardReceiptClicked(object? sender, Customer customer)
    {
        // نظهر كنترول إضافة سند القبض محمّلًا باسم العميل وخدمة السندات.
        AddPaymentBondOverlay.IsVisible = true;
        AddPaymentBondOverlay.Load(_paymentBondService, customer);
    }

    /// <summary>
    /// يُستدعى بعد حفظ سند القبض بنجاح لإغلاق النافذة وتحديث رصيد العميل فورًا.
    /// </summary>
    private async void OnPaymentBondSaved(object? sender, PaymentBond bond)
    {
        AddPaymentBondOverlay.IsVisible = false;
        await ReloadCustomersAsync();
    }

    /// <summary>
    /// يُستدعى عند إغلاق نافذة سند القبض دون حفظ.
    /// </summary>
    private void OnPaymentBondCancelled(object? sender, EventArgs e)
    {
        AddPaymentBondOverlay.IsVisible = false;
    }

    /// <summary>
    /// يُستدعى عند الضغط على «فاتورة» داخل بطاقة عميل لفتح نافذة إضافة فاتورة لهذا العميل.
    /// </summary>
    private void OnCardInvoiceClicked(object? sender, Customer customer)
    {
        // نظهر كنترول إضافة الفاتورة محمّلًا باسم العميل وخدمة الفواتير.
        AddInvoiceOverlay.IsVisible = true;
        AddInvoiceOverlay.Load(_invoiceService, customer);
    }

    /// <summary>
    /// يُستدعى بعد حفظ الفاتورة بنجاح لإغلاق النافذة وتحديث أرصدة العملاء فورًا.
    /// </summary>
    private async void OnInvoiceSaved(object? sender, Invoice invoice)
    {
        AddInvoiceOverlay.IsVisible = false;
        await ReloadCustomersAsync();
    }

    /// <summary>
    /// يُستدعى عند إغلاق نافذة إضافة الفاتورة دون حفظ.
    /// </summary>
    private void OnInvoiceCancelled(object? sender, EventArgs e)
    {
        AddInvoiceOverlay.IsVisible = false;
    }

    /// <summary>
    /// يُستدعى عند الضغط على «كشف حساب» داخل بطاقة عميل لفتح شاشة كشف حساب هذا العميل.
    /// </summary>
    private async void OnCardStatementClicked(object? sender, Customer customer)
    {
        var statementPage = _serviceProvider.GetRequiredService<CustomerStatementPage>();
        statementPage.Load(customer);
        await Navigation.PushAsync(statementPage);
    }

    /// <summary>
    /// يُستدعى عند الضغط على تبويب «الحركات» في الشريط السفلي للانتقال إلى شاشة الحركات.
    /// </summary>
    private async void OnTransactionsTabTapped(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync("//TransactionsPage");
    }

    /// <summary>
    /// يعترض زر الرجوع في الجوال ليغلق الكنترول المنبثق المفتوح أولاً بدل الخروج من التطبيق.
    /// </summary>
    protected override bool OnBackButtonPressed()
    {
        if (AddInvoiceOverlay.IsVisible)
        {
            AddInvoiceOverlay.IsVisible = false;
            KeyboardHelper.HideKeyboard();
            return true;
        }

        if (AddPaymentBondOverlay.IsVisible)
        {
            AddPaymentBondOverlay.IsVisible = false;
            KeyboardHelper.HideKeyboard();
            return true;
        }

        if (AddEditCustomerOverlay.IsVisible)
        {
            AddEditCustomerOverlay.IsVisible = false;
            KeyboardHelper.HideKeyboard();
            return true;
        }

        if (CustomerDetailsOverlay.IsVisible)
        {
            CustomerDetailsOverlay.IsVisible = false;
            return true;
        }

        return base.OnBackButtonPressed();
    }

    /// <summary>
    /// يُستدعى عند الضغط على تبويب «الإعدادات» في الشريط السفلي للانتقال إلى شاشة الإعدادات.
    /// </summary>
    private async void OnSettingsTabTapped(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync("//SettingsPage");
    }
}
