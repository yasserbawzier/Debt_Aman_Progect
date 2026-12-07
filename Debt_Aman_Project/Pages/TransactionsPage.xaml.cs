using System.Collections.ObjectModel;
using Debt_Aman_Project.Controls;
using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
using DebtAman.Logic.Constants;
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
    private const string SearchPlaceholder = "ابحث باستخدام رقم العميل أو اسم العميل...";
    private const string YemenCountryCode = "967";
    private const int YemenLocalPhoneLength = 9;

    // خدمات طبقة المنطق المحقونة عبر الـ Constructor.
    private readonly TransactionService _transactionService;
    private readonly InvoiceService _invoiceService;
    private readonly PaymentBondService _paymentBondService;
    private readonly StoreService _storeService;
    private readonly MessageTemplateService _messageTemplateService;
    private readonly AppStartupService _appStartupService;

    // قائمة الحركات المعروضة حاليًا في الشاشة (تُضاف إليها كل دفعة جديدة 20 بـ 20).
    private readonly ObservableCollection<TransactionItem> _displayedTransactions = new();

    // حالة التصفح والبحث الحالية.
    private int _currentPage = PagingConstants.FirstPageNumber;
    private string _currentSearchQuery = string.Empty;
    private bool _isLoading;
    private bool _hasMoreItems = true;
    private bool _isDatabaseReady;

    /// <summary>
    /// يهيئ صفحة الحركات ويستقبل خدمات طبقة المنطق عبر Dependency Injection.
    /// </summary>
    public TransactionsPage(
        TransactionService transactionService,
        InvoiceService invoiceService,
        PaymentBondService paymentBondService,
        StoreService storeService,
        MessageTemplateService messageTemplateService,
        AppStartupService appStartupService)
    {
        InitializeComponent();

        _transactionService = transactionService;
        _invoiceService = invoiceService;
        _paymentBondService = paymentBondService;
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

        ClientsTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Group");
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
        try
        {
            if (!_isDatabaseReady)
            {
                await _appStartupService.InitializeAppAsync();
                _isDatabaseReady = true;
            }

            await RefreshHeaderCountAsync();
            await ReloadTransactionsAsync();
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
        int totalCount = await _transactionService.GetTotalCountAsync(TransactionFilter.All, _currentSearchQuery);
        HeaderControl.Load(PageTitle, $"{totalCount} حركات مسجلة");
    }

    /// <summary>
    /// يصفّر القائمة ويعيد تحميل الدفعة الأولى (20 حركة) من قاعدة البيانات.
    /// </summary>
    private async Task ReloadTransactionsAsync()
    {
        _currentPage = PagingConstants.FirstPageNumber;
        _hasMoreItems = true;
        _displayedTransactions.Clear();

        await LoadNextPageAsync();
    }

    /// <summary>
    /// يحمّل الدفعة التالية (20 حركة) من قاعدة البيانات ويضيفها أسفل القائمة الحالية.
    /// </summary>
    private async Task LoadNextPageAsync()
    {
        if (_isLoading || !_hasMoreItems)
        {
            return;
        }

        _isLoading = true;
        try
        {
            var query = new TransactionQuery
            {
                Filter = TransactionFilter.All,
                SearchText = _currentSearchQuery,
                PageNumber = _currentPage,
                PageSize = PagingConstants.DefaultPageSize
            };

            List<TransactionItem> batch = await _transactionService.GetPagedAsync(query);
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
    private async void OnTransactionCardClicked(object? sender, TransactionItem item)
    {
        if (item.Type == TransactionType.Invoice)
        {
            await OpenInvoiceDetailsAsync(item);
            return;
        }

        // نفتح النافذة المنبثقة لتفاصيل سند القبض ونمرّر لها بيانات السند.
        PaymentBondDetailsOverlay.IsVisible = true;
        PaymentBondDetailsOverlay.Load(item);
    }

    /// <summary>
    /// يفتح نافذة تفاصيل الفاتورة ويجلب أصنافها من قاعدة البيانات إذا كانت فاتورة تفصيلية.
    /// </summary>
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
            await DisplayAlertAsync("تنبيه", "تعذّر تحميل تفاصيل الفاتورة. يرجى المحاولة مرة أخرى.", "حسناً");
        }
    }

    private void OnInvoiceDetailsClosed(object? sender, EventArgs e)
    {
        InvoiceDetailsOverlay.IsVisible = false;
    }

    /// <summary>
    /// يفتح واتساب برسالة تفاصيل الفاتورة (السريعة أو التفصيلية بأصنافها).
    /// </summary>
    private async void OnInvoiceDetailsWhatsAppClicked(object? sender, TransactionItem invoice)
    {
        if (string.IsNullOrWhiteSpace(invoice.CustomerPhone))
        {
            await DisplayAlertAsync("تنبيه", "لا يوجد رقم هاتف مسجل لهذا العميل.", "حسناً");
            return;
        }

        try
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatInvoiceMessage(
                MessageTemplateStore.GetInvoiceTemplate(),
                invoice,
                InvoiceDetailsOverlay.CurrentItems,
                storeName);
            string phone = FormatPhoneForWhatsApp(invoice.CustomerPhone);
            await Launcher.Default.OpenAsync($"https://wa.me/{phone}?text={Uri.EscapeDataString(message)}");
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
            await DisplayAlertAsync("تنبيه", "لا يوجد رقم هاتف مسجل لهذا العميل.", "حسناً");
            return;
        }

        try
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatInvoiceMessage(
                MessageTemplateStore.GetInvoiceTemplate(),
                invoice,
                InvoiceDetailsOverlay.CurrentItems,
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
        bool confirmed = await DisplayAlertAsync(
            "تأكيد الحذف",
            $"هل أنت متأكد من حذف الفاتورة #INV-{invoice.Number} بقيمة {invoice.Amount:N0} ر.ي؟",
            "حذف",
            "إلغاء");

        if (!confirmed)
        {
            return;
        }

        try
        {
            await _invoiceService.SoftDeleteAsync(invoice.Id);
            InvoiceDetailsOverlay.IsVisible = false;
            await RefreshHeaderCountAsync();
            await ReloadTransactionsAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر حذف الفاتورة. يرجى المحاولة مرة أخرى.", "حسناً");
        }
    }

    private void OnBondDetailsClosed(object? sender, EventArgs e)
    {
        PaymentBondDetailsOverlay.IsVisible = false;
    }

    /// <summary>
    /// يفتح واتساب برسالة إيصال سند القبض الجاهزة للعميل.
    /// </summary>
    private async void OnBondDetailsWhatsAppClicked(object? sender, TransactionItem bond)
    {
        if (string.IsNullOrWhiteSpace(bond.CustomerPhone))
        {
            await DisplayAlertAsync("تنبيه", "لا يوجد رقم هاتف مسجل لهذا العميل.", "حسناً");
            return;
        }

        try
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatReceiptMessage(
                MessageTemplateStore.GetReceiptTemplate(),
                bond,
                storeName);
            string phone = FormatPhoneForWhatsApp(bond.CustomerPhone);
            await Launcher.Default.OpenAsync($"https://wa.me/{phone}?text={Uri.EscapeDataString(message)}");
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
            await DisplayAlertAsync("تنبيه", "لا يوجد رقم هاتف مسجل لهذا العميل.", "حسناً");
            return;
        }

        try
        {
            string storeName = await _storeService.GetStoreNameOrDefaultAsync();
            string message = _messageTemplateService.FormatReceiptMessage(
                MessageTemplateStore.GetReceiptTemplate(),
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
        bool confirmed = await DisplayAlertAsync(
            "تأكيد الحذف",
            $"هل أنت متأكد من حذف سند القبض #RC-{bond.Number} بقيمة {bond.Amount:N0} ر.ي؟",
            "حذف",
            "إلغاء");

        if (!confirmed)
        {
            return;
        }

        try
        {
            await _paymentBondService.SoftDeleteAsync(bond.Id);
            PaymentBondDetailsOverlay.IsVisible = false;
            await RefreshHeaderCountAsync();
            await ReloadTransactionsAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر حذف سند القبض. يرجى المحاولة مرة أخرى.", "حسناً");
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
        await Shell.Current.GoToAsync("//ClientsPage");
    }

    /// <summary>
    /// يعترض زر الرجوع في الجوال ليغلق النافذة المفتوحة أولاً، أو يعود إلى شاشة العملاء الرئيسية بدل الخروج من التطبيق.
    /// </summary>
    protected override bool OnBackButtonPressed()
    {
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

        Dispatcher.Dispatch(async () => await Shell.Current.GoToAsync("//ClientsPage"));
        return true;
    }

    /// <summary>
    /// ينتقل إلى شاشة الإعدادات عند الضغط على تبويب «الإعدادات».
    /// </summary>
    private async void OnSettingsTabTapped(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync("//SettingsPage");
    }
}
