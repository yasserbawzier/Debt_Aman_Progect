using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Debt_Aman_Project.Controls;
using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
using DebtAman.Logic.Constants;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Models;
using DebtAman.Logic.Services;
using Microsoft.Maui.Controls.Shapes;

namespace Debt_Aman_Project.Pages;

/// <summary>
/// شاشة كشف حساب عميل محدد؛ تعرض الرصيد المستحق الملون، إجمالي الفواتير والسداد،
/// الفلترة بالتاريخ أو الفواتير غير المسددة، وحركات العميل باستخدام TransactionCardControl.
/// </summary>
public partial class CustomerStatementPage : ContentPage
{
    private static string CurrencySuffix => CurrencyHelper.Symbol;
    private const string YemenCountryCode = "967";
    private const int YemenLocalPhoneLength = 9;

    // ألوان الجانب الأيمن الغامق لبطاقة الرصيد حسب الحالة.
    private static readonly Color RedAccentColor = Color.FromArgb("#8E1010");
    private static readonly Color BlueAccentColor = Color.FromArgb("#163AA3");
    private static readonly Color GreenAccentColor = Color.FromArgb("#004E37");

    // خدمات طبقة المنطق المحقونة عبر الـ Constructor.
    private readonly TransactionService _transactionService;
    private readonly InvoiceService _invoiceService;
    private readonly PaymentBondService _paymentBondService;
    private readonly CustomerService _customerService;
    private readonly StoreService _storeService;
    private readonly MessageTemplateService _messageTemplateService;
    private readonly StatementPdfService _statementPdfService;

    // قائمة حركات العميل المعروضة حاليًا.
    private readonly ObservableCollection<TransactionItem> _displayedTransactions = new();

    // بيانات العميل وحالة الفلترة والصفحات وتصدير PDF.
    private Customer? _customer;
    private int _currentPage = PagingConstants.FirstPageNumber;
    private bool _isLoading;
    private bool _hasMoreItems = true;
    private bool _unpaidOnly;
    private bool _sinceLastClosure;
    private CustomerClosureRange? _activeClosureRange;
    private bool _isInitializingDates;
    private bool _isExportingPdf;
    private bool _isSendingTextStatement;
    private bool _isDownloadingAllParts;
    private bool _isDeleting;
    private bool _isOpeningOverlay;
    private bool _isNavigatingBack;
    private int _reloadVersion;
    private string? _lastGeneratedPdfPath;
    private CancellationTokenSource? _pdfExportCts;
    private readonly List<GeneratedStatementFile> _generatedStatementFiles = new();

    // النوافذ المنبثقة الثقيلة تُنشأ كسولًا عند الحاجة فقط (Lazy) لتسريع فتح شاشة كشف الحساب.
    private PaymentBondDetailsControl? _paymentBondDetailsOverlay;
    private InvoiceDetailsControl? _invoiceDetailsOverlay;
    private AddInvoiceControl? _editInvoiceOverlay;
    private AddPaymentBondControl? _editPaymentBondOverlay;
    private StatementPdfReadyControl? _pdfReadyOverlay;
    private const double BusyButtonOpacity = 0.65;
    private const int LoadingRenderDelayMs = 90;
    private const int MaxFileNameCustomerLength = 40;

    private sealed record GeneratedStatementFile(
        string DisplayTitle,
        string Subtitle,
        string SuggestedFileName,
        string CacheFilePath);

