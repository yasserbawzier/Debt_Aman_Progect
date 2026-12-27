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
/// شاشة الحركات الموحّدة؛ تعرض الفواتير وسندات القبض مرتبة من الأحدث للأقدم (20 بـ 20)
/// وتستخدم كنترولات الرأس والبحث وبطاقة الحركة وتتواصل مع TransactionService فقط.
/// </summary>
public partial class TransactionsPage : ContentPage
{
    // ثوابت النصوص في الصفحة.
    private const string PageTitle = "الحركات";
    private const string SearchPlaceholder = "ابحث بالاسم أو رقم الجوال...";
    private const string YemenCountryCode = "967";
    private const int YemenLocalPhoneLength = 9;

    // خدمات طبقة المنطق المحقونة عبر الـ Constructor.
    private readonly TransactionService _transactionService;
    private readonly InvoiceService _invoiceService;
    private readonly PaymentBondService _paymentBondService;
    private readonly CustomerService _customerService;
    private readonly StoreService _storeService;
    private readonly MessageTemplateService _messageTemplateService;
    private readonly AppStartupService _appStartupService;

    // قائمة الحركات المعروضة حاليًا في الشاشة (تُضاف إليها كل دفعة جديدة 20 بـ 20).
    private readonly ObservableCollection<TransactionItem> _displayedTransactions = new();

    // حالة التصفح والبحث والفلترة الحالية.
    private CustomerAccountType? _currentAccountTypeFilter;
    private bool _wasSuppliersEnabled;
    private string _lastRenderedCurrencyCode = CurrencyHelper.CurrentCode;
    private int _currentPage = PagingConstants.FirstPageNumber;
    private string _currentSearchQuery = string.Empty;
    private bool _isLoading;
    private bool _hasMoreItems = true;
    private bool _isDatabaseReady;
    private int _reloadVersion;
    private bool _isDeleting;
    private bool _isOpeningOverlay;

    // مراجع النوافذ المنبثقة المُنشأة عند الحاجة فقط (Lazy) لتخفيف شجرة الواجهة وتسريع التنقل.
    private PaymentBondDetailsControl? _paymentBondDetailsOverlay;
    private InvoiceDetailsControl? _invoiceDetailsOverlay;
    private AddInvoiceControl? _editInvoiceOverlay;
    private AddPaymentBondControl? _editPaymentBondOverlay;

    /// <summary>
    /// يهيئ صفحة الحركات ويستقبل خدمات طبقة المنطق عبر Dependency Injection.
    /// </summary>
    public TransactionsPage(
        TransactionService transactionService,
        InvoiceService invoiceService,
        PaymentBondService paymentBondService,
        CustomerService customerService,
        StoreService storeService,
        MessageTemplateService messageTemplateService,
        AppStartupService appStartupService)
    {
        InitializeComponent();

        _transactionService = transactionService;
        _invoiceService = invoiceService;
        _paymentBondService = paymentBondService;
        _customerService = customerService;
        _storeService = storeService;
        _messageTemplateService = messageTemplateService;
        _appStartupService = appStartupService;

        TransactionsCollectionView.ItemsSource = _displayedTransactions;
        InitializeStaticVisuals();
    }

    /// <summary>
    /// يضبط النصوص الابتدائية للكنترولات وأيقونات شريط التنقل السفلي.
    /// </summary>
    private void InitializeStaticVisuals()
    {
        HeaderControl.Load(PageTitle, "جاري التحميل...");
        TransactionsSearchControl.Load(SearchPlaceholder);

        ClientsTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Ledger");
        TransactionsTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_SwapHoriz");
        SettingsTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Settings");
    }

