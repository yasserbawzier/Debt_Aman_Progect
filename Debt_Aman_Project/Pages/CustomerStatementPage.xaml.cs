using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Debt_Aman_Project.Controls;
using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
using DebtAman.Logic.Constants;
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
    private const string CurrencySuffix = "ر.ي";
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
    private bool _isInitializingDates;
    private bool _isExportingPdf;
    private bool _isDownloadingAllParts;
    private bool _isDeleting;
    private bool _isNavigatingBack;
    private int _reloadVersion;
    private string? _lastGeneratedPdfPath;
    private CancellationTokenSource? _pdfExportCts;
    private readonly List<GeneratedStatementFile> _generatedStatementFiles = new();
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
        StoreService storeService,
        MessageTemplateService messageTemplateService,
        StatementPdfService statementPdfService)
    {
        InitializeComponent();

        _transactionService = transactionService;
        _invoiceService = invoiceService;
        _paymentBondService = paymentBondService;
        _storeService = storeService;
        _messageTemplateService = messageTemplateService;
        _statementPdfService = statementPdfService;

        StatementCollectionView.ItemsSource = _displayedTransactions;
        InitializeStaticVisuals();
        CleanupOrphanStatementCacheFiles();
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
        CustomerSubtitleLabel.Text = $"{customer.Name} — سجل الحركات والرصيد";

        // نضبط نطاق التاريخ الافتراضي لشهر كامل من تاريخ اليوم للخلف (مثل 11-06 إلى 12-06) بدون تشغيل الحدث مرتين.
        _isInitializingDates = true;
        DateTime today = DateTime.Today;
        FromDatePicker.Date = today.AddMonths(-1);
        ToDatePicker.Date = today;
        _isInitializingDates = false;

        UpdateUnpaidButtonStyle();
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
        BalanceLabel.Text = $"{Math.Abs(balance):N0} {CurrencySuffix}";

        if (balance > 0m)
        {
            SetBannerStyle("ErrorRed", RedAccentColor, "Icon_CallMade", "عليه فلوس");
        }
        else if (balance < 0m)
        {
            SetBannerStyle("CreditBlue", BlueAccentColor, "Icon_CallReceived", "له فلوس");
        }
        else
        {
            SetBannerStyle("SuccessGreen", GreenAccentColor, "Icon_CheckCircle", "مسدّد بالكامل");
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
    /// يبني كائن الاستعلام حسب وضع الفلترة: إما كل الفواتير غير المسددة للعميل أو الحركات حسب التاريخ.
    /// </summary>
    private TransactionQuery BuildCurrentQuery(int pageNumber)
    {
        return new TransactionQuery
        {
            CustomerId = _customer!.Id,
            Filter = _unpaidOnly ? TransactionFilter.InvoicesOnly : TransactionFilter.All,
            UnpaidInvoicesOnly = _unpaidOnly,
            // عند اختيار «الفواتير غير المسددة» نعرض كل الفواتير غير المسددة للعميل بغض النظر عن التاريخ.
            FromDate = _unpaidOnly ? null : FromDatePicker.Date,
            ToDate = _unpaidOnly ? null : ToDatePicker.Date,
            PageNumber = pageNumber,
            PageSize = PagingConstants.DefaultPageSize
        };
    }

    private void UpdateUnpaidButtonStyle()
    {
        Color activeBg = GetColorResource("ErrorRed");
        Color inactiveBg = GetColorResource("LightSurfaceLowest");
        Color inactiveStroke = GetColorResource("LightOutlineVariant");
        Color inactiveText = GetColorResource("LightOnSurfaceVariant");

        UnpaidFilterButton.BackgroundColor = _unpaidOnly ? activeBg : inactiveBg;
        UnpaidFilterButton.Stroke = _unpaidOnly ? activeBg : inactiveStroke;
        UnpaidFilterLabel.TextColor = _unpaidOnly ? Colors.White : inactiveText;
        UnpaidFilterIconPath.Fill = _unpaidOnly ? Colors.White : inactiveText;
    }

    private void InitializeStaticVisuals()
    {
        BackIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ArrowForward");
        WalletIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Wallet");
        UnpaidFilterIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ListAlt");
        PdfIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Summarize");
    }

    private async void OnDateRangeChanged(object? sender, DateChangedEventArgs e)
    {
        if (_isInitializingDates || _customer is null)
        {
            return;
        }

        // عند تغيير التاريخ نلغي وضع «غير المسددة فقط» تلقائيًا لعرض حركات النطاق الزمني المحدد.
        if (_unpaidOnly)
        {
            _unpaidOnly = false;
            UpdateUnpaidButtonStyle();
        }

        await ReloadTransactionsAsync();
    }

    private async void OnUnpaidFilterTapped(object? sender, TappedEventArgs e)
    {
        _unpaidOnly = !_unpaidOnly;
        UpdateUnpaidButtonStyle();
        await ReloadTransactionsAsync();
    }

    private void OnTransactionCardBindingContextChanged(object? sender, EventArgs e)
    {
        if (sender is TransactionCardControl card && card.BindingContext is TransactionItem item)
        {
            card.Load(item);
        }
    }

    private async void OnRemainingItemsThresholdReached(object? sender, EventArgs e) => await LoadNextPageAsync();

    private async void OnTransactionCardClicked(object? sender, TransactionItem item)
    {
        if (item.Type == TransactionType.Invoice)
        {
            await OpenInvoiceDetailsAsync(item);
            return;
        }

        PaymentBondDetailsOverlay.IsVisible = true;
        PaymentBondDetailsOverlay.Load(item);
    }

    private async Task OpenInvoiceDetailsAsync(TransactionItem invoiceItem)
    {
        try
        {
            List<InvoiceItem>? items = null;
            if (invoiceItem.IsDetailed)
            {
                Invoice? fullInvoice = await _invoiceService.GetByIdWithItemsAsync(invoiceItem.Id);
                items = fullInvoice?.Items;
            }

            InvoiceDetailsOverlay.IsVisible = true;
            InvoiceDetailsOverlay.Load(invoiceItem, items);
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر تحميل تفاصيل الفاتورة.", "حسناً");
        }
    }

    private void OnInvoiceDetailsClosed(object? sender, EventArgs e) => InvoiceDetailsOverlay.IsVisible = false;

    private void OnBondDetailsClosed(object? sender, EventArgs e) => PaymentBondDetailsOverlay.IsVisible = false;

    private async void OnInvoiceDetailsWhatsAppClicked(object? sender, TransactionItem invoice)
    {
        await SafeUiHelper.RunSafeAsync(async () =>
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatInvoiceMessage(
                MessageTemplateStore.GetInvoiceTemplate(),
                invoice,
                InvoiceDetailsOverlay.CurrentItems,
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
                MessageTemplateStore.GetInvoiceTemplate(),
                invoice,
                InvoiceDetailsOverlay.CurrentItems,
                storeName);
            await OpenSmsAsync(invoice.CustomerPhone, message);
        }, nameof(OnInvoiceDetailsSmsClicked), this, "تعذّر تجهيز الرسالة القصيرة.");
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
            InvoiceDetailsOverlay.IsVisible = false;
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
                MessageTemplateStore.GetReceiptTemplate(),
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
                MessageTemplateStore.GetReceiptTemplate(),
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
            bool confirmed = await DisplayAlertAsync("تأكيد الحذف", $"هل أنت متأكد من حذف سند القبض #RC-{bond.Number}؟", "حذف", "إلغاء");
            if (!confirmed)
            {
                return;
            }

            await _paymentBondService.SoftDeleteAsync(bond.Id);
            PaymentBondDetailsOverlay.IsVisible = false;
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
            await DisplayAlertAsync("تنبيه", "لا يوجد رقم هاتف مسجل لهذا العميل.", "حسناً");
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
            await DisplayAlertAsync("تنبيه", "لا يوجد رقم هاتف مسجل لهذا العميل.", "حسناً");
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

        SetStatementLoadingVisible(true, "يرجى الانتظار قليلاً، جاري جلب حركات العميل...");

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

    private async Task<StatementPdfData> BuildStatementPdfDataAsync()
    {
        Store? store = await Task.Run(() => _storeService.GetStoreAsync());
        List<TransactionItem> transactions = await Task.Run(() =>
            _transactionService.GetCustomerStatementForExportAsync(BuildCurrentQuery(1)));
        Dictionary<string, string> detailedSummaries = await Task.Run(() =>
            _invoiceService.GetDetailedItemsSummaryByCustomerAsync(_customer!.Id));
        byte[]? logoBytes = await TryLoadLogoBytesAsync();

        decimal totalInvoices = transactions.Where(t => t.Type == TransactionType.Invoice).Sum(t => t.Amount);
        decimal totalPayments = transactions.Where(t => t.Type == TransactionType.PaymentBond).Sum(t => t.Amount);

        return new StatementPdfData
        {
            StoreName = string.IsNullOrWhiteSpace(store?.StoreName) ? "أمان الديون" : store.StoreName,
            StorePhone = store?.StorePhone ?? string.Empty,
            CustomerName = _customer!.Name,
            CustomerPhone = _customer.Phone ?? string.Empty,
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
            PdfReadyOverlay.Load(_customer!.Name);
            PdfReadyOverlay.IsVisible = true;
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
        PdfReadyOverlay.IsVisible = false;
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

        if (PdfReadyOverlay.IsVisible)
        {
            PdfReadyOverlay.IsVisible = false;
            DeleteGeneratedPdfFile();
            return true;
        }

        if (InvoiceDetailsOverlay.IsVisible)
        {
            InvoiceDetailsOverlay.IsVisible = false;
            return true;
        }

        if (PaymentBondDetailsOverlay.IsVisible)
        {
            PaymentBondDetailsOverlay.IsVisible = false;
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
