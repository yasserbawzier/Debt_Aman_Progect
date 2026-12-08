using System.Collections.ObjectModel;
using System.Diagnostics;
using Debt_Aman_Project.Controls;
using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
using DebtAman.Logic.Constants;
using DebtAman.Logic.Models;
using DebtAman.Logic.Services;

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
    private string? _lastGeneratedPdfPath;
    private const double BusyButtonOpacity = 0.65;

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
    /// يصفّر القائمة ويحمّل عداد الحركات وأول دفعة حسب الفلتر الحالي (تاريخ أو فواتير غير مسددة).
    /// </summary>
    private async Task ReloadTransactionsAsync()
    {
        if (_customer is null)
        {
            return;
        }

        _currentPage = PagingConstants.FirstPageNumber;
        _hasMoreItems = true;
        _displayedTransactions.Clear();

        int count = await _transactionService.GetTotalCountAsync(BuildCurrentQuery(1));
        TransactionsCountLabel.Text = $"{count} حركات";

        await LoadNextPageAsync();
    }

    private async Task LoadNextPageAsync()
    {
        if (_customer is null || _isLoading || !_hasMoreItems)
        {
            return;
        }

        _isLoading = true;
        try
        {
            List<TransactionItem> batch = await _transactionService.GetPagedAsync(BuildCurrentQuery(_currentPage));
            foreach (TransactionItem item in batch)
            {
                _displayedTransactions.Add(item);
            }

            _hasMoreItems = batch.Count == PagingConstants.DefaultPageSize;
            _currentPage++;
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
        string storeName = await _storeService.GetStoreNameOrDefaultAsync();
        string message = _messageTemplateService.FormatInvoiceMessage(
            MessageTemplateStore.GetInvoiceTemplate(),
            invoice,
            InvoiceDetailsOverlay.CurrentItems,
            storeName);
        await OpenWhatsAppAsync(invoice.CustomerPhone, message);
    }

    private async void OnInvoiceDetailsSmsClicked(object? sender, TransactionItem invoice)
    {
        string storeName = await _storeService.GetStoreNameOrDefaultAsync();
        string message = _messageTemplateService.FormatInvoiceMessage(
            MessageTemplateStore.GetInvoiceTemplate(),
            invoice,
            InvoiceDetailsOverlay.CurrentItems,
            storeName);
        await OpenSmsAsync(invoice.CustomerPhone, message);
    }

    private async void OnInvoiceDetailsDeleteClicked(object? sender, TransactionItem invoice)
    {
        bool confirmed = await DisplayAlertAsync("تأكيد الحذف", $"هل أنت متأكد من حذف الفاتورة #INV-{invoice.Number}؟", "حذف", "إلغاء");
        if (!confirmed) return;

        try
        {
            await _invoiceService.SoftDeleteAsync(invoice.Id);
            InvoiceDetailsOverlay.IsVisible = false;
            await RefreshStatementAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر حذف الفاتورة.", "حسناً");
        }
    }

    private async void OnBondDetailsWhatsAppClicked(object? sender, TransactionItem bond)
    {
        string storeName = await _storeService.GetStoreNameOrDefaultAsync();
        string message = _messageTemplateService.FormatReceiptMessage(
            MessageTemplateStore.GetReceiptTemplate(),
            bond,
            storeName);
        await OpenWhatsAppAsync(bond.CustomerPhone, message);
    }

    private async void OnBondDetailsSmsClicked(object? sender, TransactionItem bond)
    {
        string storeName = await _storeService.GetStoreNameOrDefaultAsync();
        string message = _messageTemplateService.FormatReceiptMessage(
            MessageTemplateStore.GetReceiptTemplate(),
            bond,
            storeName);
        await OpenSmsAsync(bond.CustomerPhone, message);
    }

    private async void OnBondDetailsDeleteClicked(object? sender, TransactionItem bond)
    {
        bool confirmed = await DisplayAlertAsync("تأكيد الحذف", $"هل أنت متأكد من حذف سند القبض #RC-{bond.Number}؟", "حذف", "إلغاء");
        if (!confirmed) return;

        try
        {
            await _paymentBondService.SoftDeleteAsync(bond.Id);
            PaymentBondDetailsOverlay.IsVisible = false;
            await RefreshStatementAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر حذف سند القبض.", "حسناً");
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
    /// يولّد ملف كشف الحساب PDF مطابقًا للفلتر الحالي، يعرض كنترول المشاركة ويفتح الـ PDF مباشرة.
    /// </summary>
    private async void OnExportPdfTapped(object? sender, TappedEventArgs e)
    {
        if (_customer is null || _isExportingPdf)
        {
            return;
        }

        _isExportingPdf = true;
        ExportPdfButton.Opacity = BusyButtonOpacity;

        try
        {
            // ننظّف أي ملف PDF مؤقت سابق قبل إنشاء الجديد.
            DeleteGeneratedPdfFile();

            // نقرأ خط Cairo وشعار التطبيق لتضمينهما داخل مستند PDF بدقة عالية أوفلاين.
            string? cairoRegularBase64 = await TryLoadAssetBase64Async("Cairo-Regular.ttf");
            string? cairoBoldBase64 = await TryLoadAssetBase64Async("Cairo-Bold.ttf");
            byte[]? logoBytes = await TryLoadLogoBytesAsync();

            // نجلب بيانات المتجر وجميع حركات العميل وملخص منتجات الفواتير التفصيلية في استعلامات سريعة.
            Store? store = await _storeService.GetStoreAsync();
            List<TransactionItem> transactions = await _transactionService.GetCustomerStatementForExportAsync(BuildCurrentQuery(1));
            Dictionary<string, string> detailedSummaries = await _invoiceService.GetDetailedItemsSummaryByCustomerAsync(_customer.Id);

            decimal totalInvoices = transactions.Where(t => t.Type == TransactionType.Invoice).Sum(t => t.Amount);
            decimal totalPayments = transactions.Where(t => t.Type == TransactionType.PaymentBond).Sum(t => t.Amount);

            var pdfData = new StatementPdfData
            {
                StoreName = string.IsNullOrWhiteSpace(store?.StoreName) ? "أمان الديون" : store.StoreName,
                StorePhone = store?.StorePhone ?? string.Empty,
                CustomerName = _customer.Name,
                CustomerPhone = _customer.Phone ?? string.Empty,
                PeriodFromText = (FromDatePicker.Date ?? DateTime.Today).ToString("yyyy-MM-dd"),
                PeriodToText = (ToDatePicker.Date ?? DateTime.Today).ToString("yyyy-MM-dd"),
                IsUnpaidOnly = _unpaidOnly,
                GeneratedAt = DateTime.Now,
                Transactions = transactions,
                TotalInvoices = totalInvoices,
                TotalPayments = totalPayments,
                NetBalance = totalInvoices - totalPayments,
                LogoBytes = logoBytes,
                DetailedInvoiceSummaries = detailedSummaries
            };

            string safeCustomerName = SanitizeFileName(_customer.Name);
            string pdfPath = Path.Combine(FileSystem.CacheDirectory, $"كشف_حساب_{safeCustomerName}_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");

            // نبني HTML في طبقة المنطق ثم نحوله لملف PDF أصلي على أندرويد أو ويندوز.
            string html = _statementPdfService.BuildStatementHtml(pdfData, cairoRegularBase64, cairoBoldBase64);
            await PlatformPdfExporter.ExportHtmlToPdfAsync(html, pdfPath);
            _lastGeneratedPdfPath = pdfPath;

            // نجهّز كنترول المشاركة ليجده التاجر أمامه فور العودة من عارض الـ PDF، ثم نفتح الـ PDF مباشرة.
            PdfReadyOverlay.Load(_customer.Name);
            PdfReadyOverlay.IsVisible = true;
            await OpenGeneratedPdfAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"فشل تصدير كشف الحساب PDF: {ex}");
            await DisplayAlertAsync("تنبيه", "تعذّر إنشاء ملف كشف الحساب PDF. يرجى المحاولة مرة أخرى.", "حسناً");
        }
        finally
        {
            ExportPdfButton.Opacity = 1;
            _isExportingPdf = false;
        }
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
        if (string.IsNullOrEmpty(_lastGeneratedPdfPath))
        {
            return;
        }

        try
        {
            if (File.Exists(_lastGeneratedPdfPath))
            {
                File.Delete(_lastGeneratedPdfPath);
            }
        }
        catch (IOException ex)
        {
            Debug.WriteLine($"تعذّر حذف ملف PDF المؤقت: {ex.Message}");
        }
        finally
        {
            _lastGeneratedPdfPath = null;
        }
    }

    private static string SanitizeFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return string.IsNullOrEmpty(cleaned) ? "customer" : cleaned.Replace(' ', '_');
    }

    /// <summary>
    /// يعترض زر الرجوع في الجوال ليغلق أي كنترول منبثق مفتوح أولاً (ويحذف PDF المؤقت إن أُغلق كنترول المشاركة).
    /// </summary>
    protected override bool OnBackButtonPressed()
    {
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
        DeleteGeneratedPdfFile();
        await Navigation.PopAsync(false);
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
