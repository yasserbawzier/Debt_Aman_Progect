using System.Collections.ObjectModel;
using System.Diagnostics;
using Debt_Aman_Project.Controls;
using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
using DebtAman.Logic.Constants;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Services;

namespace Debt_Aman_Project.Pages;

/// <summary>
/// شاشة العملاء الرئيسية؛ تنسّق بين الكنترولات (الرأس، البحث، البطاقات) وطبقة المنطق فقط.
/// لا تحتوي على أي استعلامات قاعدة بيانات أو حسابات أو منطق عمل.
/// </summary>
public partial class ClientsPage : ContentPage
{
    // نصوص الصفحة الثابتة لمنع النصوص السحرية.
    private const string PageTitle = "دفتر الديون";
    private const string CustomersSearchPlaceholder = "ابحث باسم العميل أو رقمه...";
    private const string SuppliersSearchPlaceholder = "ابحث باسم المورد أو رقمه...";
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

    // حالة التصفح والبحث والفلترة ونوع الحساب الحالي في الشاشة.
    private CustomerAccountType _currentAccountType = CustomerAccountType.Customer;
    private int _currentPage = PagingConstants.FirstPageNumber;
    private string _currentSearchQuery = string.Empty;
    private CustomerListFilter _currentFilter = CustomerListFilter.All;
    private bool _isLoading;
    private bool _hasMoreItems = true;
    private bool _isDatabaseReady;
    private int _reloadVersion;
    private bool _isDeleting;
    private bool _isOpeningStatement;
    private string _lastRenderedCurrencyCode = CurrencyHelper.CurrentCode;

    // مراجع النوافذ المنبثقة المُنشأة عند الحاجة فقط (Lazy) لتخفيف شجرة الواجهة وتسريع التنقل.
    private CustomerDetailsControl? _customerDetailsOverlay;
    private AddEditCustomerControl? _addEditCustomerOverlay;
    private AddInvoiceControl? _addInvoiceOverlay;
    private AddPaymentBondControl? _addPaymentBondOverlay;
    private WelcomeGuideControl? _welcomeGuideOverlay;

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
        CustomerSearchControl.Load(CustomersSearchPlaceholder);

        // نرسم أيقونة زر الإضافة وأيقونات شريط التنقل السفلي من قاموس Icons.xaml.
        AddCustomerIconPath.Data = IconGeometryHelper.GetGeometry("Icon_PersonAdd");
        ClientsTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Ledger");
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
        // نسمح لـ Shell برسم الشاشة فورًا قبل تشغيل استعلامات SQLite حتى يكون الانتقال لحظيًا بدون أي تجميد.
        await Task.Yield();