    /// <summary>
    /// يُستدعى عند ظهور الشاشة لتحديث عداد الحركات وجلب أحدث 20 حركة من قاعدة البيانات.
    /// </summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await EnsureDatabaseReadyAndLoadAsync();
    }

    /// <summary>
    /// يضمن جاهزية القاعدة ثم يجلب العدد الإجمالي وأول دفعة من الحركات.
    /// </summary>
    private async Task EnsureDatabaseReadyAndLoadAsync()
    {
        // نسمح لـ Shell بعرض الشاشة فورًا قبل تشغيل استعلامات SQLite ليكون الانتقال لحظيًا.
        await Task.Yield();

        try
        {
            if (!_isDatabaseReady)
            {
                await _appStartupService.InitializeAppAsync();
                _isDatabaseReady = true;
            }

            ApplySuppliersFeatureVisibility();

            int version = ++_reloadVersion;
            string searchQuery = _currentSearchQuery;
            CustomerAccountType? accountTypeFilter = _currentAccountTypeFilter;
            var firstQuery = BuildQuery(PagingConstants.FirstPageNumber, searchQuery);

            Task<int> countTask = Task.Run(() => _transactionService.GetTotalCountAsync(TransactionFilter.All, searchQuery, accountType: accountTypeFilter));
            Task<List<TransactionItem>> batchTask = Task.Run(() => _transactionService.GetPagedAsync(firstQuery));

            await Task.WhenAll(countTask, batchTask);
            if (version != _reloadVersion)
            {
                return;
            }

            HeaderControl.Load(PageTitle, $"{countTask.Result} حركات مسجلة");
            ApplyFirstBatchSmart(batchTask.Result);
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر تحميل سجل الحركات. يرجى المحاولة مرة أخرى.", "حسناً");
        }
    }

    /// <summary>
    /// يجلب العدد الإجمالي للحركات المسجلة ويعرضه في كنترول الرأس.
    /// </summary>
    private async Task RefreshHeaderCountAsync()
    {
        try
        {
            string searchQuery = _currentSearchQuery;
            CustomerAccountType? accountTypeFilter = _currentAccountTypeFilter;
            int totalCount = await Task.Run(() => _transactionService.GetTotalCountAsync(TransactionFilter.All, searchQuery, accountType: accountTypeFilter));
            HeaderControl.Load(PageTitle, $"{totalCount} حركات مسجلة");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر تحديث عداد الحركات: {ex.Message}");
        }
    }

    /// <summary>
    /// يعيد تحميل الدفعة الأولى (20 حركة) على خيط خلفي ويحدّث القائمة بذكاء بدون إعادة رسم البطاقات غير المتغيرة.
    /// </summary>
    private async Task ReloadTransactionsAsync()
    {
        int version = ++_reloadVersion;
        var firstQuery = BuildQuery(PagingConstants.FirstPageNumber, _currentSearchQuery);

        try
        {
            List<TransactionItem> firstBatch = await Task.Run(() => _transactionService.GetPagedAsync(firstQuery));
            if (version != _reloadVersion)
            {
                return;
            }

            ApplyFirstBatchSmart(firstBatch);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر إعادة تحميل سجل الحركات: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر تحديث سجل الحركات. يرجى المحاولة مرة أخرى.", "حسناً");
        }
    }

    /// <summary>
    /// يحدّث قائمة الحركات في موضعها دون استدعاء Clear غير الضروري لتسريع التنقل بين التبويبات.
    /// </summary>
    private void ApplyFirstBatchSmart(List<TransactionItem> firstBatch)
    {
        _currentPage = PagingConstants.FirstPageNumber + 1;
        _hasMoreItems = firstBatch.Count == PagingConstants.DefaultPageSize;

        if (!string.Equals(_lastRenderedCurrencyCode, CurrencyHelper.CurrentCode, StringComparison.Ordinal))
        {
            _lastRenderedCurrencyCode = CurrencyHelper.CurrentCode;
            _displayedTransactions.Clear();
        }

        if (firstBatch.Count == 0)
        {
            if (_displayedTransactions.Count > 0)
            {
                _displayedTransactions.Clear();
            }

            return;
        }

        int sharedCount = Math.Min(_displayedTransactions.Count, firstBatch.Count);
        for (int i = 0; i < sharedCount; i++)
        {
            if (!IsSameTransaction(_displayedTransactions[i], firstBatch[i]))
            {
                _displayedTransactions[i] = firstBatch[i];
            }
        }

        for (int i = sharedCount; i < firstBatch.Count; i++)
        {
            _displayedTransactions.Add(firstBatch[i]);
        }

        while (_displayedTransactions.Count > firstBatch.Count)
        {
            _displayedTransactions.RemoveAt(_displayedTransactions.Count - 1);
        }
    }

    private static bool IsSameTransaction(TransactionItem a, TransactionItem b)
    {
        return string.Equals(a.Id, b.Id, StringComparison.Ordinal)
            && a.Type == b.Type
            && a.AccountType == b.AccountType
            && a.Number == b.Number
            && a.Amount == b.Amount
            && a.SettledAmount == b.SettledAmount
            && string.Equals(a.CustomerName, b.CustomerName, StringComparison.Ordinal)
            && string.Equals(a.Notes, b.Notes, StringComparison.Ordinal)
            && string.Equals(a.IssueDate, b.IssueDate, StringComparison.Ordinal);
    }

    private TransactionQuery BuildQuery(int pageNumber, string searchText)
    {
        return new TransactionQuery
        {
            Filter = TransactionFilter.All,
            AccountType = _currentAccountTypeFilter,
            SearchText = searchText,
            PageNumber = pageNumber,
            PageSize = PagingConstants.DefaultPageSize
        };
    }

    private void ApplySuppliersFeatureVisibility()
    {
        bool suppliersEnabled = AppFeaturePreferences.IsSuppliersEnabled;
        AccountTypeFilterBorder.IsVisible = suppliersEnabled;

        if (!suppliersEnabled)
        {
            _currentAccountTypeFilter = CustomerAccountType.Customer;
            _wasSuppliersEnabled = false;
            return;
        }

        if (!_wasSuppliersEnabled)
        {
            _currentAccountTypeFilter = null;
            _wasSuppliersEnabled = true;
            UpdateAccountTypeFilterStyle();
        }
    }

    private async void OnAllAccountsFilterTapped(object? sender, TappedEventArgs e)
    {
        if (_currentAccountTypeFilter is null)
        {
            return;
        }

        await SwitchAccountTypeFilterAsync(null);
    }

    private async void OnCustomersOnlyFilterTapped(object? sender, TappedEventArgs e)
    {
        if (_currentAccountTypeFilter == CustomerAccountType.Customer)
        {
            return;
        }

        await SwitchAccountTypeFilterAsync(CustomerAccountType.Customer);
    }

    private async void OnSuppliersOnlyFilterTapped(object? sender, TappedEventArgs e)
    {
        if (_currentAccountTypeFilter == CustomerAccountType.Supplier)
        {
            return;
        }

        await SwitchAccountTypeFilterAsync(CustomerAccountType.Supplier);
    }

    private async Task SwitchAccountTypeFilterAsync(CustomerAccountType? filter)
    {
        _currentAccountTypeFilter = filter;
        UpdateAccountTypeFilterStyle();

        await SafeUiHelper.RunSafeAsync(async () =>
        {
            await RefreshHeaderCountAsync();
            await ReloadTransactionsAsync();
        }, nameof(SwitchAccountTypeFilterAsync));
    }

    private void UpdateAccountTypeFilterStyle()
    {
        Color activeBg = GetColorResource("BrandNavy");
        Color activeText = Colors.White;
        Color inactiveText = GetColorResource("LightOnSurface");

        bool isAll = _currentAccountTypeFilter is null;
        bool isCustomers = _currentAccountTypeFilter == CustomerAccountType.Customer;
        bool isSuppliers = _currentAccountTypeFilter == CustomerAccountType.Supplier;

        AllAccountsFilterButton.BackgroundColor = isAll ? activeBg : Colors.Transparent;
        AllAccountsFilterLabel.TextColor = isAll ? activeText : inactiveText;

        CustomersOnlyFilterButton.BackgroundColor = isCustomers ? activeBg : Colors.Transparent;
        CustomersOnlyFilterLabel.TextColor = isCustomers ? activeText : inactiveText;

        SuppliersOnlyFilterButton.BackgroundColor = isSuppliers ? activeBg : Colors.Transparent;
        SuppliersOnlyFilterLabel.TextColor = isSuppliers ? activeText : inactiveText;
    }

    private static Color GetColorResource(string key)
    {
        if (Application.Current?.Resources.TryGetValue(key, out object? value) == true && value is Color color)
        {
            return color;
        }

        return Colors.Black;
    }

    /// <summary>
    /// يحمّل الدفعة التالية (20 حركة) من قاعدة البيانات على خيط خلفي ويضيفها أسفل القائمة الحالية.
    /// </summary>
    private async Task LoadNextPageAsync()
    {
        if (_isLoading || !_hasMoreItems)
        {
            return;
        }

        _isLoading = true;
        int version = _reloadVersion;
        var query = BuildQuery(_currentPage, _currentSearchQuery);

        try
        {
            List<TransactionItem> batch = await Task.Run(() => _transactionService.GetPagedAsync(query));
            if (version != _reloadVersion)
            {
                return;
            }

            foreach (TransactionItem item in batch)
            {
                _displayedTransactions.Add(item);
            }

            _hasMoreItems = batch.Count == PagingConstants.DefaultPageSize;
            _currentPage++;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر تحميل الدفعة التالية من الحركات: {ex.Message}");
        }
        finally
        {
            _isLoading = false;
        }
    }

    /// <summary>
    /// يمرّر بيانات الحركة إلى بطاقتها عبر دالة Load عند إنشائها أو إعادة استخدامها.
    /// </summary>
    private void OnTransactionCardBindingContextChanged(object? sender, EventArgs e)
    {
        if (sender is TransactionCardControl card && card.BindingContext is TransactionItem item)
        {
            card.Load(item);
        }
    }

    /// <summary>
    /// يُستدعى تلقائيًا عند النزول لنهاية القائمة لتحميل الـ 20 حركة التالية.
    /// </summary>
    private async void OnRemainingItemsThresholdReached(object? sender, EventArgs e)
    {
        await LoadNextPageAsync();
    }

    /// <summary>
    /// يُستدعى عند ضغط المستخدم على Enter (أو أيقونة البحث) للبحث مباشرة في قاعدة البيانات.
    /// </summary>
    private async void OnSearchSubmitted(object? sender, string searchText)
    {
        _currentSearchQuery = searchText;
        await RefreshHeaderCountAsync();
        await ReloadTransactionsAsync();
    }

    /// <summary>
    /// يُستدعى عند مسح البحث لإرجاع جميع الحركات من قاعدة البيانات.
    /// </summary>
    private async void OnSearchCleared(object? sender, EventArgs e)
    {
        _currentSearchQuery = string.Empty;
        await RefreshHeaderCountAsync();
        await ReloadTransactionsAsync();
    }

    /// <summary>
    /// يُستدعى عند الضغط على بطاقة حركة؛ يفتح كنترول تفاصيل الفاتورة أو كنترول تفاصيل السند حسب النوع.
    /// </summary>
    private PaymentBondDetailsControl EnsurePaymentBondDetailsOverlay()
    {
        if (_paymentBondDetailsOverlay is not null)
        {
            return _paymentBondDetailsOverlay;
        }

        _paymentBondDetailsOverlay = new PaymentBondDetailsControl { IsVisible = false };
        _paymentBondDetailsOverlay.WhatsAppClicked += OnBondDetailsWhatsAppClicked;
        _paymentBondDetailsOverlay.SmsClicked += OnBondDetailsSmsClicked;
        _paymentBondDetailsOverlay.EditClicked += OnBondDetailsEditClicked;
        _paymentBondDetailsOverlay.DeleteClicked += OnBondDetailsDeleteClicked;
        _paymentBondDetailsOverlay.Closed += OnBondDetailsClosed;
        OverlaysHost.Children.Add(_paymentBondDetailsOverlay);
        return _paymentBondDetailsOverlay;
    }

    private InvoiceDetailsControl EnsureInvoiceDetailsOverlay()
    {
        if (_invoiceDetailsOverlay is not null)
        {
            return _invoiceDetailsOverlay;
        }

        _invoiceDetailsOverlay = new InvoiceDetailsControl { IsVisible = false };
        _invoiceDetailsOverlay.WhatsAppClicked += OnInvoiceDetailsWhatsAppClicked;
        _invoiceDetailsOverlay.SmsClicked += OnInvoiceDetailsSmsClicked;
        _invoiceDetailsOverlay.EditClicked += OnInvoiceDetailsEditClicked;
        _invoiceDetailsOverlay.DeleteClicked += OnInvoiceDetailsDeleteClicked;
        _invoiceDetailsOverlay.Closed += OnInvoiceDetailsClosed;
        OverlaysHost.Children.Add(_invoiceDetailsOverlay);
        return _invoiceDetailsOverlay;
    }

    private AddInvoiceControl EnsureEditInvoiceOverlay()
    {
        if (_editInvoiceOverlay is not null)
        {
            return _editInvoiceOverlay;
        }

        _editInvoiceOverlay = new AddInvoiceControl { IsVisible = false };
        _editInvoiceOverlay.Saved += OnEditTransactionSaved;
        _editInvoiceOverlay.Cancelled += OnEditInvoiceCancelled;
        OverlaysHost.Children.Add(_editInvoiceOverlay);
        return _editInvoiceOverlay;
    }

    private AddPaymentBondControl EnsureEditPaymentBondOverlay()
    {
        if (_editPaymentBondOverlay is not null)
        {
            return _editPaymentBondOverlay;
        }

        _editPaymentBondOverlay = new AddPaymentBondControl { IsVisible = false };
        _editPaymentBondOverlay.Saved += OnEditTransactionSaved;
        _editPaymentBondOverlay.Cancelled += OnEditBondCancelled;
        OverlaysHost.Children.Add(_editPaymentBondOverlay);
        return _editPaymentBondOverlay;
    }

    private async void OnInvoiceDetailsEditClicked(object? sender, TransactionItem item)
    {
        if (_isOpeningOverlay)
        {
            return;
        }

        _isOpeningOverlay = true;
        try
        {
            await SafeUiHelper.RunSafeAsync(async () =>
            {
                Invoice? fullInvoice = await _invoiceService.GetByIdWithItemsAsync(item.Id);
                if (fullInvoice is null)
                {
                    await DisplayAlertAsync("تنبيه", "تعذّر العثور على الفاتورة المطلوب تعديلها.", "حسناً");
                    return;
                }

                Customer customer = await _customerService.GetByIdAsync(item.CustomerId)
                    ?? new Customer { Id = item.CustomerId, Name = item.CustomerName, AccountType = item.AccountType };

                if (_invoiceDetailsOverlay is not null)
                {
                    _invoiceDetailsOverlay.IsVisible = false;
                }

                AddInvoiceControl editOverlay = EnsureEditInvoiceOverlay();
                editOverlay.IsVisible = true;
                editOverlay.LoadForEdit(_invoiceService, customer, fullInvoice);
            }, nameof(OnInvoiceDetailsEditClicked), this, "تعذّر فتح شاشة تعديل الفاتورة.");
        }
        finally
        {
            _isOpeningOverlay = false;
        }
    }

    private async void OnBondDetailsEditClicked(object? sender, TransactionItem item)
    {
        if (_isOpeningOverlay)
        {
            return;
        }

        _isOpeningOverlay = true;
        try
        {
            await SafeUiHelper.RunSafeAsync(async () =>
            {
                PaymentBond? fullBond = await _paymentBondService.GetByIdWithAllocationsAsync(item.Id);
                if (fullBond is null)
                {
                    await DisplayAlertAsync("تنبيه", "تعذّر العثور على سند القبض المطلوب تعديله.", "حسناً");
                    return;
                }

                Customer customer = await _customerService.GetByIdAsync(item.CustomerId)
                    ?? new Customer { Id = item.CustomerId, Name = item.CustomerName, AccountType = item.AccountType };

                if (_paymentBondDetailsOverlay is not null)
                {
                    _paymentBondDetailsOverlay.IsVisible = false;
                }

                AddPaymentBondControl editOverlay = EnsureEditPaymentBondOverlay();
                editOverlay.IsVisible = true;
                editOverlay.LoadForEdit(_paymentBondService, customer, fullBond);
            }, nameof(OnBondDetailsEditClicked), this, "تعذّر فتح شاشة تعديل سند القبض.");
        }
        finally
        {
            _isOpeningOverlay = false;
        }
    }

    private async void OnEditTransactionSaved(object? sender, object e)
    {
        await SafeUiHelper.RunSafeAsync(async () =>
        {
            if (_editInvoiceOverlay is not null)
            {
                _editInvoiceOverlay.IsVisible = false;
            }

            if (_editPaymentBondOverlay is not null)
            {
                _editPaymentBondOverlay.IsVisible = false;
            }

            await RefreshHeaderCountAsync();
            await ReloadTransactionsAsync();
        }, nameof(OnEditTransactionSaved), this, "تم حفظ التعديل لكن تعذّر تحديث القائمة.");
    }

    private void OnEditInvoiceCancelled(object? sender, EventArgs e)
    {
        if (_editInvoiceOverlay is not null)
        {
            _editInvoiceOverlay.IsVisible = false;
        }
    }

    private void OnEditBondCancelled(object? sender, EventArgs e)
    {
        if (_editPaymentBondOverlay is not null)
        {
            _editPaymentBondOverlay.IsVisible = false;
        }
    }

    private async void OnTransactionCardClicked(object? sender, TransactionItem item)
    {
        if (item.Type == TransactionType.Invoice)
        {
            await OpenInvoiceDetailsAsync(item);
            return;
        }

        // نفتح النافذة المنبثقة لتفاصيل سند القبض ونمرّر لها بيانات السند.
        PaymentBondDetailsControl overlay = EnsurePaymentBondDetailsOverlay();
        overlay.IsVisible = true;
        overlay.Load(item);
    }

    /// <summary>
    /// يفتح نافذة تفاصيل الفاتورة ويجلب أصنافها من قاعدة البيانات إذا كانت فاتورة تفصيلية.
    /// </summary>
    private async Task OpenInvoiceDetailsAsync(TransactionItem invoiceItem)
    {
        if (_isOpeningOverlay)
        {
            return;
        }

        _isOpeningOverlay = true;
        try
        {
            List<InvoiceItem>? items = null;
            if (invoiceItem.IsDetailed)
            {
                Invoice? fullInvoice = await _invoiceService.GetByIdWithItemsAsync(invoiceItem.Id);
                items = fullInvoice?.Items;
            }

            InvoiceDetailsControl overlay = EnsureInvoiceDetailsOverlay();
            overlay.IsVisible = true;
            overlay.Load(invoiceItem, items);
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر تحميل تفاصيل الفاتورة. يرجى المحاولة مرة أخرى.", "حسناً");
        }
        finally
        {
            _isOpeningOverlay = false;
        }
    }

    private void OnInvoiceDetailsClosed(object? sender, EventArgs e)
    {
        if (_invoiceDetailsOverlay is not null)
        {
            _invoiceDetailsOverlay.IsVisible = false;
        }
    }

    /// <summary>
    /// يفتح واتساب برسالة تفاصيل الفاتورة (السريعة أو التفصيلية بأصنافها).
    /// </summary>
    private async void OnInvoiceDetailsWhatsAppClicked(object? sender, TransactionItem invoice)
    {
        if (string.IsNullOrWhiteSpace(invoice.CustomerPhone))
        {
            await DisplayAlertAsync("تنبيه", AccountTypeLabels.NoPhoneAlert(invoice.AccountType), "حسناً");
            return;
        }

        try
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatInvoiceMessage(
                MessageTemplateStore.GetInvoiceTemplate(invoice.AccountType),
                invoice,
                _invoiceDetailsOverlay?.CurrentItems,
                storeName);
            string whatsappMessage = _messageTemplateService.AppendWhatsAppSignature(message);
            string phone = FormatPhoneForWhatsApp(invoice.CustomerPhone);
            await Launcher.Default.OpenAsync($"https://wa.me/{phone}?text={Uri.EscapeDataString(whatsappMessage)}");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر فتح تطبيق واتساب على هذا الجهاز.", "حسناً");
        }
    }

    /// <summary>
    /// يفتح تطبيق الرسائل القصيرة (SMS) برسالة تفاصيل الفاتورة.
    /// </summary>
    private async void OnInvoiceDetailsSmsClicked(object? sender, TransactionItem invoice)
    {
        if (string.IsNullOrWhiteSpace(invoice.CustomerPhone))
        {
            await DisplayAlertAsync("تنبيه", AccountTypeLabels.NoPhoneAlert(invoice.AccountType), "حسناً");
            return;
        }

        try
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatInvoiceMessage(
                MessageTemplateStore.GetInvoiceTemplate(invoice.AccountType),
                invoice,
                _invoiceDetailsOverlay?.CurrentItems,
                storeName);
            if (Sms.Default.IsComposeSupported)
            {
                await Sms.Default.ComposeAsync(new SmsMessage(message, invoice.CustomerPhone));
                return;
            }

            await Launcher.Default.OpenAsync($"sms:{invoice.CustomerPhone}?body={Uri.EscapeDataString(message)}");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر فتح تطبيق الرسائل القصيرة على هذا الجهاز.", "حسناً");
        }
    }

    /// <summary>
    /// يطلب تأكيد المستخدم ثم يحذف الفاتورة وأصنافها وتوزيعاتها ناعمًا (مع إعادة التوزيع التلقائي) ويحدّث القائمة.
    /// </summary>
    private async void OnInvoiceDetailsDeleteClicked(object? sender, TransactionItem invoice)
    {
        if (_isDeleting)
        {
            return;
        }

        _isDeleting = true;
        try
        {
            bool confirmed = await DisplayAlertAsync(
                "تأكيد الحذف",
                $"هل أنت متأكد من حذف الفاتورة #INV-{invoice.Number} بقيمة {invoice.Amount:N0} {CurrencyHelper.Symbol}؟",
                "حذف",
                "إلغاء");

            if (!confirmed)
            {
                return;
            }

            await _invoiceService.SoftDeleteAsync(invoice.Id);
            if (_invoiceDetailsOverlay is not null)
            {
                _invoiceDetailsOverlay.IsVisible = false;
            }

            await RefreshHeaderCountAsync();
            await ReloadTransactionsAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر حذف الفاتورة: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر حذف الفاتورة. يرجى المحاولة مرة أخرى.", "حسناً");
        }
        finally
        {
            _isDeleting = false;
        }
    }

    private void OnBondDetailsClosed(object? sender, EventArgs e)
    {
        if (_paymentBondDetailsOverlay is not null)
        {
            _paymentBondDetailsOverlay.IsVisible = false;
        }
    }

    /// <summary>
    /// يفتح واتساب برسالة إيصال سند القبض الجاهزة للعميل.
    /// </summary>
    private async void OnBondDetailsWhatsAppClicked(object? sender, TransactionItem bond)
    {
        if (string.IsNullOrWhiteSpace(bond.CustomerPhone))
        {
            await DisplayAlertAsync("تنبيه", AccountTypeLabels.NoPhoneAlert(bond.AccountType), "حسناً");
            return;
        }

        try
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatReceiptMessage(
                MessageTemplateStore.GetReceiptTemplate(bond.AccountType),
                bond,
                storeName);
            string whatsappMessage = _messageTemplateService.AppendWhatsAppSignature(message);
            string phone = FormatPhoneForWhatsApp(bond.CustomerPhone);
            await Launcher.Default.OpenAsync($"https://wa.me/{phone}?text={Uri.EscapeDataString(whatsappMessage)}");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر فتح تطبيق واتساب على هذا الجهاز.", "حسناً");
        }
    }

    /// <summary>
    /// يفتح تطبيق الرسائل القصيرة (SMS) برسالة إيصال سند القبض الجاهزة للعميل.
    /// </summary>
    private async void OnBondDetailsSmsClicked(object? sender, TransactionItem bond)
    {
        if (string.IsNullOrWhiteSpace(bond.CustomerPhone))
        {
            await DisplayAlertAsync("تنبيه", AccountTypeLabels.NoPhoneAlert(bond.AccountType), "حسناً");
            return;
        }

        try
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatReceiptMessage(
                MessageTemplateStore.GetReceiptTemplate(bond.AccountType),
                bond,
                storeName);
            if (Sms.Default.IsComposeSupported)
            {
                await Sms.Default.ComposeAsync(new SmsMessage(message, bond.CustomerPhone));
                return;
            }

            await Launcher.Default.OpenAsync($"sms:{bond.CustomerPhone}?body={Uri.EscapeDataString(message)}");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر فتح تطبيق الرسائل القصيرة على هذا الجهاز.", "حسناً");
        }
    }

    /// <summary>
    /// يطلب تأكيد المستخدم ثم يحذف سند القبض وتوزيعاته ناعمًا ويحدّث قائمة الحركات فورًا.
    /// </summary>
    private async void OnBondDetailsDeleteClicked(object? sender, TransactionItem bond)
    {
        if (_isDeleting)
        {
            return;
        }

        _isDeleting = true;
        try
        {
            bool confirmed = await DisplayAlertAsync(
                "تأكيد الحذف",
                $"هل أنت متأكد من حذف {AccountTypeLabels.BondDefinite(bond.AccountType)} #RC-{bond.Number} بقيمة {bond.Amount:N0} {CurrencyHelper.Symbol}؟",
                "حذف",
                "إلغاء");

            if (!confirmed)
            {
                return;
            }

            await _paymentBondService.SoftDeleteAsync(bond.Id);
            if (_paymentBondDetailsOverlay is not null)
            {
                _paymentBondDetailsOverlay.IsVisible = false;
            }

            await RefreshHeaderCountAsync();
            await ReloadTransactionsAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر حذف سند القبض: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر حذف سند القبض. يرجى المحاولة مرة أخرى.", "حسناً");
        }
        finally
        {
            _isDeleting = false;
        }
    }

    private static string FormatPhoneForWhatsApp(string phone)
    {
        string digitsOnly = new string(phone.Where(char.IsDigit).ToArray());
        return digitsOnly.Length == YemenLocalPhoneLength ? YemenCountryCode + digitsOnly : digitsOnly;
    }

    /// <summary>
    /// ينتقل إلى شاشة العملاء عند الضغط على تبويب «العملاء».
    /// </summary>
    private async void OnClientsTabTapped(object? sender, TappedEventArgs e)
    {
        await SafeUiHelper.GoToRouteSafeAsync("//ClientsPage", false);
    }

    /// <summary>
    /// يعترض زر الرجوع في الجوال ليغلق النافذة المفتوحة أولاً، أو يعود إلى شاشة العملاء الرئيسية بدل الخروج من التطبيق.
    /// </summary>
    protected override bool OnBackButtonPressed()
    {
        if (_editInvoiceOverlay is { IsVisible: true })
        {
            _editInvoiceOverlay.IsVisible = false;
            KeyboardHelper.HideKeyboard();
            return true;
        }

        if (_editPaymentBondOverlay is { IsVisible: true })
        {
            _editPaymentBondOverlay.IsVisible = false;
            KeyboardHelper.HideKeyboard();
            return true;
        }

        if (_invoiceDetailsOverlay is { IsVisible: true })
        {
            _invoiceDetailsOverlay.IsVisible = false;
            return true;
        }

        if (_paymentBondDetailsOverlay is { IsVisible: true })
        {
            _paymentBondDetailsOverlay.IsVisible = false;
            return true;
        }

        Dispatcher.Dispatch(() => _ = SafeUiHelper.GoToRouteSafeAsync("//ClientsPage", false));
        return true;
    }

    /// <summary>
    /// ينتقل إلى شاشة الإعدادات عند الضغط على تبويب «الإعدادات».
    /// </summary>
    private async void OnSettingsTabTapped(object? sender, TappedEventArgs e)
    {
        await SafeUiHelper.GoToRouteSafeAsync("//SettingsPage", false);
    }
}