    /// <summary>
    /// يهيئ صفحة كشف الحساب بخدمات طبقة المنطق عبر Dependency Injection.
    /// </summary>
    public CustomerStatementPage(
        TransactionService transactionService,
        InvoiceService invoiceService,
        PaymentBondService paymentBondService,
        CustomerService customerService,
        StoreService storeService,
        MessageTemplateService messageTemplateService,
        StatementPdfService statementPdfService)
    {
        InitializeComponent();

        _transactionService = transactionService;
        _invoiceService = invoiceService;
        _paymentBondService = paymentBondService;
        _customerService = customerService;
        _storeService = storeService;
        _messageTemplateService = messageTemplateService;
        _statementPdfService = statementPdfService;

        StatementCollectionView.ItemsSource = _displayedTransactions;
        InitializeStaticVisuals();
        _ = Task.Run(CleanupOrphanStatementCacheFiles);
    }

    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        base.OnNavigatedFrom(args);
        _pdfExportCts?.Cancel();
        DeleteGeneratedPdfFile();
    }

    /// <summary>
    /// يهيئ الصفحة لعميل محدد ويضبط التاريخ الافتراضي (لمدة شهر كامل قبل تاريخ اليوم وحتى اليوم).
    /// </summary>
    public void Load(Customer customer)
    {
        _customer = customer;
        _unpaidOnly = false;
        _sinceLastClosure = false;
        _activeClosureRange = null;
        PageTitleLabel.Text = AccountTypeLabels.StatementTitle(customer.AccountType);
        CustomerSubtitleLabel.Text = $"{customer.Name} — سجل الحركات والرصيد";

        // نضبط نطاق التاريخ الافتراضي لشهر كامل من تاريخ اليوم للخلف (مثل 11-06 إلى 12-06) بدون تشغيل الحدث مرتين.
        _isInitializingDates = true;
        DateTime today = DateTime.Today;
        FromDatePicker.Date = today.AddMonths(-1);
        ToDatePicker.Date = today;
        _isInitializingDates = false;

        UpdateQuickFilterButtonsStyle();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_customer is not null)
        {
            await RefreshStatementAsync();
        }
    }

    /// <summary>
    /// يحدّث ملخص الرصيد وإجمالي الفواتير والسداد ويعيد تحميل حركات العميل.
    /// </summary>
    private async Task RefreshStatementAsync()
    {
        if (_customer is null)
        {
            return;
        }

        // نسمح بظهور صفحة كشف الحساب فورًا ثم نحمّل الرصيد والدفعة الأولى بالتوازي على خيط خلفي.
        await Task.Yield();

        try
        {
            string customerId = _customer.Id;

            if (_sinceLastClosure)
            {
                await RefreshActiveClosureRangeAsync(customerId);
            }

            TransactionQuery firstQuery = BuildCurrentQuery(PagingConstants.FirstPageNumber);

            Task<(decimal OpenInvoices, decimal OpenPayments, decimal Balance)> summaryTask =
                Task.Run(() => _transactionService.GetCustomerOpenSummaryAsync(customerId));
            Task<int> countTask = Task.Run(() => _transactionService.GetTotalCountAsync(firstQuery));
            Task<List<TransactionItem>> batchTask = Task.Run(() => _transactionService.GetPagedAsync(firstQuery));

            await Task.WhenAll(summaryTask, countTask, batchTask);

            ApplySummaryVisuals(summaryTask.Result.Balance);
            TransactionsCountLabel.Text = $"{countTask.Result} حركات";

            _currentPage = PagingConstants.FirstPageNumber + 1;
            _hasMoreItems = batchTask.Result.Count == PagingConstants.DefaultPageSize;
            _displayedTransactions.Clear();
            foreach (TransactionItem item in batchTask.Result)
            {
                _displayedTransactions.Add(item);
            }
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر تحميل كشف الحساب. يرجى المحاولة مرة أخرى.", "حسناً");
        }
    }

    private void ApplySummaryVisuals(decimal balance)
    {
        CustomerAccountType accountType = _customer?.AccountType ?? CustomerAccountType.Customer;
        string statusText = AccountTypeLabels.BalanceStatusLabel(balance, accountType);
        BalanceLabel.Text = $"{Math.Abs(balance):N0} {CurrencySuffix}";

        if (balance > 0m)
        {
            SetBannerStyle("ErrorRed", RedAccentColor, "Icon_CallMade", statusText);
        }
        else if (balance < 0m)
        {
            SetBannerStyle("CreditBlue", BlueAccentColor, "Icon_CallReceived", statusText);
        }
        else
        {
            SetBannerStyle("SuccessGreen", GreenAccentColor, "Icon_CheckCircle", statusText);
        }
    }

    private void SetBannerStyle(string mainColorKey, Color accentColor, string iconKey, string statusText)
    {
        BalanceCardBorder.BackgroundColor = GetColorResource(mainColorKey);
        BalanceAccentBox.BackgroundColor = accentColor;
        StatusIconPath.Data = IconGeometryHelper.GetGeometry(iconKey);
        StatusTextLabel.Text = statusText;
    }

    /// <summary>
    /// يصفّر القائمة ويحمّل عداد الحركات وأول دفعة حسب الفلتر الحالي (تاريخ أو فواتير غير مسددة)
    /// مع حماية من تداخل الطلبات والأخطاء غير المتوقعة.
    /// </summary>
    private async Task ReloadTransactionsAsync()
    {
        if (_customer is null)
        {
            return;
        }

        int version = ++_reloadVersion;
        _currentPage = PagingConstants.FirstPageNumber;
        _hasMoreItems = true;
        _displayedTransactions.Clear();

        try
        {
            TransactionQuery countQuery = BuildCurrentQuery(PagingConstants.FirstPageNumber);
            int count = await Task.Run(() => _transactionService.GetTotalCountAsync(countQuery));
            if (version != _reloadVersion)
            {
                return;
            }

            TransactionsCountLabel.Text = $"{count} حركات";
            await LoadNextPageAsync(version);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر إعادة تحميل حركات كشف الحساب: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر تحميل حركات كشف الحساب. يرجى المحاولة مرة أخرى.", "حسناً");
        }
    }

    private async Task LoadNextPageAsync(int? expectedVersion = null)
    {
        if (_customer is null || _isLoading || !_hasMoreItems)
        {
            return;
        }

        _isLoading = true;
        int version = expectedVersion ?? _reloadVersion;
        TransactionQuery query = BuildCurrentQuery(_currentPage);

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
            Debug.WriteLine($"تعذّر تحميل الدفعة التالية من كشف الحساب: {ex.Message}");
        }
        finally
        {
            _isLoading = false;
        }
    }

    /// <summary>
    /// يبني كائن الاستعلام حسب وضع الفلترة: كل الفواتير غير المسددة، أو من آخر إقفال بدقة الحركة، أو حسب التاريخ.
    /// </summary>
    private TransactionQuery BuildCurrentQuery(int pageNumber)
    {
        bool applyClosureBoundary = !_unpaidOnly && _sinceLastClosure && _activeClosureRange is not null;

        return new TransactionQuery
        {
            CustomerId = _customer!.Id,
            Filter = _unpaidOnly ? TransactionFilter.InvoicesOnly : TransactionFilter.All,
            UnpaidInvoicesOnly = _unpaidOnly,
            // عند اختيار «الفواتير غير المسددة» نعرض كل الفواتير غير المسددة للعميل بغض النظر عن التاريخ.
            FromDate = _unpaidOnly ? null : FromDatePicker.Date,
            ToDate = _unpaidOnly ? null : ToDatePicker.Date,
            AfterIssueDate = applyClosureBoundary ? _activeClosureRange!.AfterIssueDate : null,
            AfterTypeCode = applyClosureBoundary ? _activeClosureRange!.AfterTypeCode : null,
            AfterNumber = applyClosureBoundary ? _activeClosureRange!.AfterNumber : null,
            AfterId = applyClosureBoundary ? _activeClosureRange!.AfterId : null,
            PageNumber = pageNumber,
            PageSize = PagingConstants.DefaultPageSize
        };
    }

    private void UpdateQuickFilterButtonsStyle()
    {
        Color redBg = GetColorResource("ErrorRed");
        Color navyBg = GetColorResource("BrandNavy");
        Color inactiveBg = GetColorResource("LightSurfaceLowest");
        Color inactiveStroke = GetColorResource("LightOutlineVariant");
        Color inactiveText = GetColorResource("LightOnSurfaceVariant");

        UnpaidFilterButton.BackgroundColor = _unpaidOnly ? redBg : inactiveBg;
        UnpaidFilterButton.Stroke = _unpaidOnly ? redBg : inactiveStroke;
        UnpaidFilterLabel.TextColor = _unpaidOnly ? Colors.White : inactiveText;
        UnpaidFilterIconPath.Fill = _unpaidOnly ? Colors.White : inactiveText;

        LastClosureFilterButton.BackgroundColor = _sinceLastClosure ? navyBg : inactiveBg;
        LastClosureFilterButton.Stroke = _sinceLastClosure ? navyBg : inactiveStroke;
        LastClosureFilterLabel.TextColor = _sinceLastClosure ? Colors.White : inactiveText;
        LastClosureFilterIconPath.Fill = _sinceLastClosure ? Colors.White : inactiveText;
    }

    private void InitializeStaticVisuals()
    {
        BackIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ArrowForward");
        WalletIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Wallet");
        UnpaidFilterIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ListAlt");
        LastClosureFilterIconPath.Data = IconGeometryHelper.GetGeometry("Icon_CheckCircle");
        PdfIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Summarize");
        TextStatementIconPath.Data = IconGeometryHelper.GetGeometry("Icon_WhatsApp");
    }

    private async void OnDateRangeChanged(object? sender, DateChangedEventArgs e)
    {
        if (_isInitializingDates || _customer is null)
        {
            return;
        }

        // عند تغيير التاريخ يدويًا نلغي الفلاتر السريعة تلقائيًا لعرض حركات النطاق الزمني المحدد.
        if (_unpaidOnly || _sinceLastClosure)
        {
            _unpaidOnly = false;
            _sinceLastClosure = false;
            _activeClosureRange = null;
            UpdateQuickFilterButtonsStyle();
        }

        await ReloadTransactionsAsync();
    }

    private async void OnUnpaidFilterTapped(object? sender, TappedEventArgs e)
    {
        _unpaidOnly = !_unpaidOnly;
        if (_unpaidOnly)
        {
            _sinceLastClosure = false;
            _activeClosureRange = null;
        }

        UpdateQuickFilterButtonsStyle();
        await ReloadTransactionsAsync();
    }

    private async void OnLastClosureFilterTapped(object? sender, TappedEventArgs e)
    {
        if (_customer is null)
        {
            return;
        }

        await SafeUiHelper.RunSafeAsync(async () =>
        {
            if (_sinceLastClosure)
            {
                _sinceLastClosure = false;
                _activeClosureRange = null;
                SetDatePickersSilently(DateTime.Today.AddMonths(-1), DateTime.Today);
                UpdateQuickFilterButtonsStyle();
                await ReloadTransactionsAsync();
                return;
            }

            CustomerClosureRange? range = await RefreshActiveClosureRangeAsync(_customer.Id);
            if (range is null)
            {
                await DisplayAlertAsync("تنبيه", "لا توجد حركات مسجلة لهذا الحساب بعد.", "حسناً");
                return;
            }

            _unpaidOnly = false;
            _sinceLastClosure = true;
            UpdateQuickFilterButtonsStyle();
            await ReloadTransactionsAsync();
        }, nameof(OnLastClosureFilterTapped), this, "تعذّر حساب نطاق الحركات من آخر إقفال.");
    }

    private async Task<CustomerClosureRange?> RefreshActiveClosureRangeAsync(string customerId)
    {
        CustomerClosureRange? range = await Task.Run(() => _transactionService.GetLastClosureRangeAsync(customerId));
        _activeClosureRange = range;
        if (range is not null)
        {
            SetDatePickersSilently(range.FromDate, range.ToDate);
        }

        return range;
    }

    private void SetDatePickersSilently(DateTime fromDate, DateTime toDate)
    {
        _isInitializingDates = true;
        FromDatePicker.Date = fromDate;
        ToDatePicker.Date = toDate;
        _isInitializingDates = false;
    }

    private void OnTransactionCardBindingContextChanged(object? sender, EventArgs e)
    {
        if (sender is TransactionCardControl card && card.BindingContext is TransactionItem item)
        {
            card.Load(item);
        }
    }

    private async void OnRemainingItemsThresholdReached(object? sender, EventArgs e) => await LoadNextPageAsync();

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
        _editInvoiceOverlay.Saved += OnEditInvoiceSaved;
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
        _editPaymentBondOverlay.Saved += OnEditBondSaved;
        _editPaymentBondOverlay.Cancelled += OnEditBondCancelled;
        OverlaysHost.Children.Add(_editPaymentBondOverlay);
        return _editPaymentBondOverlay;
    }

    private StatementPdfReadyControl EnsurePdfReadyOverlay()
    {
        if (_pdfReadyOverlay is not null)
        {
            return _pdfReadyOverlay;
        }

        _pdfReadyOverlay = new StatementPdfReadyControl { IsVisible = false };
        _pdfReadyOverlay.ShareRequested += OnPdfShareRequested;
        _pdfReadyOverlay.ViewPdfRequested += OnPdfViewRequested;
        _pdfReadyOverlay.Dismissed += OnPdfOverlayDismissed;
        OverlaysHost.Children.Add(_pdfReadyOverlay);
        return _pdfReadyOverlay;
    }

    private async void OnTransactionCardClicked(object? sender, TransactionItem item)
    {
        if (item.Type == TransactionType.Invoice)
        {
            await OpenInvoiceDetailsAsync(item);
            return;
        }

        PaymentBondDetailsControl overlay = EnsurePaymentBondDetailsOverlay();
        overlay.IsVisible = true;
        overlay.Load(item);
    }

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
            await DisplayAlertAsync("تنبيه", "تعذّر تحميل تفاصيل الفاتورة.", "حسناً");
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

    private void OnBondDetailsClosed(object? sender, EventArgs e)
    {
        if (_paymentBondDetailsOverlay is not null)
        {
            _paymentBondDetailsOverlay.IsVisible = false;
        }
    }

    private async void OnInvoiceDetailsWhatsAppClicked(object? sender, TransactionItem invoice)
    {
        await SafeUiHelper.RunSafeAsync(async () =>
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatInvoiceMessage(
                MessageTemplateStore.GetInvoiceTemplate(invoice.AccountType),
                invoice,
                _invoiceDetailsOverlay?.CurrentItems,
                storeName);
            await OpenWhatsAppAsync(invoice.CustomerPhone, message);
        }, nameof(OnInvoiceDetailsWhatsAppClicked), this, "تعذّر تجهيز رسالة واتساب.");
    }

    private async void OnInvoiceDetailsSmsClicked(object? sender, TransactionItem invoice)
    {
        await SafeUiHelper.RunSafeAsync(async () =>
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatInvoiceMessage(
                MessageTemplateStore.GetInvoiceTemplate(invoice.AccountType),
                invoice,
                _invoiceDetailsOverlay?.CurrentItems,
                storeName);
            await OpenSmsAsync(invoice.CustomerPhone, message);
        }, nameof(OnInvoiceDetailsSmsClicked), this, "تعذّر تجهيز الرسالة القصيرة.");
    }

    private async void OnInvoiceDetailsEditClicked(object? sender, TransactionItem invoice)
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
                Invoice? fullInvoice = await _invoiceService.GetByIdWithItemsAsync(invoice.Id);
                if (fullInvoice is null)
                {
                    await DisplayAlertAsync("تنبيه", "تعذّر العثور على الفاتورة المطلوب تعديلها.", "حسناً");
                    return;
                }

                Customer customer = await _customerService.GetByIdAsync(invoice.CustomerId)
                    ?? _customer
                    ?? new Customer { Id = invoice.CustomerId, Name = invoice.CustomerName, AccountType = invoice.AccountType };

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

    private async void OnBondDetailsEditClicked(object? sender, TransactionItem bond)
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
                PaymentBond? fullBond = await _paymentBondService.GetByIdWithAllocationsAsync(bond.Id);
                if (fullBond is null)
                {
                    await DisplayAlertAsync("تنبيه", "تعذّر العثور على سند القبض المطلوب تعديله.", "حسناً");
                    return;
                }

                Customer customer = await _customerService.GetByIdAsync(bond.CustomerId)
                    ?? _customer
                    ?? new Customer { Id = bond.CustomerId, Name = bond.CustomerName, AccountType = bond.AccountType };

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

    private async void OnEditInvoiceSaved(object? sender, Invoice e)
    {
        await SafeUiHelper.RunSafeAsync(async () =>
        {
            if (_editInvoiceOverlay is not null)
            {
                _editInvoiceOverlay.IsVisible = false;
            }

            await RefreshCustomerAndStatementAsync();
        }, nameof(OnEditInvoiceSaved), this, "تم حفظ التعديل لكن تعذّر تحديث كشف الحساب.");
    }

    private async void OnEditBondSaved(object? sender, PaymentBond e)
    {
        await SafeUiHelper.RunSafeAsync(async () =>
        {
            if (_editPaymentBondOverlay is not null)
            {
                _editPaymentBondOverlay.IsVisible = false;
            }

            await RefreshCustomerAndStatementAsync();
        }, nameof(OnEditBondSaved), this, "تم حفظ التعديل لكن تعذّر تحديث كشف الحساب.");
    }

    private async Task RefreshCustomerAndStatementAsync()
    {
        if (_customer is not null)
        {
            Customer? refreshed = await _customerService.GetByIdAsync(_customer.Id);
            if (refreshed is not null)
            {
                _customer = refreshed;
            }
        }

        await RefreshStatementAsync();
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

    private async void OnInvoiceDetailsDeleteClicked(object? sender, TransactionItem invoice)
    {
        if (_isDeleting)
        {
            return;
        }

        _isDeleting = true;
        try
        {
            bool confirmed = await DisplayAlertAsync("تأكيد الحذف", $"هل أنت متأكد من حذف الفاتورة #INV-{invoice.Number}؟", "حذف", "إلغاء");
            if (!confirmed)
            {
                return;
            }

            await _invoiceService.SoftDeleteAsync(invoice.Id);
            if (_invoiceDetailsOverlay is not null)
            {
                _invoiceDetailsOverlay.IsVisible = false;
            }
            await RefreshStatementAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر حذف الفاتورة من كشف الحساب: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر حذف الفاتورة.", "حسناً");
        }
        finally
        {
            _isDeleting = false;
        }
    }

    private async void OnBondDetailsWhatsAppClicked(object? sender, TransactionItem bond)
    {
        await SafeUiHelper.RunSafeAsync(async () =>
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatReceiptMessage(
                MessageTemplateStore.GetReceiptTemplate(bond.AccountType),
                bond,
                storeName);
            await OpenWhatsAppAsync(bond.CustomerPhone, message);
        }, nameof(OnBondDetailsWhatsAppClicked), this, "تعذّر تجهيز رسالة واتساب.");
    }

    private async void OnBondDetailsSmsClicked(object? sender, TransactionItem bond)
    {
        await SafeUiHelper.RunSafeAsync(async () =>
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatReceiptMessage(
                MessageTemplateStore.GetReceiptTemplate(bond.AccountType),
                bond,
                storeName);
            await OpenSmsAsync(bond.CustomerPhone, message);
        }, nameof(OnBondDetailsSmsClicked), this, "تعذّر تجهيز الرسالة القصيرة.");
    }

    private async void OnBondDetailsDeleteClicked(object? sender, TransactionItem bond)
    {
        if (_isDeleting)
        {
            return;
        }

        _isDeleting = true;
        try
        {
            bool confirmed = await DisplayAlertAsync("تأكيد الحذف", $"هل أنت متأكد من حذف {AccountTypeLabels.BondDefinite(bond.AccountType)} #RC-{bond.Number}؟", "حذف", "إلغاء");
            if (!confirmed)
            {
                return;
            }

            await _paymentBondService.SoftDeleteAsync(bond.Id);
            if (_paymentBondDetailsOverlay is not null)
            {
                _paymentBondDetailsOverlay.IsVisible = false;
            }
            await RefreshStatementAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر حذف سند القبض من كشف الحساب: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر حذف سند القبض.", "حسناً");
        }
        finally
        {
            _isDeleting = false;
        }
    }

    private async Task OpenWhatsAppAsync(string? phone, string message)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            string alert = AccountTypeLabels.NoPhoneAlert(_customer?.AccountType ?? CustomerAccountType.Customer);
            await DisplayAlertAsync("تنبيه", alert, "حسناً");
            return;
        }

        try
        {
            string digitsOnly = new string(phone.Where(char.IsDigit).ToArray());
            string international = digitsOnly.Length == YemenLocalPhoneLength ? YemenCountryCode + digitsOnly : digitsOnly;
            string whatsappMessage = _messageTemplateService.AppendWhatsAppSignature(message);
            await Launcher.Default.OpenAsync($"https://wa.me/{international}?text={Uri.EscapeDataString(whatsappMessage)}");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر فتح تطبيق واتساب على هذا الجهاز.", "حسناً");
        }
    }

    private async Task OpenSmsAsync(string? phone, string message)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            string alert = AccountTypeLabels.NoPhoneAlert(_customer?.AccountType ?? CustomerAccountType.Customer);
            await DisplayAlertAsync("تنبيه", alert, "حسناً");
            return;
        }

        try
        {
            if (Sms.Default.IsComposeSupported)
            {
                await Sms.Default.ComposeAsync(new SmsMessage(message, phone));
                return;
            }

            await Launcher.Default.OpenAsync($"sms:{phone}?body={Uri.EscapeDataString(message)}");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر فتح تطبيق الرسائل القصيرة على هذا الجهاز.", "حسناً");
        }
    }

    /// <summary>
    /// يولّد ملف كشف الحساب PDF مطابقًا للفلتر الحالي، ويقسّمه تلقائيًا إلى ملفات مستقلة (حتى 7 صفحات للملف)
    /// عند وجود عدد كبير من الحركات لتفادي حد الصفحات الفارغة في أندرويد، مع شاشة انتظار قابلة للإلغاء.
    /// </summary>
    private async void OnExportPdfTapped(object? sender, TappedEventArgs e)
    {
        if (_customer is null || _isExportingPdf)
        {
            return;
        }

        _isExportingPdf = true;
        _pdfExportCts?.Dispose();
        _pdfExportCts = new CancellationTokenSource();
        CancellationToken cancellationToken = _pdfExportCts.Token;

        SetStatementLoadingVisible(true, $"يرجى الانتظار قليلاً، جاري جلب حركات {AccountTypeLabels.RoleDefinite(_customer.AccountType)}...");

        try
        {
            await Task.Delay(LoadingRenderDelayMs, cancellationToken);
            DeleteGeneratedPdfFile();

            StatementPdfData pdfData = await BuildStatementPdfDataAsync();
            cancellationToken.ThrowIfCancellationRequested();

            UpdateStatementLoadingStatus("جاري تجهيز صفحات كشف الحساب...");
            string safeCustomerName = SanitizeFileName(_customer.Name);
            List<StatementPdfPart> parts = await BuildStatementPdfPartsAsync(pdfData, safeCustomerName);
            cancellationToken.ThrowIfCancellationRequested();

            await GenerateStatementPdfFilesAsync(parts, cancellationToken);
            SetStatementLoadingVisible(false);

            await PresentGeneratedStatementFilesAsync(pdfData.Transactions.Count);
        }
        catch (OperationCanceledException)
        {
            DeleteGeneratedPdfFile();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"فشل تصدير كشف الحساب PDF: {ex}");
            DeleteGeneratedPdfFile();
            SetStatementLoadingVisible(false);
            await DisplayAlertAsync("تنبيه", "تعذّر إنشاء ملف كشف الحساب PDF. يرجى المحاولة مرة أخرى.", "حسناً");
        }
        finally
        {
            SetStatementLoadingVisible(false);
            _pdfExportCts?.Dispose();
            _pdfExportCts = null;
            _isExportingPdf = false;
        }
    }

    private void OnCancelStatementExportTapped(object? sender, TappedEventArgs e)
    {
        if (_pdfExportCts is null || _pdfExportCts.IsCancellationRequested)
        {
            return;
        }

        UpdateStatementLoadingStatus("جاري إلغاء العملية...");
        _pdfExportCts.Cancel();
    }

    /// <summary>
    /// يجهّز ملخص كشف الحساب النصي المطابق للفلتر الحالي (حسب قالب العميل/المورد في الإعدادات)
    /// ويرسله عبر واتساب مباشرة إن توفّر رقم هاتف، أو يفتح نافذة المشاركة/النسخ للرسائل الطويلة أو بدون رقم.
    /// </summary>
    private async void OnSendTextStatementTapped(object? sender, TappedEventArgs e)
    {
        if (_customer is null || _isSendingTextStatement)
        {
            return;
        }

        _isSendingTextStatement = true;
        SendTextStatementButton.Opacity = BusyButtonOpacity;
        try
        {
            await SafeUiHelper.RunSafeAsync(async () =>
            {
                StatementPdfData summaryData = await BuildStatementTextDataAsync();
                string template = MessageTemplateStore.GetStatementTemplate(_customer.AccountType);
                string message = _messageTemplateService.FormatStatementTextMessage(template, summaryData);
                string fullMessage = _messageTemplateService.AppendWhatsAppSignature(message);

                bool canOpenDirectWhatsApp = !string.IsNullOrWhiteSpace(_customer.Phone) && fullMessage.Length <= 3500;
                if (canOpenDirectWhatsApp)
                {
                    await OpenWhatsAppAsync(_customer.Phone, message);
                    return;
                }

                await Share.Default.RequestAsync(new ShareTextRequest
                {
                    Title = AccountTypeLabels.StatementTitle(_customer.AccountType),
                    Text = fullMessage
                });
            }, nameof(OnSendTextStatementTapped), this, "تعذّر تجهيز أو إرسال ملخص كشف الحساب النصي.");
        }
        finally
        {
            SendTextStatementButton.Opacity = 1;
            _isSendingTextStatement = false;
        }
    }

    private async Task<StatementPdfData> BuildStatementTextDataAsync()
    {
        Store? store = await Task.Run(() => _storeService.GetStoreAsync());
        List<TransactionItem> transactions = await Task.Run(() =>
            _transactionService.GetCustomerStatementForExportAsync(BuildCurrentQuery(1)));

        decimal totalInvoices = transactions.Where(t => t.Type == TransactionType.Invoice).Sum(t => t.Amount);
        decimal totalPayments = _unpaidOnly
            ? transactions.Where(t => t.Type == TransactionType.Invoice).Sum(t => t.SettledAmount)
            : transactions.Where(t => t.Type == TransactionType.PaymentBond).Sum(t => t.Amount);

        return new StatementPdfData
        {
            StoreName = string.IsNullOrWhiteSpace(store?.StoreName) ? "أمان الديون" : store.StoreName,
            StorePhone = store?.StorePhone ?? string.Empty,
            CustomerName = _customer!.Name,
            CustomerPhone = _customer.Phone ?? string.Empty,
            AccountType = _customer.AccountType,
            PeriodFromText = (FromDatePicker.Date ?? DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            PeriodToText = (ToDatePicker.Date ?? DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            IsUnpaidOnly = _unpaidOnly,
            GeneratedAt = DateTime.Now,
            Transactions = transactions,
            TotalInvoices = totalInvoices,
            TotalPayments = totalPayments,
            NetBalance = totalInvoices - totalPayments
        };
    }

    private async Task<StatementPdfData> BuildStatementPdfDataAsync()
    {
        Store? store = await Task.Run(() => _storeService.GetStoreAsync());
        List<TransactionItem> transactions = await Task.Run(() =>
            _transactionService.GetCustomerStatementForExportAsync(BuildCurrentQuery(1)));
        Dictionary<string, string> detailedSummaries = await Task.Run(() =>
            _invoiceService.GetDetailedItemsSummaryByCustomerAsync(_customer!.Id));
        byte[]? logoBytes = await TryLoadLogoBytesAsync();

        decimal totalInvoices = transactions.Where(t => t.Type == TransactionType.Invoice).Sum(t => t.Amount);
        // في وضع «الفواتير غير المسددة فقط» لا توجد صفوف سندات، لذا نحسب إجمالي المسدّد جزئيًا من SettledAmount للفواتير الظاهرة.
        decimal totalPayments = _unpaidOnly
            ? transactions.Where(t => t.Type == TransactionType.Invoice).Sum(t => t.SettledAmount)
            : transactions.Where(t => t.Type == TransactionType.PaymentBond).Sum(t => t.Amount);

        return new StatementPdfData
        {
            StoreName = string.IsNullOrWhiteSpace(store?.StoreName) ? "أمان الديون" : store.StoreName,
            StorePhone = store?.StorePhone ?? string.Empty,
            CustomerName = _customer!.Name,
            CustomerPhone = _customer.Phone ?? string.Empty,
            AccountType = _customer.AccountType,
            PeriodFromText = (FromDatePicker.Date ?? DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            PeriodToText = (ToDatePicker.Date ?? DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            IsUnpaidOnly = _unpaidOnly,
            GeneratedAt = DateTime.Now,
            Transactions = transactions,
            TotalInvoices = totalInvoices,
            TotalPayments = totalPayments,
            NetBalance = totalInvoices - totalPayments,
            LogoBytes = logoBytes,
            DetailedInvoiceSummaries = detailedSummaries
        };
    }

    private async Task<List<StatementPdfPart>> BuildStatementPdfPartsAsync(StatementPdfData pdfData, string safeCustomerName)
    {
        string? cairoRegular = await TryLoadAssetBase64Async("Cairo-Regular.ttf");
        string? cairoBold = await TryLoadAssetBase64Async("Cairo-Bold.ttf");

        return await Task.Run(() =>
            _statementPdfService.BuildStatementParts(pdfData, safeCustomerName, cairoRegular, cairoBold));
    }

    private async Task GenerateStatementPdfFilesAsync(List<StatementPdfPart> parts, CancellationToken cancellationToken)
    {
        int totalFiles = parts.Count;
        for (int i = 0; i < totalFiles; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            StatementPdfPart part = parts[i];
            string progressText = totalFiles > 1
                ? $"جاري إنشاء الملف {i + 1} من {totalFiles}..."
                : "جاري إنشاء ملف كشف الحساب PDF...";
            UpdateStatementLoadingStatus(progressText);
            await Task.Delay(LoadingRenderDelayMs, cancellationToken);

            string cachePath = System.IO.Path.Combine(FileSystem.CacheDirectory, part.SuggestedFileName);
            await PlatformPdfExporter.ExportHtmlBatchesToPdfAsync(
                part.HtmlBatches,
                part.FullHtml,
                cachePath,
                onBatchProgress: null,
                cancellationToken: cancellationToken);

            _generatedStatementFiles.Add(new GeneratedStatementFile(
                part.DisplayTitle,
                part.Subtitle,
                part.SuggestedFileName,
                cachePath));
        }
    }

    private async Task PresentGeneratedStatementFilesAsync(int totalTransactions)
    {
        if (_generatedStatementFiles.Count == 1)
        {
            _lastGeneratedPdfPath = _generatedStatementFiles[0].CacheFilePath;
            StatementPdfReadyControl pdfOverlay = EnsurePdfReadyOverlay();
            pdfOverlay.Load(_customer!.Name);
            pdfOverlay.IsVisible = true;
            await OpenGeneratedPdfAsync();
            return;
        }

        RenderMultiPartPdfOverlay(totalTransactions);
    }

    private void RenderMultiPartPdfOverlay(int totalTransactions)
    {
        MultiPartPdfFilesList.Children.Clear();
        int count = _generatedStatementFiles.Count;
        MultiPartPdfSummaryLabel.Text = $"تم تقسيم الكشف إلى {count} ملفات ({totalTransactions} حركة) — اضغط على الملف للعرض";

        for (int i = 0; i < count; i++)
        {
            if (i > 0)
            {
                MultiPartPdfFilesList.Children.Add(new BoxView
                {
                    HeightRequest = 1,
                    Color = GetColorResource("LightOutlineVariant")
                });
            }

            MultiPartPdfFilesList.Children.Add(CreateStatementFileRow(_generatedStatementFiles[i]));
        }

        MultiPartPdfOverlay.IsVisible = true;
    }

    private Grid CreateStatementFileRow(GeneratedStatementFile file)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 8,
            Padding = new Thickness(12, 9)
        };

        var infoStack = new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center };
        infoStack.Children.Add(new Label
        {
            Text = file.DisplayTitle,
            FontFamily = "CairoBold",
            FontSize = 13.5,
            TextColor = GetColorResource("BrandNavy")
        });
        infoStack.Children.Add(new Label
        {
            Text = file.Subtitle,
            FontFamily = "CairoRegular",
            FontSize = 11,
            TextColor = GetColorResource("LightOnSurfaceVariant")
        });

        var openTap = new TapGestureRecognizer();
        openTap.Tapped += async (_, _) => await SafeUiHelper.RunSafeAsync(
            () => OpenSpecificStatementPdfAsync(file.CacheFilePath, file.DisplayTitle),
            nameof(OpenSpecificStatementPdfAsync));
        infoStack.GestureRecognizers.Add(openTap);

        Border downloadBtn = CreatePartIconButton(
            "Icon_Download",
            GetColorResource("SuccessGreenContainer"),
            GetColorResource("SuccessGreenOnContainer"),
            () => DownloadStatementPartAsync(file));

        Border shareBtn = CreatePartIconButton(
            "Icon_Share",
            GetColorResource("LightSurfaceContainer"),
            GetColorResource("BrandNavy"),
            () => ShareSpecificStatementPdfAsync(file.CacheFilePath, file.DisplayTitle));

        row.Add(infoStack, 0, 0);
        row.Add(downloadBtn, 1, 0);
        row.Add(shareBtn, 2, 0);
        return row;
    }

    private static Border CreatePartIconButton(string iconKey, Color bgColor, Color iconColor, Func<Task> onTap)
    {
        var button = new Border
        {
            WidthRequest = 34,
            HeightRequest = 34,
            BackgroundColor = bgColor,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 9 },
            Padding = new Thickness(7),
            VerticalOptions = LayoutOptions.Center,
            Content = new Microsoft.Maui.Controls.Shapes.Path
            {
                Data = IconGeometryHelper.GetGeometry(iconKey),
                Fill = iconColor,
                WidthRequest = 18,
                HeightRequest = 18,
                Aspect = Stretch.Uniform,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center
            }
        };

        bool isBusy = false;
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            if (isBusy) return;
            isBusy = true;
            try
            {
                await SafeUiHelper.RunSafeAsync(onTap, nameof(CreatePartIconButton));
            }
            finally
            {
                isBusy = false;
            }
        };
        button.GestureRecognizers.Add(tap);
        return button;
    }

    private async Task DownloadStatementPartAsync(GeneratedStatementFile file)
    {
        try
        {
            string savedLocation = await PlatformPdfExporter.SavePdfToDownloadsAsync(file.CacheFilePath, file.SuggestedFileName);
            await DisplayAlertAsync("تم التنزيل بنجاح", $"تم حفظ الملف في مجلد التنزيلات:\n{savedLocation}", "حسناً");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر تنزيل جزء كشف الحساب: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر حفظ الملف مباشرة. يمكنك استخدام زر «مشاركة» لحفظه في جهازك.", "حسناً");
        }
    }

    private async Task OpenSpecificStatementPdfAsync(string filePath, string title)
    {
        if (!File.Exists(filePath))
        {
            await DisplayAlertAsync("تنبيه", "الملف غير متوفر، يرجى إعادة التصدير.", "حسناً");
            return;
        }

        try
        {
            await Launcher.Default.OpenAsync(new OpenFileRequest
            {
                Title = title,
                File = new ReadOnlyFile(filePath)
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر فتح ملف كشف الحساب: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "لم يُعثر على تطبيق لفتح ملفات PDF على هذا الجهاز.", "حسناً");
        }
    }

    private async Task ShareSpecificStatementPdfAsync(string filePath, string title)
    {
        if (!File.Exists(filePath))
        {
            await DisplayAlertAsync("تنبيه", "الملف غير متوفر، يرجى إعادة التصدير.", "حسناً");
            return;
        }

        try
        {
            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = title,
                File = new ShareFile(filePath)
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر مشاركة ملف كشف الحساب: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر فتح نافذة المشاركة على هذا الجهاز.", "حسناً");
        }
    }

    private async void OnDownloadAllStatementPartsTapped(object? sender, TappedEventArgs e)
    {
        if (_isDownloadingAllParts || _generatedStatementFiles.Count == 0)
        {
            return;
        }

        _isDownloadingAllParts = true;
        DownloadAllStatementPartsButton.Opacity = BusyButtonOpacity;

        try
        {
            var filesToSave = _generatedStatementFiles
                .Select(f => (f.CacheFilePath, f.SuggestedFileName))
                .ToList();

            int savedCount = await PlatformPdfExporter.SavePdfsToChosenFolderAsync(filesToSave);
            if (savedCount > 0)
            {
                await DisplayAlertAsync("تم التنزيل بنجاح", $"تم حفظ {savedCount} ملفات داخل المجلد الذي اخترته بنجاح.", "حسناً");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر تنزيل جميع أجزاء كشف الحساب: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر حفظ الملفات في المجلد المختار. يرجى المحاولة مرة أخرى.", "حسناً");
        }
        finally
        {
            DownloadAllStatementPartsButton.Opacity = 1;
            _isDownloadingAllParts = false;
        }
    }

    private void OnMultiPartOverlayDismissed(object? sender, TappedEventArgs e)
    {
        MultiPartPdfOverlay.IsVisible = false;
        DeleteGeneratedPdfFile();
    }

    private void SetStatementLoadingVisible(bool isVisible, string? statusMessage = null)
    {
        ExportPdfButton.Opacity = isVisible ? BusyButtonOpacity : 1;
        StatementLoadingIndicator.IsRunning = isVisible;
        StatementLoadingOverlay.IsVisible = isVisible;
        if (!string.IsNullOrWhiteSpace(statusMessage))
        {
            StatementLoadingStatusLabel.Text = statusMessage;
        }
    }

    private void UpdateStatementLoadingStatus(string statusMessage)
    {
        MainThread.BeginInvokeOnMainThread(() => StatementLoadingStatusLabel.Text = statusMessage);
    }

    /// <summary>
    /// يشارك ملف الـ PDF المُصدّر مباشرة عبر نافذة المشاركة (واتساب أو غيره).
    /// </summary>
    private async void OnPdfShareRequested(object? sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(_lastGeneratedPdfPath) || !File.Exists(_lastGeneratedPdfPath))
        {
            await DisplayAlertAsync("تنبيه", "ملف كشف الحساب غير متوفر حاليًا. يرجى التصدير مرة أخرى.", "حسناً");
            return;
        }

        try
        {
            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = $"إرسال كشف حساب {_customer?.Name}",
                File = new ShareFile(_lastGeneratedPdfPath)
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"فشل مشاركة ملف PDF: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر فتح نافذة المشاركة على هذا الجهاز.", "حسناً");
        }
    }

    /// <summary>
    /// يعيد فتح ملف الـ PDF المُصدّر في العارض الافتراضي للجهاز.
    /// </summary>
    private async void OnPdfViewRequested(object? sender, EventArgs e)
    {
        await OpenGeneratedPdfAsync();
    }

    /// <summary>
    /// يُغلق كنترول المشاركة عند الضغط خارجه ويحذف ملف الـ PDF المؤقت فورًا كما طُلب.
    /// </summary>
    private void OnPdfOverlayDismissed(object? sender, EventArgs e)
    {
        if (_pdfReadyOverlay is not null)
        {
            _pdfReadyOverlay.IsVisible = false;
        }
        DeleteGeneratedPdfFile();
    }

    private async Task OpenGeneratedPdfAsync()
    {
        if (string.IsNullOrEmpty(_lastGeneratedPdfPath) || !File.Exists(_lastGeneratedPdfPath))
        {
            return;
        }

        try
        {
            await Launcher.Default.OpenAsync(new OpenFileRequest
            {
                Title = $"كشف حساب {_customer?.Name}",
                File = new ReadOnlyFile(_lastGeneratedPdfPath)
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر فتح عارض PDF: {ex.Message}");
        }
    }

    private static async Task<string?> TryLoadAssetBase64Async(string assetFileName)
    {
        try
        {
            await using Stream stream = await FileSystem.OpenAppPackageFileAsync(assetFileName);
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            return Convert.ToBase64String(memory.ToArray());
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر قراءة ملف المورد {assetFileName}: {ex.Message}");
            return null;
        }
    }

    private static async Task<byte[]?> TryLoadLogoBytesAsync()
    {
        try
        {
            await using Stream logoStream = await FileSystem.OpenAppPackageFileAsync("app_logo_pdf.png");
            using var memory = new MemoryStream();
            await logoStream.CopyToAsync(memory);
            return memory.ToArray();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر قراءة شعار PDF: {ex.Message}");
            return null;
        }
    }

    private void DeleteGeneratedPdfFile()
    {
        foreach (GeneratedStatementFile file in _generatedStatementFiles)
        {
            TryDeleteTempFileQuietly(file.CacheFilePath);
        }

        _generatedStatementFiles.Clear();
        MultiPartPdfFilesList.Children.Clear();
        TryDeleteTempFileQuietly(_lastGeneratedPdfPath);
        _lastGeneratedPdfPath = null;
    }

    private static void CleanupOrphanStatementCacheFiles()
    {
        try
        {
            foreach (string path in Directory.GetFiles(FileSystem.CacheDirectory, "كشف_حساب_*.pdf"))
            {
                TryDeleteTempFileQuietly(path);
            }
        }
        catch (IOException ex)
        {
            Debug.WriteLine($"تعذّر تنظيف ملفات كشف الحساب المؤقتة: {ex.Message}");
        }
    }

    private static void TryDeleteTempFileQuietly(string? filePath)
    {
        if (string.IsNullOrEmpty(filePath))
        {
            return;
        }

        try
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
        catch (IOException ex)
        {
            Debug.WriteLine($"تعذّر حذف ملف PDF المؤقت: {ex.Message}");
        }
    }

    private static string SanitizeFileName(string name)
    {
        char[] extraInvalid = [':', '?', '*', '"', '<', '>', '|', '\\', '/', '#', '%'];
        char[] invalid = System.IO.Path.GetInvalidFileNameChars();
        string cleaned = new string(name.Select(ch => invalid.Contains(ch) || extraInvalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        if (string.IsNullOrEmpty(cleaned))
        {
            return "customer";
        }

        string safe = cleaned.Replace(' ', '_');
        return safe.Length > MaxFileNameCustomerLength ? safe[..MaxFileNameCustomerLength] : safe;
    }

    /// <summary>
    /// يعترض زر الرجوع في الجوال ليغلق أي كنترول منبثق مفتوح أولاً (ويحذف ملفات PDF المؤقتة).
    /// </summary>
    protected override bool OnBackButtonPressed()
    {
        if (_isExportingPdf)
        {
            return true;
        }

        if (MultiPartPdfOverlay.IsVisible)
        {
            MultiPartPdfOverlay.IsVisible = false;
            DeleteGeneratedPdfFile();
            return true;
        }

        if (_pdfReadyOverlay is { IsVisible: true })
        {
            _pdfReadyOverlay.IsVisible = false;
            DeleteGeneratedPdfFile();
            return true;
        }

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

        DeleteGeneratedPdfFile();
        return base.OnBackButtonPressed();
    }

    private async void OnBackTapped(object? sender, TappedEventArgs e)
    {
        if (_isNavigatingBack)
        {
            return;
        }

        _isNavigatingBack = true;
        try
        {
            DeleteGeneratedPdfFile();
            if (Navigation.NavigationStack.Count > 1)
            {
                await Navigation.PopAsync(false);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر الرجوع من شاشة كشف الحساب: {ex.Message}");
        }
        finally
        {
            _isNavigatingBack = false;
        }
    }

    private static Color GetColorResource(string key)
    {
        if (Application.Current?.Resources.TryGetValue(key, out object? value) == true && value is Color color)
        {
            return color;
        }

        return Colors.Black;
    }
}