        try
        {
            if (!_isDatabaseReady)
            {
                await _appStartupService.InitializeAppAsync();
                _isDatabaseReady = true;
            }

            ApplySuppliersFeatureVisibility();

            // نجلب عدد العملاء والدفعة الأولى بالتوازي على خيط خلفي لعدم تعطيل خيط الواجهة.
            int version = ++_reloadVersion;
            CustomerListFilter filter = _currentFilter;
            CustomerAccountType accountType = _currentAccountType;
            string searchQuery = _currentSearchQuery;

            Task<int> countTask = Task.Run(() => _customerService.GetActiveCountAsync(accountType));
            Task<List<Customer>> batchTask = Task.Run(() =>
                _customerService.GetFilteredAsync(filter, searchQuery, PagingConstants.FirstPageNumber, PagingConstants.DefaultPageSize, accountType));

            await Task.WhenAll(countTask, batchTask);
            if (version != _reloadVersion)
            {
                return;
            }

            UpdateHeaderCountText(accountType, countTask.Result);
            ApplyFirstBatchSmart(batchTask.Result);
            ShowWelcomeGuideIfFirstTime();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", $"تعذّر تحميل بيانات {AccountTypeLabels.RolePluralDefinite(_currentAccountType)}. يرجى المحاولة مرة أخرى.", "حسناً");
        }
    }

    /// <summary>
    /// يجلب العدد الإجمالي للعملاء النشطين ويعرضه في كنترول الرأس.
    /// </summary>
    private async Task RefreshHeaderCountAsync()
    {
        try
        {
            CustomerAccountType accountType = _currentAccountType;
            int totalCount = await Task.Run(() => _customerService.GetActiveCountAsync(accountType));
            UpdateHeaderCountText(accountType, totalCount);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر تحديث عداد الحسابات: {ex.Message}");
        }
    }

    private void UpdateHeaderCountText(CustomerAccountType accountType, int count)
    {
        string suffix = accountType == CustomerAccountType.Supplier ? "موردين مسجلين" : "عملاء مسجلين";
        HeaderControl.Load(PageTitle, $"{count} {suffix}");
    }

    private async void OnCustomersSegmentTapped(object? sender, TappedEventArgs e)
    {
        if (_currentAccountType == CustomerAccountType.Customer)
        {
            return;
        }

        await SwitchAccountTypeAsync(CustomerAccountType.Customer);
    }

    private async void OnSuppliersSegmentTapped(object? sender, TappedEventArgs e)
    {
        if (_currentAccountType == CustomerAccountType.Supplier)
        {
            return;
        }

        await SwitchAccountTypeAsync(CustomerAccountType.Supplier);
    }

    private void ApplySuppliersFeatureVisibility()
    {
        bool suppliersEnabled = AppFeaturePreferences.IsSuppliersEnabled;
        AccountTypeSegmentBorder.IsVisible = suppliersEnabled;

        if (!suppliersEnabled && _currentAccountType == CustomerAccountType.Supplier)
        {
            _currentAccountType = CustomerAccountType.Customer;
            _currentSearchQuery = string.Empty;
            _currentFilter = CustomerListFilter.All;
            ApplyAccountTypeVisuals(CustomerAccountType.Customer);
        }
    }

    private void ApplyAccountTypeVisuals(CustomerAccountType accountType)
    {
        bool isSupplier = accountType == CustomerAccountType.Supplier;
        Color activeBg = GetColorResource("BrandNavy");
        Color activeText = Colors.White;
        Color inactiveText = GetColorResource("LightOnSurface");

        CustomersSegmentButton.BackgroundColor = isSupplier ? Colors.Transparent : activeBg;
        CustomersSegmentLabel.TextColor = isSupplier ? inactiveText : activeText;

        SuppliersSegmentButton.BackgroundColor = isSupplier ? activeBg : Colors.Transparent;
        SuppliersSegmentLabel.TextColor = isSupplier ? activeText : inactiveText;

        CustomerSearchControl.ClearSilently();
        CustomerSearchControl.Load(isSupplier ? SuppliersSearchPlaceholder : CustomersSearchPlaceholder);
        HighestDebtFilterLabel.Text = isSupplier ? "الأعلى مستحقات" : "الأعلى ديناً";
        HighestCreditFilterLabel.Text = isSupplier ? "عليه فلوس" : "له فلوس";
        EmptyTitleLabel.Text = isSupplier ? "لا يوجد موردون لعرضهم حاليًا" : "لا يوجد عملاء لعرضهم حاليًا";
        EmptySubtitleLabel.Text = isSupplier ? "اضغط على زر الإضافة بالأسفل لتسجيل أول مورد" : "اضغط على زر الإضافة بالأسفل لتسجيل أول عميل";

        UpdateFilterChipsStyle();
    }

    private void ShowWelcomeGuideIfFirstTime()
    {
        if (AppFeaturePreferences.HasSeenWelcomeGuide)
        {
            return;
        }

        if (_welcomeGuideOverlay is null)
        {
            _welcomeGuideOverlay = new WelcomeGuideControl { IsVisible = false };
            _welcomeGuideOverlay.Completed += OnWelcomeGuideCompleted;
            OverlaysHost.Children.Add(_welcomeGuideOverlay);
        }

        if (!_welcomeGuideOverlay.IsVisible)
        {
            _welcomeGuideOverlay.ResetToFirstStep();
            _welcomeGuideOverlay.IsVisible = true;
        }
    }

    private void OnWelcomeGuideCompleted(object? sender, EventArgs e)
    {
        AppFeaturePreferences.HasSeenWelcomeGuide = true;
        if (_welcomeGuideOverlay is not null)
        {
            _welcomeGuideOverlay.IsVisible = false;
        }
    }

    private async Task SwitchAccountTypeAsync(CustomerAccountType accountType)
    {
        _currentAccountType = accountType;
        _currentSearchQuery = string.Empty;
        _currentFilter = CustomerListFilter.All;

        ApplyAccountTypeVisuals(accountType);
        await SafeUiHelper.RunSafeAsync(async () =>
        {
            await RefreshHeaderCountAsync();
            await ReloadCustomersAsync();
        }, nameof(SwitchAccountTypeAsync));
    }

    /// <summary>
    /// يعيد تحميل الدفعة الأولى (20 سجلًا) على خيط خلفي ويحدّث القائمة بذكاء بدون هدم البطاقات غير المتغيرة.
    /// </summary>
    private async Task ReloadCustomersAsync()
    {
        int version = ++_reloadVersion;
        CustomerListFilter filter = _currentFilter;
        CustomerAccountType accountType = _currentAccountType;
        string searchQuery = _currentSearchQuery;

        try
        {
            List<Customer> firstBatch = await Task.Run(() =>
                _customerService.GetFilteredAsync(filter, searchQuery, PagingConstants.FirstPageNumber, PagingConstants.DefaultPageSize, accountType));

            if (version != _reloadVersion)
            {
                return;
            }

            ApplyFirstBatchSmart(firstBatch);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر إعادة تحميل قائمة الحسابات: {ex.Message}");
            await DisplayAlertAsync("تنبيه", $"تعذّر تحديث قائمة {AccountTypeLabels.RolePluralDefinite(accountType)}. يرجى المحاولة مرة أخرى.", "حسناً");
        }
    }

    /// <summary>
    /// يحدّث القائمة المعروضة في موضعها دون استدعاء Clear غير الضروري لمنع إعادة إنشاء بطاقات أندرويد عند التنقل.
    /// </summary>
    private void ApplyFirstBatchSmart(List<Customer> firstBatch)
    {
        _currentPage = PagingConstants.FirstPageNumber + 1;
        _hasMoreItems = firstBatch.Count == PagingConstants.DefaultPageSize;

        if (!string.Equals(_lastRenderedCurrencyCode, CurrencyHelper.CurrentCode, StringComparison.Ordinal))
        {
            _lastRenderedCurrencyCode = CurrencyHelper.CurrentCode;
            _displayedCustomers.Clear();
        }

        if (firstBatch.Count == 0)
        {
            if (_displayedCustomers.Count > 0)
            {
                _displayedCustomers.Clear();
            }

            return;
        }

        int sharedCount = Math.Min(_displayedCustomers.Count, firstBatch.Count);
        for (int i = 0; i < sharedCount; i++)
        {
            if (!IsSameCustomer(_displayedCustomers[i], firstBatch[i]))
            {
                _displayedCustomers[i] = firstBatch[i];
            }
        }

        for (int i = sharedCount; i < firstBatch.Count; i++)
        {
            _displayedCustomers.Add(firstBatch[i]);
        }

        while (_displayedCustomers.Count > firstBatch.Count)
        {
            _displayedCustomers.RemoveAt(_displayedCustomers.Count - 1);
        }
    }

    /// <summary>
    /// يتحقق هل بيانات عميلين المعروضة متطابقة تمامًا لتفادي إعادة رسم البطاقة بلا داعٍ.
    /// </summary>
    private static bool IsSameCustomer(Customer a, Customer b)
    {
        return string.Equals(a.Id, b.Id, StringComparison.Ordinal)
            && string.Equals(a.Name, b.Name, StringComparison.Ordinal)
            && string.Equals(a.Phone, b.Phone, StringComparison.Ordinal)
            && a.CreditLimit == b.CreditLimit
            && a.Balance == b.Balance
            && string.Equals(a.LastPaymentDate, b.LastPaymentDate, StringComparison.Ordinal);
    }

    /// <summary>
    /// يحمّل الدفعة التالية (20 عميلًا) على خيط خلفي ويضيفها أسفل القائمة الحالية.
    /// </summary>
    private async Task LoadNextPageAsync()
    {
        // نمنع تداخل طلبين في نفس الوقت أو الطلب بعد انتهاء البيانات.
        if (_isLoading || !_hasMoreItems)
        {
            return;
        }

        _isLoading = true;
        int version = _reloadVersion;
        CustomerListFilter filter = _currentFilter;
        CustomerAccountType accountType = _currentAccountType;
        string searchQuery = _currentSearchQuery;
        int pageToLoad = _currentPage;

        try
        {
            // نطلب الدفعة الحالية (20 سجلًا) على خيط خلفي لتبقى الواجهة سلسة أثناء التمرير.
            List<Customer> batch = await Task.Run(() => _customerService.GetFilteredAsync(
                filter,
                searchQuery,
                pageToLoad,
                PagingConstants.DefaultPageSize,
                accountType));

            if (version != _reloadVersion)
            {
                return;
            }

            // نضيف العملاء الجدد أسفل القائمة دون مسح السابقين.
            foreach (Customer customer in batch)
            {
                _displayedCustomers.Add(customer);
            }

            // إذا رجعت دفعة أصغر من حجم الصفحة فهذا يعني وصولنا لآخر عميل.
            _hasMoreItems = batch.Count == PagingConstants.DefaultPageSize;
            _currentPage++;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر تحميل الدفعة التالية من العملاء: {ex.Message}");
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
    private CustomerDetailsControl EnsureCustomerDetailsOverlay()
    {
        if (_customerDetailsOverlay is not null)
        {
            return _customerDetailsOverlay;
        }

        _customerDetailsOverlay = new CustomerDetailsControl { IsVisible = false };
        _customerDetailsOverlay.CallClicked += OnDetailsCallClicked;
        _customerDetailsOverlay.WhatsAppClicked += OnDetailsWhatsAppClicked;
        _customerDetailsOverlay.SmsClicked += OnDetailsSmsClicked;
        _customerDetailsOverlay.EditClicked += OnDetailsEditClicked;
        _customerDetailsOverlay.DeleteClicked += OnDetailsDeleteClicked;
        _customerDetailsOverlay.Closed += OnDetailsClosed;
        OverlaysHost.Children.Add(_customerDetailsOverlay);
        return _customerDetailsOverlay;
    }

    private AddEditCustomerControl EnsureAddEditCustomerOverlay()
    {
        if (_addEditCustomerOverlay is not null)
        {
            return _addEditCustomerOverlay;
        }

        _addEditCustomerOverlay = new AddEditCustomerControl { IsVisible = false };
        _addEditCustomerOverlay.Saved += OnAddEditCustomerSaved;
        _addEditCustomerOverlay.Cancelled += OnAddEditCustomerCancelled;
        OverlaysHost.Children.Add(_addEditCustomerOverlay);
        return _addEditCustomerOverlay;
    }

    private AddInvoiceControl EnsureAddInvoiceOverlay()
    {
        if (_addInvoiceOverlay is not null)
        {
            return _addInvoiceOverlay;
        }

        _addInvoiceOverlay = new AddInvoiceControl { IsVisible = false };
        _addInvoiceOverlay.Saved += OnInvoiceSaved;
        _addInvoiceOverlay.Cancelled += OnInvoiceCancelled;
        OverlaysHost.Children.Add(_addInvoiceOverlay);
        return _addInvoiceOverlay;
    }

    private AddPaymentBondControl EnsureAddPaymentBondOverlay()
    {
        if (_addPaymentBondOverlay is not null)
        {
            return _addPaymentBondOverlay;
        }

        _addPaymentBondOverlay = new AddPaymentBondControl { IsVisible = false };
        _addPaymentBondOverlay.Saved += OnPaymentBondSaved;
        _addPaymentBondOverlay.Cancelled += OnPaymentBondCancelled;
        OverlaysHost.Children.Add(_addPaymentBondOverlay);
        return _addPaymentBondOverlay;
    }

    private void OnAddCustomerTapped(object? sender, TappedEventArgs e)
    {
        // نظهر كنترول الإضافة والتعديل في وضع الإضافة حسب التبويب النشط (عميل أو مورد).
        AddEditCustomerControl overlay = EnsureAddEditCustomerOverlay();
        overlay.IsVisible = true;
        overlay.Load(_customerService, customerToEdit: null, accountType: _currentAccountType);
    }

    /// <summary>
    /// يُستدعى بعد نجاح الحفظ داخل كنترول الإضافة والتعديل لإغلاق النافذة وتحديث القائمة.
    /// </summary>
    private async void OnAddEditCustomerSaved(object? sender, Customer customer)
    {
        // نخفي النافذة ونحدّث عدد العملاء والقائمة فورًا بدون أي منطق إضافي هنا.
        if (_addEditCustomerOverlay is not null)
        {
            _addEditCustomerOverlay.IsVisible = false;
        }

        await RefreshHeaderCountAsync();
        await ReloadCustomersAsync();
    }

    /// <summary>
    /// يُستدعى عند ضغط زر الإغلاق داخل كنترول إضافة/تعديل العميل لإغلاقه.
    /// </summary>
    private void OnAddEditCustomerCancelled(object? sender, EventArgs e)
    {
        // نخفي كنترول الإضافة والتعديل ونعود لقائمة العملاء.
        if (_addEditCustomerOverlay is not null)
        {
            _addEditCustomerOverlay.IsVisible = false;
        }
    }

    /// <summary>
    /// يُستدعى عند الضغط على بطاقة عميل لفتح نافذة تفاصيل العميل المنبثقة.
    /// </summary>
    private void OnCardClicked(object? sender, Customer customer)
    {
        // نظهر كنترول تفاصيل العميل ونمرّر له بيانات العميل وحالة آخر سداد من طبقة المنطق.
        (string dateText, string elapsedText, bool isOverdue) = _customerService.BuildLastPaymentStatus(customer);
        CustomerDetailsControl overlay = EnsureCustomerDetailsOverlay();
        overlay.IsVisible = true;
        overlay.Load(customer, dateText, elapsedText, isOverdue);
    }

    /// <summary>
    /// يُستدعى عند إغلاق نافذة تفاصيل العميل (بزر X أو بالضغط على الخلفية المظللة).
    /// </summary>
    private void OnDetailsClosed(object? sender, EventArgs e)
    {
        if (_customerDetailsOverlay is not null)
        {
            _customerDetailsOverlay.IsVisible = false;
        }
    }

    /// <summary>
    /// يفتح تطبيق الاتصال مباشرة برقم العميل.
    /// </summary>
    private async void OnDetailsCallClicked(object? sender, Customer customer)
    {
        if (string.IsNullOrWhiteSpace(customer.Phone))
        {
            await DisplayAlertAsync("تنبيه", AccountTypeLabels.NoPhoneAlert(customer.AccountType), "حسناً");
            return;
        }

        if (!PhoneDialer.Default.IsSupported)
        {
            await DisplayAlertAsync("تنبيه", "الاتصال المباشر غير مدعوم على هذا الجهاز.", "حسناً");
            return;
        }

        try
        {
            PhoneDialer.Default.Open(customer.Phone);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر فتح تطبيق الاتصال: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر فتح تطبيق الاتصال على هذا الجهاز.", "حسناً");
        }
    }

    /// <summary>
    /// يفتح واتساب برسالة ترحيبية جاهزة تتضمن حالة رصيد العميل.
    /// </summary>
    private async void OnDetailsWhatsAppClicked(object? sender, Customer customer)
    {
        if (string.IsNullOrWhiteSpace(customer.Phone))
        {
            await DisplayAlertAsync("تنبيه", AccountTypeLabels.NoPhoneAlert(customer.AccountType), "حسناً");
            return;
        }

        try
        {
            // نبني الرسالة من قالب الإعدادات المحفوظ مع اسم المتجر الحقيقي.
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatCustomerMessage(MessageTemplateStore.GetCustomerTemplate(customer.AccountType), customer, storeName);
            string whatsappMessage = _messageTemplateService.AppendWhatsAppSignature(message);
            string internationalPhone = FormatPhoneForWhatsApp(customer.Phone);
            string whatsappUrl = $"https://wa.me/{internationalPhone}?text={Uri.EscapeDataString(whatsappMessage)}";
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
            await DisplayAlertAsync("تنبيه", AccountTypeLabels.NoPhoneAlert(customer.AccountType), "حسناً");
            return;
        }

        try
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatCustomerMessage(MessageTemplateStore.GetCustomerTemplate(customer.AccountType), customer, storeName);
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
        if (_customerDetailsOverlay is not null)
        {
            _customerDetailsOverlay.IsVisible = false;
        }

        AddEditCustomerControl overlay = EnsureAddEditCustomerOverlay();
        overlay.IsVisible = true;
        overlay.Load(_customerService, customer, customer.AccountType);
    }

    /// <summary>
    /// يطلب تأكيد المستخدم ثم يحذف العميل مع جميع فواتيره وسنداته حذفًا ناعمًا.
    /// </summary>
    private async void OnDetailsDeleteClicked(object? sender, Customer customer)
    {
        if (_isDeleting)
        {
            return;
        }

        _isDeleting = true;
        try
        {
            string roleDefinite = AccountTypeLabels.RoleDefinite(customer.AccountType);
            bool confirmed = await DisplayAlertAsync(
                "تأكيد الحذف",
                $"هل أنت متأكد من حذف {roleDefinite} «{customer.Name}» مع جميع فواتيره وسنداته؟",
                "حذف",
                "إلغاء");

            if (!confirmed)
            {
                return;
            }

            await _customerService.SoftDeleteAsync(customer.Id);
            if (_customerDetailsOverlay is not null)
            {
                _customerDetailsOverlay.IsVisible = false;
            }

            await RefreshHeaderCountAsync();
            await ReloadCustomersAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر حذف الحساب: {ex.Message}");
            await DisplayAlertAsync("تنبيه", $"تعذّر حذف {AccountTypeLabels.RoleDefinite(customer.AccountType)}. يرجى المحاولة مرة أخرى.", "حسناً");
        }
        finally
        {
            _isDeleting = false;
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
        AddPaymentBondControl overlay = EnsureAddPaymentBondOverlay();
        overlay.IsVisible = true;
        overlay.Load(_paymentBondService, customer);
    }

    /// <summary>
    /// يُستدعى بعد حفظ سند القبض بنجاح لإغلاق النافذة وتحديث رصيد العميل فورًا.
    /// </summary>
    private async void OnPaymentBondSaved(object? sender, PaymentBond bond)
    {
        if (_addPaymentBondOverlay is not null)
        {
            _addPaymentBondOverlay.IsVisible = false;
        }

        await ReloadCustomersAsync();
    }

    /// <summary>
    /// يُستدعى عند إغلاق نافذة سند القبض دون حفظ.
    /// </summary>
    private void OnPaymentBondCancelled(object? sender, EventArgs e)
    {
        if (_addPaymentBondOverlay is not null)
        {
            _addPaymentBondOverlay.IsVisible = false;
        }
    }

    /// <summary>
    /// يُستدعى عند الضغط على «فاتورة» داخل بطاقة عميل لفتح نافذة إضافة فاتورة لهذا العميل.
    /// </summary>
    private void OnCardInvoiceClicked(object? sender, Customer customer)
    {
        // نظهر كنترول إضافة الفاتورة محمّلًا باسم العميل وخدمة الفواتير.
        AddInvoiceControl overlay = EnsureAddInvoiceOverlay();
        overlay.IsVisible = true;
        overlay.Load(_invoiceService, customer);
    }

    /// <summary>
    /// يُستدعى بعد حفظ الفاتورة بنجاح لإغلاق النافذة وتحديث أرصدة العملاء فورًا.
    /// </summary>
    private async void OnInvoiceSaved(object? sender, Invoice invoice)
    {
        if (_addInvoiceOverlay is not null)
        {
            _addInvoiceOverlay.IsVisible = false;
        }

        await ReloadCustomersAsync();
    }

    /// <summary>
    /// يُستدعى عند إغلاق نافذة إضافة الفاتورة دون حفظ.
    /// </summary>
    private void OnInvoiceCancelled(object? sender, EventArgs e)
    {
        if (_addInvoiceOverlay is not null)
        {
            _addInvoiceOverlay.IsVisible = false;
        }
    }

    /// <summary>
    /// يُستدعى عند الضغط على «كشف حساب» داخل بطاقة عميل لفتح شاشة كشف حساب هذا العميل.
    /// </summary>
    private async void OnCardStatementClicked(object? sender, Customer customer)
    {
        if (_isOpeningStatement)
        {
            return;
        }

        _isOpeningStatement = true;
        try
        {
            var statementPage = _serviceProvider.GetRequiredService<CustomerStatementPage>();
            statementPage.Load(customer);
            await Navigation.PushAsync(statementPage, false);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر فتح شاشة كشف الحساب: {ex.Message}");
            await DisplayAlertAsync("تنبيه", $"تعذّر فتح كشف حساب {AccountTypeLabels.RoleDefinite(customer.AccountType)}. يرجى المحاولة مرة أخرى.", "حسناً");
        }
        finally
        {
            _isOpeningStatement = false;
        }
    }

    /// <summary>
    /// يُستدعى عند الضغط على تبويب «الحركات» في الشريط السفلي للانتقال الفوري إلى شاشة الحركات.
    /// </summary>
    private async void OnTransactionsTabTapped(object? sender, TappedEventArgs e)
    {
        await SafeUiHelper.GoToRouteSafeAsync("//TransactionsPage", false);
    }

    /// <summary>
    /// يعترض زر الرجوع في الجوال ليغلق الكنترول المنبثق المفتوح أولاً بدل الخروج من التطبيق.
    /// </summary>
    protected override bool OnBackButtonPressed()
    {
        if (_welcomeGuideOverlay is { IsVisible: true })
        {
            AppFeaturePreferences.HasSeenWelcomeGuide = true;
            _welcomeGuideOverlay.IsVisible = false;
            return true;
        }

        if (_addInvoiceOverlay is { IsVisible: true })
        {
            _addInvoiceOverlay.IsVisible = false;
            KeyboardHelper.HideKeyboard();
            return true;
        }

        if (_addPaymentBondOverlay is { IsVisible: true })
        {
            _addPaymentBondOverlay.IsVisible = false;
            KeyboardHelper.HideKeyboard();
            return true;
        }

        if (_addEditCustomerOverlay is { IsVisible: true })
        {
            _addEditCustomerOverlay.IsVisible = false;
            KeyboardHelper.HideKeyboard();
            return true;
        }

        if (_customerDetailsOverlay is { IsVisible: true })
        {
            _customerDetailsOverlay.IsVisible = false;
            return true;
        }

        return base.OnBackButtonPressed();
    }

    /// <summary>
    /// يبدّل الفلتر النشط ويعيد تحميل أول 20 عميلًا مطابقين من قاعدة البيانات المحلية.
    /// </summary>
    private async Task SelectFilterAsync(CustomerListFilter filter)
    {
        if (_currentFilter == filter && string.IsNullOrEmpty(_currentSearchQuery))
        {
            return;
        }

        _currentFilter = filter;
        _currentSearchQuery = string.Empty;
        CustomerSearchControl.ClearSilently();
        UpdateFilterChipsStyle();
        await ReloadCustomersAsync();
    }

    /// <summary>
    /// يحدّث ألوان أزرار الفلترة الأربعة لإبراز الفلتر النشط حاليًا.
    /// </summary>
    private void UpdateFilterChipsStyle()
    {
        ApplyChipStyle(AllFilterChip, AllFilterLabel, _currentFilter == CustomerListFilter.All, "BrandNavy");
        ApplyChipStyle(HighestDebtFilterChip, HighestDebtFilterLabel, _currentFilter == CustomerListFilter.HighestDebt, "ErrorRed");
        ApplyChipStyle(HighestCreditFilterChip, HighestCreditFilterLabel, _currentFilter == CustomerListFilter.HighestCredit, "CreditBlue");
        ApplyChipStyle(OverdueFilterChip, OverdueFilterLabel, _currentFilter == CustomerListFilter.Overdue30Days, "BrandTeal");
    }

    /// <summary>
    /// يطبّق ألوان الحالة النشطة أو الخاملة على زر فلتر واحد.
    /// </summary>
    private static void ApplyChipStyle(Border chip, Label label, bool isActive, string activeColorKey)
    {
        Color activeColor = GetColorResource(activeColorKey);
        Color inactiveBg = GetColorResource("LightSurfaceLowest");
        Color inactiveStroke = GetColorResource("LightOutlineVariant");
        Color inactiveText = GetColorResource("LightOnSurface");

        chip.BackgroundColor = isActive ? activeColor : inactiveBg;
        chip.Stroke = isActive ? activeColor : inactiveStroke;
        label.TextColor = isActive ? Colors.White : inactiveText;
    }

    /// <summary>
    /// يقرأ لونًا معرّفًا من قاموس ألوان التطبيق.
    /// </summary>
    private static Color GetColorResource(string key)
    {
        if (Application.Current?.Resources.TryGetValue(key, out object? value) == true && value is Color color)
        {
            return color;
        }

        return Colors.Black;
    }

    private async void OnAllFilterTapped(object? sender, TappedEventArgs e) =>
        await SelectFilterAsync(CustomerListFilter.All);

    private async void OnHighestDebtFilterTapped(object? sender, TappedEventArgs e) =>
        await SelectFilterAsync(CustomerListFilter.HighestDebt);

    private async void OnHighestCreditFilterTapped(object? sender, TappedEventArgs e) =>
        await SelectFilterAsync(CustomerListFilter.HighestCredit);

    private async void OnOverdueFilterTapped(object? sender, TappedEventArgs e) =>
        await SelectFilterAsync(CustomerListFilter.Overdue30Days);

    /// <summary>
    /// يُستدعى عند الضغط على تبويب «الإعدادات» في الشريط السفلي للانتقال إلى شاشة الإعدادات.
    /// </summary>
    private async void OnSettingsTabTapped(object? sender, TappedEventArgs e)
    {
        await SafeUiHelper.GoToRouteSafeAsync("//SettingsPage", false);
    }
}
