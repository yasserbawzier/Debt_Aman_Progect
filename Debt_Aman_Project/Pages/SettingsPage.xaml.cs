using System.Diagnostics;
using System.Globalization;
using Debt_Aman_Project.Controls;
using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Models;
using DebtAman.Logic.Services;
using Microsoft.Maui.Controls.Shapes;

namespace Debt_Aman_Project.Pages;

/// <summary>
/// شاشة الإعدادات؛ تعرض ملف المتجر، تغيير الرمز السري، النسخ الاحتياطي المحلي،
/// قوالب الرسائل المرسلة مع متغيرات قابلة للضغط، ومعلومات التطبيق.
/// </summary>
public partial class SettingsPage : ContentPage
{
    private const string PageTitle = "الإعدادات";
    private const string PageSubtitle = "ملف المتجر وإدارة البيانات";

    // رقم واتساب الدعم الفني والمبرمج بالصيغة الدولية (اليمن 967).
    private const string DeveloperWhatsAppPhone = "967736664065";

    private enum TemplateKind { Receipt, Invoice, Customer, Statement }

    private readonly StoreService _storeService;
    private readonly CloudSyncService _cloudSyncService;
    private readonly AppStartupService _appStartupService;
    private readonly CustomerService _customerService;
    private readonly AllDebtsReportPdfService _allDebtsReportPdfService;
    private TemplateKind _activeTemplate = TemplateKind.Receipt;
    private CustomerAccountType _activeTemplateAccountType = CustomerAccountType.Customer;
    private bool _isCloudSyncing;
    private bool _isLocalBackingUp;
    private bool _isRefreshingSubscription;
    private bool _isExportingAllDebtsPdf;
    private bool _isDownloadingAllReports;
    private bool _isLoggingOut;
    private bool _isOpeningSupport;
    private bool _isOpeningPrivacy;
    private bool _isSyncingSuppliersSwitch;
    private CancellationTokenSource? _allDebtsExportCts;
    private string? _lastAllDebtsPdfPath;
    private readonly List<GeneratedReportFile> _generatedAllDebtsFiles = new();
    private const double BusyOpacity = 0.6;
    private const int LoadingRenderDelayMs = 90;

    private sealed record GeneratedReportFile(
        bool IsCreditSection,
        bool IsSupplierSection,
        string DisplayTitle,
        string Subtitle,
        string SuggestedFileName,
        string CacheFilePath);

    public SettingsPage(
        StoreService storeService,
        CloudSyncService cloudSyncService,
        AppStartupService appStartupService,
        CustomerService customerService,
        AllDebtsReportPdfService allDebtsReportPdfService)
    {
        InitializeComponent();

        _storeService = storeService;
        _cloudSyncService = cloudSyncService;
        _appStartupService = appStartupService;
        _customerService = customerService;
        _allDebtsReportPdfService = allDebtsReportPdfService;

        InitializeStaticVisuals();
        PopupLayoutHelper.AttachAdaptiveScrollHeight(TemplateEditorOverlay, TemplateEditorBodyScrollView, hasFooterButton: true);
        SelectTemplateAccountType(CustomerAccountType.Customer);
        CleanupOrphanReportCacheFiles();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadStoreInfoAsync();
    }

    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        base.OnNavigatedFrom(args);
        ClearGeneratedAllDebtsFiles();
    }

    /// <summary>
    /// يجلب بيانات المتجر المسجل ويعرض اسمه ورقمه وآخر تاريخ نسخة احتياطية وإصدار التطبيق.
    /// </summary>
    private async Task LoadStoreInfoAsync()
    {
        // نسمح برسم صفحة الإعدادات فورًا ثم نقرأ بيانات المتجر والاشتراك على خيط خلفي.
        await Task.Yield();

        try
        {
            await _appStartupService.InitializeAppAsync();

            Task<Store?> storeTask = Task.Run(() => _storeService.GetStoreAsync());
            Task<SubscriptionSummary?> subscriptionTask = Task.Run(() => _cloudSyncService.GetCurrentSubscriptionSummaryAsync());
            await Task.WhenAll(storeTask, subscriptionTask);

            Store? store = storeTask.Result;
            if (store is not null)
            {
                StoreNameLabel.Text = store.StoreName;
                StoreCodeLabel.Text = string.IsNullOrWhiteSpace(store.StorePhone) ? "#ST-1001" : store.StorePhone;
            }

            VersionLabel.Text = $"v{AppInfo.Current.VersionString}";
            LastBackupLabel.Text = BackupSyncPreferences.GetLastBackupDisplayDate();
            ApplySubscriptionSummaryToUi(subscriptionTask.Result);
            SyncSuppliersSwitchAndUi(AppFeaturePreferences.IsSuppliersEnabled);
            UpdateCurrencyButtonsStyle();
        }
        catch (Exception)
        {
            // نبقي القيم الافتراضية المعروضة إذا تعذّرت القراءة.
            VersionLabel.Text = "v1.0";
        }
    }

    /// <summary>
    /// يجلب بيانات الاشتراك الحالية من قاعدة البيانات المحلية ويعرضها في بطاقة الاشتراك.
    /// </summary>
    private async Task LoadSubscriptionInfoAsync()
    {
        SubscriptionSummary? summary = await _cloudSyncService.GetCurrentSubscriptionSummaryAsync();
        ApplySubscriptionSummaryToUi(summary);
    }

    /// <summary>
    /// يعرض ملخص الاشتراك في عناصر بطاقة الاشتراك مع تلوين شارة الحالة حسب الوضع الحالي.
    /// </summary>
    private void ApplySubscriptionSummaryToUi(SubscriptionSummary? summary)
    {
        if (summary is null)
        {
            SubscriptionPlanLabel.Text = "غير مسجل";
            SubscriptionStatusLabel.Text = "غير محدد";
            SubscriptionStartDateLabel.Text = "—";
            SubscriptionEndDateLabel.Text = "—";
            SubscriptionRemainingLabel.Text = "—";
            return;
        }

        SubscriptionPlanLabel.Text = summary.PlanDisplayName;
        SubscriptionStatusLabel.Text = summary.StatusBadgeText;
        SubscriptionStartDateLabel.Text = summary.StartDate;
        SubscriptionEndDateLabel.Text = summary.EndDateDisplay;
        SubscriptionEndDateLabel.FlowDirection = summary.IsLifetime ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        SubscriptionRemainingLabel.Text = summary.RemainingDaysText;

        Color badgeBg;
        Color badgeFg;
        Color remainingColor;

        if (!summary.IsActive || summary.IsExpired || summary.IsExpiringSoon)
        {
            badgeBg = GetColorResource("ErrorRedContainer");
            badgeFg = GetColorResource("ErrorRedOnContainer");
            remainingColor = GetColorResource("ErrorRed");
        }
        else if (summary.IsLifetime)
        {
            badgeBg = GetColorResource("CreditBlueContainer");
            badgeFg = GetColorResource("CreditBlueOnContainer");
            remainingColor = GetColorResource("CreditBlue");
        }
        else
        {
            badgeBg = GetColorResource("SuccessGreenContainer");
            badgeFg = GetColorResource("SuccessGreenOnContainer");
            remainingColor = GetColorResource("SuccessGreen");
        }

        SubscriptionIconBadge.BackgroundColor = badgeBg;
        SubscriptionIconPath.Fill = badgeFg;
        SubscriptionStatusBadge.BackgroundColor = badgeBg;
        SubscriptionStatusLabel.TextColor = badgeFg;
        SubscriptionRemainingLabel.TextColor = remainingColor;
    }

    /// <summary>
    /// يزامن حالة الاشتراك مباشرة من Google Sheets عند ضغط التاجر على زر التحديث.
    /// </summary>
    private async void OnRefreshSubscriptionTapped(object? sender, TappedEventArgs e)
    {
        if (_isRefreshingSubscription)
        {
            return;
        }

        _isRefreshingSubscription = true;
        SetActionBusy(RefreshSubscriptionButton, true, RefreshSubscriptionSpinner, RefreshSubscriptionIconPath);
        RefreshSubscriptionLabel.Text = "جاري تحديث الاشتراك...";

        try
        {
            await Task.Delay(LoadingRenderDelayMs);
            string deviceId = DeviceIdHelper.GetOrCreateDeviceId();
            SubscriptionSummary? updatedSummary = await _cloudSyncService.RefreshSubscriptionNowAsync(deviceId);

            // إذا رجع null فهذا يعني اكتشاف device_mismatch وتولّت App.xaml.cs إغلاق التطبيق.
            if (updatedSummary is null)
            {
                return;
            }

            ApplySubscriptionSummaryToUi(updatedSummary);
            await DisplayAlertAsync("تم التحديث", $"تم تحديث بيانات الاشتراك بنجاح ({updatedSummary.PlanDisplayName} — {updatedSummary.StatusBadgeText}).", "حسناً");
        }
        catch (InvalidOperationException ex)
        {
            await DisplayAlertAsync("تنبيه", ex.Message, "حسناً");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر تحديث حالة الاشتراك حاليًا. يرجى المحاولة لاحقًا.", "حسناً");
        }
        finally
        {
            RefreshSubscriptionLabel.Text = "تحديث حالة الاشتراك";
            SetActionBusy(RefreshSubscriptionButton, false, RefreshSubscriptionSpinner, RefreshSubscriptionIconPath);
            _isRefreshingSubscription = false;
        }
    }

    /// <summary>
    /// يبدّل القالب النشط ويعرض نصه المحفوظ ويبني أزرار المتغيرات الخاصة به.
    /// </summary>
    private void SelectTemplateTab(TemplateKind kind)
    {
        _activeTemplate = kind;
        UpdateTemplateTabsStyle(kind);

        (string title, string _, string _, string[] variables) = GetTemplateConfig(kind, _activeTemplateAccountType);
        string currentTemplate = GetStoredTemplate(kind, _activeTemplateAccountType);
        TemplateTitleLabel.Text = title;
        PopupTemplateTitleLabel.Text = title;
        TemplatePreviewLabel.Text = currentTemplate;
        TemplateEditor.Text = currentTemplate;
        BuildVariableChips(variables);
    }

    private static string GetStoredTemplate(TemplateKind kind, CustomerAccountType accountType)
    {
        return kind switch
        {
            TemplateKind.Invoice => MessageTemplateStore.GetInvoiceTemplate(accountType),
            TemplateKind.Customer => MessageTemplateStore.GetCustomerTemplate(accountType),
            TemplateKind.Statement => MessageTemplateStore.GetStatementTemplate(accountType),
            _ => MessageTemplateStore.GetReceiptTemplate(accountType)
        };
    }

    private void OnCustomersTemplateTypeTapped(object? sender, TappedEventArgs e)
    {
        if (_activeTemplateAccountType != CustomerAccountType.Customer)
        {
            SelectTemplateAccountType(CustomerAccountType.Customer);
        }
    }

    private void OnSuppliersTemplateTypeTapped(object? sender, TappedEventArgs e)
    {
        if (_activeTemplateAccountType != CustomerAccountType.Supplier)
        {
            SelectTemplateAccountType(CustomerAccountType.Supplier);
        }
    }

    private void SelectTemplateAccountType(CustomerAccountType accountType)
    {
        _activeTemplateAccountType = accountType;
        bool isSupplier = accountType == CustomerAccountType.Supplier;

        Color activeBg = GetColorResource("BrandNavy");
        Color inactiveText = GetColorResource("LightOnSurfaceVariant");

        TemplateCustomersButton.BackgroundColor = isSupplier ? Colors.Transparent : activeBg;
        TemplateCustomersLabel.TextColor = isSupplier ? inactiveText : Colors.White;
        TemplateCustomersLabel.FontFamily = isSupplier ? "CairoSemiBold" : "CairoBold";

        TemplateSuppliersButton.BackgroundColor = isSupplier ? activeBg : Colors.Transparent;
        TemplateSuppliersLabel.TextColor = isSupplier ? Colors.White : inactiveText;
        TemplateSuppliersLabel.FontFamily = isSupplier ? "CairoBold" : "CairoSemiBold";

        ReceiptTabLabel.Text = isSupplier ? "سند السداد" : "سند القبض";
        CustomerTabLabel.Text = isSupplier ? "تفاصيل المورد" : "تفاصيل العميل";

        SelectTemplateTab(_activeTemplate);
    }

    private void OnOpenTemplateEditorTapped(object? sender, TappedEventArgs e)
    {
        (string title, _, _, string[] variables) = GetTemplateConfig(_activeTemplate, _activeTemplateAccountType);
        PopupTemplateTitleLabel.Text = title;
        TemplateEditor.Text = GetStoredTemplate(_activeTemplate, _activeTemplateAccountType);
        BuildVariableChips(variables);
        TemplateEditorOverlay.IsVisible = true;
        KeyboardHelper.FocusWithKeyboard(TemplateEditor);
    }

    private void OnCloseTemplateEditorTapped(object? sender, TappedEventArgs e)
    {
        TemplateEditorOverlay.IsVisible = false;
        KeyboardHelper.HideKeyboard(TemplateEditor);
    }

    /// <summary>
    /// يبني أزرار المتغيرات القابلة للضغط؛ الضغط على أي متغير يدرجه مباشرة في نص القالب.
    /// </summary>
    private void BuildVariableChips(string[] variables)
    {
        VariableChipsContainer.Children.Clear();
        Color chipBg = GetColorResource("LightSurfaceContainer");
        Color chipStroke = GetColorResource("BrandTeal");
        Color chipText = GetColorResource("BrandNavy");

        foreach (string variable in variables)
        {
            var chip = new Border
            {
                BackgroundColor = chipBg,
                Stroke = chipStroke,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(10, 5),
                Margin = new Thickness(0, 0, 6, 6),
                Content = new Label
                {
                    Text = variable,
                    FontFamily = "CairoSemiBold",
                    FontSize = 11,
                    TextColor = chipText
                }
            };

            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => InsertVariableIntoEditor(variable);
            chip.GestureRecognizers.Add(tap);

            VariableChipsContainer.Children.Add(chip);
        }
    }

    /// <summary>
    /// يدرج المتغير المختار في موضع المؤشر داخل مربع نص القالب (أو في نهايته).
    /// </summary>
    private void InsertVariableIntoEditor(string variable)
    {
        string currentText = TemplateEditor.Text ?? string.Empty;
        int cursor = Math.Clamp(TemplateEditor.CursorPosition, 0, currentText.Length);

        string prefix = cursor > 0 && currentText[cursor - 1] != ' ' ? " " : string.Empty;
        string inserted = prefix + variable + " ";

        TemplateEditor.Text = currentText.Insert(cursor, inserted);
        TemplateEditor.CursorPosition = cursor + inserted.Length;
        TemplateEditor.Focus();
    }

    private (string Title, string Key, string DefaultText, string[] Variables) GetTemplateConfig(TemplateKind kind, CustomerAccountType accountType)
    {
        if (accountType == CustomerAccountType.Supplier)
        {
            return kind switch
            {
                TemplateKind.Invoice => ("قالب رسالة فاتورة المورد", MessageTemplateStore.SupplierInvoiceTemplateKey, MessageTemplateService.DefaultSupplierInvoiceTemplate, MessageTemplateService.SupplierInvoiceVariables),
                TemplateKind.Customer => ("قالب رسالة تفاصيل المورد", MessageTemplateStore.SupplierCustomerTemplateKey, MessageTemplateService.DefaultSupplierCustomerTemplate, MessageTemplateService.SupplierCustomerVariables),
                TemplateKind.Statement => ("قالب ملخص كشف حساب المورد", MessageTemplateStore.SupplierStatementTemplateKey, MessageTemplateService.DefaultSupplierStatementTemplate, MessageTemplateService.SupplierStatementVariables),
                _ => ("قالب رسالة سند سداد المورد", MessageTemplateStore.SupplierReceiptTemplateKey, MessageTemplateService.DefaultSupplierReceiptTemplate, MessageTemplateService.SupplierReceiptVariables)
            };
        }

        return kind switch
        {
            TemplateKind.Invoice => ("قالب رسالة فاتورة العميل", MessageTemplateStore.InvoiceTemplateKey, MessageTemplateService.DefaultInvoiceTemplate, MessageTemplateService.InvoiceVariables),
            TemplateKind.Customer => ("قالب رسالة تفاصيل العميل", MessageTemplateStore.CustomerTemplateKey, MessageTemplateService.DefaultCustomerTemplate, MessageTemplateService.CustomerVariables),
            TemplateKind.Statement => ("قالب ملخص كشف حساب العميل", MessageTemplateStore.StatementTemplateKey, MessageTemplateService.DefaultCustomerStatementTemplate, MessageTemplateService.StatementVariables),
            _ => ("قالب رسالة سند قبض العميل", MessageTemplateStore.ReceiptTemplateKey, MessageTemplateService.DefaultReceiptTemplate, MessageTemplateService.ReceiptVariables)
        };
    }

    private void UpdateTemplateTabsStyle(TemplateKind active)
    {
        ReceiptTabLabel.Text = AccountTypeLabels.BondDefinite(_activeTemplateAccountType);
        CustomerTabLabel.Text = AccountTypeLabels.IsSupplier(_activeTemplateAccountType) ? "تفاصيل المورد" : "تفاصيل العميل";
        SetTabStyle(ReceiptTabButton, ReceiptTabIconPath, ReceiptTabLabel, active == TemplateKind.Receipt);
        SetTabStyle(InvoiceTabButton, InvoiceTabIconPath, InvoiceTabLabel, active == TemplateKind.Invoice);
        SetTabStyle(CustomerTabButton, CustomerTabIconPath, CustomerTabLabel, active == TemplateKind.Customer);
        SetTabStyle(StatementTabButton, StatementTabIconPath, StatementTabLabel, active == TemplateKind.Statement);
    }

    private void SetTabStyle(Border border, Microsoft.Maui.Controls.Shapes.Path icon, Label label, bool isActive)
    {
        Color activeBg = GetColorResource("SuccessGreenContainer");
        Color activeStroke = GetColorResource("SuccessGreen");
        Color activeFg = GetColorResource("SuccessGreenOnContainer");
        Color inactiveBg = GetColorResource("LightSurfaceLowest");
        Color inactiveStroke = GetColorResource("LightOutlineVariant");
        Color inactiveFg = GetColorResource("LightOnSurfaceVariant");

        border.BackgroundColor = isActive ? activeBg : inactiveBg;
        border.Stroke = isActive ? activeStroke : inactiveStroke;
        border.StrokeThickness = isActive ? 1.5 : 1;
        icon.Fill = isActive ? activeFg : inactiveFg;
        label.TextColor = isActive ? activeFg : inactiveFg;
        label.FontFamily = isActive ? "CairoBold" : "CairoSemiBold";
    }

    private void InitializeStaticVisuals()
    {
        HeaderControl.Load(PageTitle, PageSubtitle);

        LockResetIconPath.Data = IconGeometryHelper.GetGeometry("Icon_LockReset");
        SuppliersToggleIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Ledger");
        CurrencyIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Payments");
        SubscriptionIconPath.Data = IconGeometryHelper.GetGeometry("Icon_CheckCircle");
        RefreshSubscriptionIconPath.Data = IconGeometryHelper.GetGeometry("Icon_CloudSync");
        CloudSyncIconPath.Data = IconGeometryHelper.GetGeometry("Icon_CloudSync");
        CloudChevronIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ChevronLeft");
        SyncCheckIconPath.Data = IconGeometryHelper.GetGeometry("Icon_CheckCircle");
        BackupIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Backup");
        BackupChevronIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ChevronLeft");
        AllDebtsReportIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ReceiptLong");
        AllDebtsChevronIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ChevronLeft");
        DownloadAllReportsIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Download");
        TemplatesIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Notes");
        ReceiptTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Payments");
        InvoiceTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ReceiptLong");
        CustomerTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Person");
        StatementTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Summarize");
        SaveTemplateIconPath.Data = IconGeometryHelper.GetGeometry("Icon_CheckCircle");
        ResetTemplateIconPath.Data = IconGeometryHelper.GetGeometry("Icon_LockReset");
        LogoutIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Logout");
        LogoutChevronIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ChevronLeft");
        InfoIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Info");
        WelcomeGuideIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Info");
        WelcomeGuideChevronIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ChevronLeft");
        SupportIconPath.Data = IconGeometryHelper.GetGeometry("Icon_SupportAgent");
        SupportChevronIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ChevronLeft");
        PrivacyIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Info");
        PrivacyChevronIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ChevronLeft");
        DeleteAccountIconPath.Data = IconGeometryHelper.GetGeometry("Icon_DeleteForever");
        DeleteChevronIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ChevronLeft");

        ClientsTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Ledger");
        TransactionsTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_SwapHoriz");
        SettingsTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Settings");
    }

    /// <summary>
    /// يفتح كنترول تغيير الرمز السري المنبثق للتحقق من الرمز القديم وتعيين الرمز الجديد.
    /// </summary>
    private void OnChangePasswordTapped(object? sender, TappedEventArgs e)
    {
        ChangePasswordOverlay.IsVisible = true;
        ChangePasswordOverlay.Load(_storeService);
    }

    private async void OnPasswordChangedSuccess(object? sender, EventArgs e)
    {
        ChangePasswordOverlay.IsVisible = false;
        await SafeUiHelper.RunSafeAsync(
            () => DisplayAlertAsync("تم بنجاح", "تم تغيير الرمز السري بنجاح.", "حسناً"),
            nameof(OnPasswordChangedSuccess));
    }

    private void OnChangePasswordCancelled(object? sender, EventArgs e)
    {
        ChangePasswordOverlay.IsVisible = false;
    }

    protected override bool OnBackButtonPressed()
    {
        if (_isExportingAllDebtsPdf)
        {
            return true;
        }

        if (WelcomeGuideOverlay.IsVisible)
        {
            WelcomeGuideOverlay.IsVisible = false;
            return true;
        }

        if (AllDebtsPdfReadyOverlay.IsVisible)
        {
            AllDebtsPdfReadyOverlay.IsVisible = false;
            DeleteAllDebtsPdfFile();
            return true;
        }

        if (TemplateEditorOverlay.IsVisible)
        {
            TemplateEditorOverlay.IsVisible = false;
            KeyboardHelper.HideKeyboard(TemplateEditor);
            return true;
        }

        if (ChangePasswordOverlay.IsVisible)
        {
            ChangePasswordOverlay.IsVisible = false;
            KeyboardHelper.HideKeyboard();
            return true;
        }

        // نعيد التاجر إلى شاشة العملاء الرئيسية فورًا عند ضغط زر الرجوع بدل إغلاق التطبيق مع حذف ملفات التقارير المؤقتة.
        ClearGeneratedAllDebtsFiles();
        Dispatcher.Dispatch(() => _ = SafeUiHelper.GoToRouteSafeAsync("//ClientsPage", false));
        return true;
    }

    /// <summary>
    /// يضغط نسخة آمنة من قاعدة البيانات بصيغة .zip ويرفعها مباشرة إلى Google Drive عبر السكربت.
    /// </summary>
    private async void OnCloudSyncTapped(object? sender, TappedEventArgs e)
    {
        // نمنع تكرار الرفع أو تداخله مع النسخ المحلي الجاري.
        if (_isCloudSyncing || _isLocalBackingUp)
        {
            return;
        }

        _isCloudSyncing = true;
        string previousDate = LastBackupLabel.Text;
        string previousSubtitle = CloudSyncSubtitleLabel.Text;
        SetActionBusy(CloudSyncRow, true, CloudSyncSpinner, CloudChevronIconPath);
        CloudSyncSubtitleLabel.Text = "جاري حفظ النسخة على الإنترنت...";
        LastBackupLabel.Text = "جاري حفظ النسخة على الإنترنت...";

        try
        {
            // نمنح أندرويد مهلة قصيرة لرسم حالة الانتظار فورًا قبل بدء ضغط القاعدة والرفع.
            await Task.Delay(LoadingRenderDelayMs);

            // نستدعي خدمة المزامنة السحابية لضغط القاعدة ورفعها إلى Drive في الخلفية دون تجميد الواجهة.
            BackupUploadResult result = await Task.Run(() => _cloudSyncService.UploadCloudBackupAsync(FileSystem.CacheDirectory));

            if (!result.Success)
            {
                LastBackupLabel.Text = previousDate;
                await DisplayAlertAsync("تنبيه", result.ErrorMessage, "حسناً");
                return;
            }

            // نحفظ وقت الرفع الراجع من Google Drive وبصمة البيانات ونعتمد مزامنة اليوم التلقائية.
            BackupSyncPreferences.MarkCloudBackupSucceeded(result.UploadedAt, result.DataFingerprint);
            LastBackupLabel.Text = BackupSyncPreferences.GetLastBackupDisplayDate();
            await DisplayAlertAsync("تمت المزامنة السحابية", "تم حفظ نسخة من حساباتك على الإنترنت بنجاح.", "حسناً");
        }
        catch (Exception ex)
        {
            // نعيد التاريخ السابق ونعرض رسالة خطأ واضحة دون السماح بإغلاق التطبيق.
            Debug.WriteLine($"فشلت المزامنة السحابية: {ex}");
            LastBackupLabel.Text = previousDate;
            await SafeUiHelper.RunSafeAsync(
                () => DisplayAlertAsync("تنبيه", "تعذّر إتمام المزامنة السحابية. تأكد من الاتصال بالإنترنت وحاول مرة أخرى.", "حسناً"),
                nameof(OnCloudSyncTapped));
        }
        finally
        {
            CloudSyncSubtitleLabel.Text = previousSubtitle;
            SetActionBusy(CloudSyncRow, false, CloudSyncSpinner, CloudChevronIconPath);
            _isCloudSyncing = false;
        }
    }

    /// <summary>
    /// ينشئ نسخة احتياطية حقيقية ومتحقّق من سلامتها لقاعدة بيانات SQLite ثم يفتح نافذة المشاركة لحفظها.
    /// يفصل بين فشل إنشاء النسخة (يعرض خطأ صريحًا) وفشل نافذة المشاركة فقط (بعد التحقق من نجاح حفظ الملف).
    /// </summary>
    private async void OnLocalBackupTapped(object? sender, TappedEventArgs e)
    {
        if (_isLocalBackingUp || _isCloudSyncing)
        {
            return;
        }

        _isLocalBackingUp = true;
        string previousDate = LastBackupLabel.Text;
        string previousSubtitle = LocalBackupSubtitleLabel.Text;
        SetActionBusy(LocalBackupRow, true, LocalBackupSpinner, BackupChevronIconPath);
        LocalBackupSubtitleLabel.Text = "جاري إنشاء نسخة احتياطية...";
        LastBackupLabel.Text = "جاري إنشاء نسخة احتياطية...";

        try
        {
            await Task.Delay(LoadingRenderDelayMs);
            string? backupPath = await TryCreateVerifiedLocalBackupAsync(previousDate);
            if (string.IsNullOrEmpty(backupPath))
            {
                return;
            }

            await ShareVerifiedLocalBackupAsync(backupPath);
        }
        finally
        {
            LocalBackupSubtitleLabel.Text = previousSubtitle;
            SetActionBusy(LocalBackupRow, false, LocalBackupSpinner, BackupChevronIconPath);
            _isLocalBackingUp = false;
        }
    }

    /// <summary>
    /// ينشئ ملف النسخة الاحتياطية ويتحقق من سلامته؛ يعيد null ويعرض رسالة خطأ واضحة عند أي فشل.
    /// </summary>
    private async Task<string?> TryCreateVerifiedLocalBackupAsync(string previousDate)
    {
        try
        {
            string backupsDir = System.IO.Path.Combine(FileSystem.AppDataDirectory, "Backups");
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string backupPath = System.IO.Path.Combine(backupsDir, $"debt_aman_backup_{timestamp}.db");

            await _storeService.CreateLocalBackupAsync(backupPath);
            DeleteOldLocalBackups(backupsDir, backupPath);

            string displayDate = DateTime.Now.ToString("yyyy-MM-dd  HH:mm", CultureInfo.InvariantCulture);
            BackupSyncPreferences.MarkLocalBackupSucceeded(displayDate);
            LastBackupLabel.Text = displayDate;
            return backupPath;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"فشل إنشاء النسخة الاحتياطية المحلية: {ex}");
            LastBackupLabel.Text = previousDate;
            await SafeUiHelper.RunSafeAsync(
                () => DisplayAlertAsync("فشل النسخ الاحتياطي", "تعذّر إنشاء النسخة الاحتياطية. تأكد من توفر مساحة كافية في الجوال وحاول مرة أخرى.", "حسناً"),
                nameof(TryCreateVerifiedLocalBackupAsync));
            return null;
        }
    }

    /// <summary>
    /// يحذف النسخ الاحتياطية اليدوية القديمة داخل مجلد Backups ويُبقي على النسخة الجديدة فقط منعًا لتراكم المساحة.
    /// </summary>
    private static void DeleteOldLocalBackups(string backupsDir, string keepFilePath)
    {
        if (!Directory.Exists(backupsDir))
        {
            return;
        }

        foreach (string file in Directory.EnumerateFiles(backupsDir, "*.db"))
        {
            if (string.Equals(file, keepFilePath, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                File.Delete(file);
            }
            catch (IOException ex)
            {
                Debug.WriteLine($"تعذّر حذف نسخة احتياطية قديمة {file}: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// يفتح نافذة مشاركة ملف النسخة الاحتياطية بعد التأكد الفعلي من إنشائه وسلامته.
    /// </summary>
    private async Task ShareVerifiedLocalBackupAsync(string backupPath)
    {
        try
        {
            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = "حفظ نسخة احتياطية — أمان الديون",
                File = new ShareFile(backupPath)
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر فتح نافذة مشاركة النسخة المحلية: {ex.Message}");
            await SafeUiHelper.RunSafeAsync(
                () => DisplayAlertAsync("تم الحفظ محليًا", "تم إنشاء النسخة الاحتياطية والتحقق من سلامتها داخل الجوال، لكن تعذّر فتح نافذة المشاركة.", "حسناً"),
                nameof(ShareVerifiedLocalBackupAsync));
        }
    }

    private void OnReceiptTemplateTabTapped(object? sender, TappedEventArgs e) => SelectTemplateTab(TemplateKind.Receipt);

    private void OnInvoiceTemplateTabTapped(object? sender, TappedEventArgs e) => SelectTemplateTab(TemplateKind.Invoice);

    private void OnCustomerTemplateTabTapped(object? sender, TappedEventArgs e) => SelectTemplateTab(TemplateKind.Customer);

    private void OnStatementTemplateTabTapped(object? sender, TappedEventArgs e) => SelectTemplateTab(TemplateKind.Statement);

    private async void OnSaveTemplateTapped(object? sender, TappedEventArgs e)
    {
        await SafeUiHelper.RunSafeAsync(async () =>
        {
            (_, string key, _, _) = GetTemplateConfig(_activeTemplate, _activeTemplateAccountType);
            string text = (TemplateEditor.Text ?? string.Empty).Trim();

            if (string.IsNullOrEmpty(text))
            {
                await DisplayAlertAsync("تنبيه", "لا يمكن حفظ قالب فارغ. اكتب نص الرسالة أو استعد الافتراضي.", "حسناً");
                return;
            }

            Preferences.Default.Set(key, text);
            TemplatePreviewLabel.Text = text;
            TemplateEditorOverlay.IsVisible = false;
            KeyboardHelper.HideKeyboard(TemplateEditor);
            await DisplayAlertAsync("تم الحفظ", "تم حفظ قالب الرسالة بنجاح.", "حسناً");
        }, nameof(OnSaveTemplateTapped), this, "تعذّر حفظ قالب الرسالة.");
    }

    private async void OnResetTemplateTapped(object? sender, TappedEventArgs e)
    {
        await SafeUiHelper.RunSafeAsync(async () =>
        {
            (_, string key, string defaultText, _) = GetTemplateConfig(_activeTemplate, _activeTemplateAccountType);
            Preferences.Default.Remove(key);
            string formattedDefault = CurrencyHelper.ApplyActiveSymbol(defaultText);
            TemplateEditor.Text = formattedDefault;
            TemplatePreviewLabel.Text = formattedDefault;
            await DisplayAlertAsync("تمت الاستعادة", "تمت استعادة نص القالب الافتراضي.", "حسناً");
        }, nameof(OnResetTemplateTapped), this, "تعذّر استعادة القالب الافتراضي.");
    }

    /// <summary>
    /// يقفل التطبيق بعد تأكيد المستخدم ويعيده لشاشة تسجيل الدخول بالرمز السري.
    /// </summary>
    private async void OnLogoutTapped(object? sender, TappedEventArgs e)
    {
        if (_isLoggingOut)
        {
            return;
        }

        _isLoggingOut = true;
        SetActionBusy(LogoutRow, true);
        try
        {
            await SafeUiHelper.RunSafeAsync(async () =>
            {
                bool confirmed = await DisplayAlertAsync("تسجيل الخروج", "هل تريد قفل التطبيق وتسجيل الخروج؟", "نعم", "إلغاء");
                if (confirmed)
                {
                    await SafeUiHelper.GoToRouteSafeAsync("//LoginPage");
                }
            }, nameof(OnLogoutTapped));
        }
        finally
        {
            SetActionBusy(LogoutRow, false);
            _isLoggingOut = false;
        }
    }

    /// <summary>
    /// يفتح محادثة واتساب مباشرة مع المبرمج/الدعم الفني مرفقة باسم ورقم المتجر لتسهيل الخدمة.
    /// </summary>
    private async void OnContactDeveloperTapped(object? sender, TappedEventArgs e)
    {
        if (_isOpeningSupport)
        {
            return;
        }

        _isOpeningSupport = true;
        SetActionBusy(ContactDeveloperRow, true);
        try
        {
            // نرفق اسم المتجر ورقمه في الرسالة تلقائيًا حتى يعرف الدعم الفني صاحب الطلب فورًا.
            Store? store = await _storeService.GetStoreAsync();
            string storeInfo = store is null
                ? string.Empty
                : $" (المتجر: {store.StoreName} | الرقم: {store.StorePhone})";
            string message = $"مرحباً، أتواصل معك بخصوص تطبيق أمان الديون{storeInfo}.";

            string whatsappUrl = $"https://wa.me/{DeveloperWhatsAppPhone}?text={Uri.EscapeDataString(message)}";
            await Launcher.Default.OpenAsync(whatsappUrl);
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تواصل مع الدعم الفني", "تعذّر فتح تطبيق واتساب. يمكنك التواصل مباشرة على الرقم: 736664065", "حسناً");
        }
        finally
        {
            SetActionBusy(ContactDeveloperRow, false);
            _isOpeningSupport = false;
        }
    }

    /// <summary>
    /// يحذف الحساب وجميع بيانات القاعدة المحلية فقط بعد نجاح رفع نسخة احتياطية مضغوطة إلى Google Drive.
    /// </summary>
    private async void OnDeleteAccountTapped(object? sender, TappedEventArgs e)
    {
        if (_isCloudSyncing || _isLocalBackingUp)
        {
            return;
        }

        // نقفل الحارس قبل عرض نافذة التأكيد لمنع فتح نافذتي حذف متداخلتين بالضغط السريع.
        _isCloudSyncing = true;
        SetActionBusy(DeleteAccountRow, true, DeleteAccountSpinner, DeleteChevronIconPath);
        string previousDate = LastBackupLabel.Text;

        try
        {
            bool confirmed = await DisplayAlertAsync(
                "تأكيد حذف الحساب",
                "سيتم أولاً رفع نسخة احتياطية من قاعدة بياناتك إلى السحابة (يتطلب اتصالاً بالإنترنت)، ثم حذف الحساب وجميع البيانات من هذا الجهاز نهائيًا. هل تريد المتابعة؟",
                "نعم، احذف الحساب",
                "إلغاء");

            if (!confirmed)
            {
                return;
            }

            LastBackupLabel.Text = "جاري رفع النسخة وحذف الحساب...";
            await Task.Delay(LoadingRenderDelayMs);

            // يرفع القاعدة أولاً إلى Drive، ولا يحذف أي بيانات محلية إذا تعذّر الاتصال أو الرفع.
            await Task.Run(() => _cloudSyncService.DeleteAccountAfterCloudBackupAsync(FileSystem.CacheDirectory));

            // نمسح تاريخ آخر مزامنة محلي ونعيد التاجر إلى شاشة تسجيل حساب جديد.
            BackupSyncPreferences.Clear();
            await DisplayAlertAsync("تم حذف الحساب", "تم رفع نسخة احتياطية من قاعدة بياناتك بنجاح وحذف الحساب وجميع البيانات من هذا الجهاز.", "حسناً");
            await SafeUiHelper.GoToRouteSafeAsync("//RegisterPage");
        }
        catch (InvalidOperationException ex)
        {
            LastBackupLabel.Text = previousDate;
            await DisplayAlertAsync("تنبيه", ex.Message, "حسناً");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر حذف الحساب بعد المزامنة: {ex}");
            LastBackupLabel.Text = previousDate;
            await SafeUiHelper.RunSafeAsync(
                () => DisplayAlertAsync("تنبيه", "يرجى تشغيل الإنترنت أولاً لحفظ نسخة من حساباتك قبل حذف الحساب.", "حسناً"),
                nameof(OnDeleteAccountTapped));
        }
        finally
        {
            SetActionBusy(DeleteAccountRow, false, DeleteAccountSpinner, DeleteChevronIconPath);
            _isCloudSyncing = false;
        }
    }

    /// <summary>
    /// يصدّر تقرير الأرصدة الشامل PDF مقسّمًا تلقائيًا إلى ملفات مستقلة (بحد أقصى 180 عميلًا لكل ملف)
    /// ويعرضها مباشرة أسفل خيار «تقرير أرصدة جميع العملاء» مع أزرار العرض والتنزيل للجوال والمشاركة.
    /// </summary>
    private async void OnAllDebtsReportTapped(object? sender, TappedEventArgs e)
    {
        if (_isExportingAllDebtsPdf)
        {
            return;
        }

        _isExportingAllDebtsPdf = true;
        _allDebtsExportCts?.Dispose();
        _allDebtsExportCts = new CancellationTokenSource();
        CancellationToken cancellationToken = _allDebtsExportCts.Token;

        SetAllDebtsLoadingVisible(true, "يرجى الانتظار قليلاً، جاري جلب أرصدة الحسابات...");

        try
        {
            // نمنح أندرويد مهلة كافية لرسم نافذة الانتظار قبل بدء أي عمل ثقيل.
            await Task.Delay(LoadingRenderDelayMs, cancellationToken);
            ClearGeneratedAllDebtsFiles();

            AllDebtsReportData reportData = await BuildAllDebtsReportDataAsync();
            cancellationToken.ThrowIfCancellationRequested();

            int totalAccounts = reportData.Debtors.Count + reportData.Creditors.Count
                + reportData.SupplierCreditors.Count + reportData.SupplierDebtors.Count;
            if (totalAccounts == 0)
            {
                SetAllDebtsLoadingVisible(false);
                await DisplayAlertAsync("تنبيه", "لا يوجد عملاء أو موردون عليهم ديون أو لهم أرصدة حاليًا.", "حسناً");
                return;
            }

            UpdateAllDebtsLoadingStatus($"تم جلب {totalAccounts} حساب، جاري تقسيم وتجهيز الملفات...");
            List<AllDebtsReportPart> parts = await BuildAllDebtsReportPartsAsync(reportData);
            cancellationToken.ThrowIfCancellationRequested();

            await GenerateAllDebtsPdfFilesAsync(parts, cancellationToken);
            RenderGeneratedAllDebtsFilesList(totalAccounts);
        }
        catch (OperationCanceledException)
        {
            // عند ضغط المستخدم على زر «إلغاء» نوقف العملية فورًا ونحذف أي ملفات جزئية دون رسالة خطأ.
            ClearGeneratedAllDebtsFiles();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"فشل تصدير تقرير الديون الشامل PDF: {ex}");
            ClearGeneratedAllDebtsFiles();
            SetAllDebtsLoadingVisible(false);
            await DisplayAlertAsync("تنبيه", "تعذّر إنشاء ملفات كشف الأرصدة PDF. يرجى المحاولة مرة أخرى.", "حسناً");
        }
        finally
        {
            SetAllDebtsLoadingVisible(false);
            _allDebtsExportCts?.Dispose();
            _allDebtsExportCts = null;
            _isExportingAllDebtsPdf = false;
        }
    }

    /// <summary>
    /// يوقف عملية إنشاء ملفات كشف الأرصدة فورًا عند ضغط المستخدم على زر «إلغاء».
    /// </summary>
    private void OnCancelAllDebtsExportTapped(object? sender, TappedEventArgs e)
    {
        if (_allDebtsExportCts is null || _allDebtsExportCts.IsCancellationRequested)
        {
            return;
        }

        UpdateAllDebtsLoadingStatus("جاري إلغاء العملية...");
        _allDebtsExportCts.Cancel();
    }

    /// <summary>
    /// يفتح شاشة اختيار المجلد للمستخدم ثم ينزّل جميع ملفات كشف الأرصدة المُنشأة داخل المجلد المختار.
    /// </summary>
    private async void OnDownloadAllReportsTapped(object? sender, TappedEventArgs e)
    {
        if (_isDownloadingAllReports || _generatedAllDebtsFiles.Count == 0)
        {
            return;
        }

        _isDownloadingAllReports = true;
        SetActionBusy(DownloadAllReportsButton, true, DownloadAllReportsSpinner, DownloadAllReportsIconPath);
        DownloadAllReportsLabel.Text = "جاري حفظ الملفات...";

        try
        {
            await Task.Delay(LoadingRenderDelayMs);
            var filesToSave = _generatedAllDebtsFiles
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
            Debug.WriteLine($"تعذّر تنزيل جميع الملفات للمجلد المختار: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر حفظ الملفات في المجلد المختار. يرجى المحاولة مرة أخرى.", "حسناً");
        }
        finally
        {
            DownloadAllReportsLabel.Text = "تنزيل جميع الملفات (اختيار المجلد)";
            SetActionBusy(DownloadAllReportsButton, false, DownloadAllReportsSpinner, DownloadAllReportsIconPath);
            _isDownloadingAllReports = false;
        }
    }

    private async Task<List<AllDebtsReportPart>> BuildAllDebtsReportPartsAsync(AllDebtsReportData reportData)
    {
        string? cairoRegular = await TryLoadPackageAssetBase64Async("Cairo-Regular.ttf");
        string? cairoBold = await TryLoadPackageAssetBase64Async("Cairo-Bold.ttf");

        return await Task.Run(() =>
            _allDebtsReportPdfService.BuildReportParts(reportData, cairoRegular, cairoBold));
    }

    private async Task GenerateAllDebtsPdfFilesAsync(List<AllDebtsReportPart> parts, CancellationToken cancellationToken)
    {
        int totalFiles = parts.Count;
        for (int i = 0; i < totalFiles; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AllDebtsReportPart part = parts[i];
            int currentFile = i + 1;
            UpdateAllDebtsLoadingStatus($"جاري إنشاء الملف {currentFile} من {totalFiles}...\nيمكنك الضغط على إلغاء لإيقاف العملية");
            await Task.Delay(LoadingRenderDelayMs, cancellationToken);

            string cachePath = System.IO.Path.Combine(FileSystem.CacheDirectory, part.SuggestedFileName);
            await PlatformPdfExporter.ExportHtmlBatchesToPdfAsync(
                part.HtmlBatches,
                part.FullHtml,
                cachePath,
                onBatchProgress: null,
                cancellationToken: cancellationToken);

            _generatedAllDebtsFiles.Add(new GeneratedReportFile(
                part.IsCreditSection,
                part.IsSupplierSection,
                part.DisplayTitle,
                part.Subtitle,
                part.SuggestedFileName,
                cachePath));
        }
    }

    private void RenderGeneratedAllDebtsFilesList(int totalAccounts)
    {
        AllDebtsFilesList.Children.Clear();
        int count = _generatedAllDebtsFiles.Count;
        AllDebtsFilesSummaryLabel.Text = $"ملفات تقرير أرصدة الحسابات ({count} ملف • {totalAccounts} حساب) — اضغط على الملف للعرض";

        var customerFiles = _generatedAllDebtsFiles.Where(f => !f.IsSupplierSection).ToList();
        var supplierFiles = _generatedAllDebtsFiles.Where(f => f.IsSupplierSection).ToList();

        if (customerFiles.Count > 0)
        {
            AllDebtsFilesList.Children.Add(CreateReportSectionHeader("قسم العملاء", isSupplier: false));
            for (int i = 0; i < customerFiles.Count; i++)
            {
                AllDebtsFilesList.Children.Add(new BoxView
                {
                    HeightRequest = 1,
                    Color = GetColorResource("LightOutlineVariant")
                });
                AllDebtsFilesList.Children.Add(CreateGeneratedFileRow(customerFiles[i]));
            }
        }

        if (supplierFiles.Count > 0)
        {
            if (customerFiles.Count > 0)
            {
                AllDebtsFilesList.Children.Add(new BoxView
                {
                    HeightRequest = 2,
                    Color = GetColorResource("BrandNavy"),
                    Opacity = 0.25
                });
            }

            AllDebtsFilesList.Children.Add(CreateReportSectionHeader("قسم الموردين", isSupplier: true));
            for (int i = 0; i < supplierFiles.Count; i++)
            {
                AllDebtsFilesList.Children.Add(new BoxView
                {
                    HeightRequest = 1,
                    Color = GetColorResource("LightOutlineVariant")
                });
                AllDebtsFilesList.Children.Add(CreateGeneratedFileRow(supplierFiles[i]));
            }
        }

        AllDebtsFilesContainer.IsVisible = count > 0;
    }

    private View CreateReportSectionHeader(string title, bool isSupplier)
    {
        return new Grid
        {
            BackgroundColor = isSupplier
                ? GetColorResource("CreditBlueContainer")
                : GetColorResource("LightSurfaceContainer"),
            Padding = new Thickness(12, 6),
            Children =
            {
                new Label
                {
                    Text = title,
                    FontFamily = "CairoBold",
                    FontSize = 12,
                    TextColor = isSupplier ? GetColorResource("CreditBlue") : GetColorResource("BrandNavy")
                }
            }
        };
    }

    /// <summary>
    /// يبني صفًا مدمجًا على شكل جدول لملف PDF واحد: اسم الملف وعدد العملاء يمينًا (الضغط يفتحه) وبجواره أيقونتا التنزيل والمشاركة.
    /// </summary>
    private Grid CreateGeneratedFileRow(GeneratedReportFile file)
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

        var infoStack = new VerticalStackLayout
        {
            Spacing = 1,
            VerticalOptions = LayoutOptions.Center
        };
        infoStack.Children.Add(new Label
        {
            Text = file.DisplayTitle,
            FontFamily = "CairoBold",
            FontSize = 13.5,
            TextColor = file.IsCreditSection ? GetColorResource("CreditBlue") : GetColorResource("BrandNavy")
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
            () => OpenSpecificPdfAsync(file.CacheFilePath, file.DisplayTitle),
            nameof(OpenSpecificPdfAsync));
        infoStack.GestureRecognizers.Add(openTap);

        Border downloadBtn = CreateReportIconButton(
            "Icon_Download",
            GetColorResource("SuccessGreenContainer"),
            GetColorResource("SuccessGreenOnContainer"),
            () => DownloadGeneratedReportAsync(file));

        Border shareBtn = CreateReportIconButton(
            "Icon_Share",
            GetColorResource("LightSurfaceContainer"),
            GetColorResource("BrandNavy"),
            () => ShareSpecificPdfAsync(file.CacheFilePath, file.DisplayTitle));

        row.Add(infoStack, 0, 0);
        row.Add(downloadBtn, 1, 0);
        row.Add(shareBtn, 2, 0);
        return row;
    }

    private static Border CreateReportIconButton(string iconKey, Color bgColor, Color iconColor, Func<Task> onTap)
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
            if (isBusy)
            {
                return;
            }

            isBusy = true;
            try
            {
                await SafeUiHelper.RunSafeAsync(onTap, nameof(CreateReportIconButton));
            }
            finally
            {
                isBusy = false;
            }
        };
        button.GestureRecognizers.Add(tap);
        return button;
    }

    private async Task DownloadGeneratedReportAsync(GeneratedReportFile file)
    {
        try
        {
            string savedLocation = await PlatformPdfExporter.SavePdfToDownloadsAsync(file.CacheFilePath, file.SuggestedFileName);
            await DisplayAlertAsync("تم التنزيل بنجاح", $"تم حفظ الملف في مجلد التنزيلات:\n{savedLocation}", "حسناً");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر تنزيل ملف التقرير للجوال: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر حفظ الملف مباشرة. يمكنك استخدام زر «مشاركة» لحفظه في جهازك.", "حسناً");
        }
    }

    private async Task OpenSpecificPdfAsync(string filePath, string title)
    {
        if (!File.Exists(filePath))
        {
            await DisplayAlertAsync("تنبيه", "الملف غير متوفر، يرجى إعادة إنشاء التقرير.", "حسناً");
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
            Debug.WriteLine($"تعذّر فتح ملف التقرير: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "لم يُعثر على تطبيق لفتح ملفات PDF على هذا الجهاز.", "حسناً");
        }
    }

    private async Task ShareSpecificPdfAsync(string filePath, string title)
    {
        if (!File.Exists(filePath))
        {
            await DisplayAlertAsync("تنبيه", "الملف غير متوفر، يرجى إعادة إنشاء التقرير.", "حسناً");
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
            Debug.WriteLine($"تعذّر مشاركة ملف التقرير: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر فتح نافذة المشاركة على هذا الجهاز.", "حسناً");
        }
    }

    private void ClearGeneratedAllDebtsFiles()
    {
        foreach (GeneratedReportFile file in _generatedAllDebtsFiles)
        {
            TryDeleteFileQuietly(file.CacheFilePath);
        }

        _generatedAllDebtsFiles.Clear();
        AllDebtsFilesList.Children.Clear();
        AllDebtsFilesContainer.IsVisible = false;
        DeleteAllDebtsPdfFile();
    }

    /// <summary>
    /// ينظّف أي ملفات تقارير مؤقتة بقيت في الذاكرة المؤقتة من جلسة سابقة عند إغلاق التطبيق فجأة.
    /// </summary>
    private static void CleanupOrphanReportCacheFiles()
    {
        try
        {
            string[] patterns = ["تقرير_الديون_الشامل_*.pdf", "كشف_الأرصدة_الجزء_*.pdf", "*_عليهم_ديون_*.pdf", "*_لهم_فلوس_*.pdf", "*عملاء_*.pdf", "*موردين_*.pdf", "*أرصدة_العملاء_*.pdf", "*أرصدة_الموردين_*.pdf"];
            foreach (string pattern in patterns)
            {
                foreach (string path in Directory.GetFiles(FileSystem.CacheDirectory, pattern))
                {
                    TryDeleteFileQuietly(path);
                }
            }
        }
        catch (IOException ex)
        {
            Debug.WriteLine($"تعذّر تنظيف ملفات التقارير المؤقتة: {ex.Message}");
        }
    }

    private static void TryDeleteFileQuietly(string filePath)
    {
        try
        {
            if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
        catch (IOException ex)
        {
            Debug.WriteLine($"تعذّر حذف الملف المؤقت {filePath}: {ex.Message}");
        }
    }

    private async Task<AllDebtsReportData> BuildAllDebtsReportDataAsync()
    {
        bool suppliersEnabled = AppFeaturePreferences.IsSuppliersEnabled;
        Store? store = await Task.Run(() => _storeService.GetStoreAsync());
        List<Customer> debtors = await Task.Run(() => _customerService.GetAllDebtorsForReportAsync(CustomerAccountType.Customer));
        List<Customer> creditors = await Task.Run(() => _customerService.GetAllCreditorsForReportAsync(CustomerAccountType.Customer));
        List<Customer> supplierCreditors = suppliersEnabled
            ? await Task.Run(() => _customerService.GetAllDebtorsForReportAsync(CustomerAccountType.Supplier))
            : [];
        List<Customer> supplierDebtors = suppliersEnabled
            ? await Task.Run(() => _customerService.GetAllCreditorsForReportAsync(CustomerAccountType.Supplier))
            : [];
        byte[]? logoBytes = await TryLoadPackageAssetBytesAsync("app_logo_pdf.png");

        return new AllDebtsReportData
        {
            StoreName = string.IsNullOrWhiteSpace(store?.StoreName) ? "أمان الديون" : store.StoreName,
            StorePhone = store?.StorePhone ?? string.Empty,
            GeneratedAt = DateTime.Now,
            Debtors = debtors,
            TotalDebt = debtors.Sum(c => c.Balance),
            Creditors = creditors,
            TotalCredit = creditors.Sum(c => Math.Abs(c.Balance)),
            SupplierCreditors = supplierCreditors,
            TotalSupplierCredit = supplierCreditors.Sum(c => c.Balance),
            SupplierDebtors = supplierDebtors,
            TotalSupplierDebt = supplierDebtors.Sum(c => Math.Abs(c.Balance)),
            LogoBytes = logoBytes
        };
    }

    private void SetAllDebtsLoadingVisible(bool isVisible, string? statusMessage = null)
    {
        AllDebtsReportRow.IsEnabled = !isVisible;
        AllDebtsReportRow.Opacity = isVisible ? BusyOpacity : 1;
        AllDebtsLoadingIndicator.IsRunning = isVisible;
        AllDebtsLoadingOverlay.IsVisible = isVisible;
        if (!string.IsNullOrWhiteSpace(statusMessage))
        {
            AllDebtsLoadingStatusLabel.Text = statusMessage;
        }
    }

    private void UpdateAllDebtsLoadingStatus(string statusMessage)
    {
        MainThread.BeginInvokeOnMainThread(() => AllDebtsLoadingStatusLabel.Text = statusMessage);
    }

    private async void OnAllDebtsPdfShareRequested(object? sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(_lastAllDebtsPdfPath) || !File.Exists(_lastAllDebtsPdfPath))
        {
            await DisplayAlertAsync("تنبيه", "ملف التقرير غير متوفر حاليًا. يرجى التصدير مرة أخرى.", "حسناً");
            return;
        }

        try
        {
            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = "مشاركة تقرير الديون الشامل",
                File = new ShareFile(_lastAllDebtsPdfPath)
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"فشل مشاركة تقرير الديون PDF: {ex.Message}");
            await DisplayAlertAsync("تنبيه", "تعذّر فتح نافذة المشاركة على هذا الجهاز.", "حسناً");
        }
    }

    private async void OnAllDebtsPdfViewRequested(object? sender, EventArgs e) =>
        await SafeUiHelper.RunSafeAsync(OpenAllDebtsPdfAsync, nameof(OnAllDebtsPdfViewRequested));

    private void OnAllDebtsPdfOverlayDismissed(object? sender, EventArgs e)
    {
        AllDebtsPdfReadyOverlay.IsVisible = false;
        DeleteAllDebtsPdfFile();
    }

    private async Task OpenAllDebtsPdfAsync()
    {
        if (string.IsNullOrEmpty(_lastAllDebtsPdfPath) || !File.Exists(_lastAllDebtsPdfPath))
        {
            return;
        }

        try
        {
            await Launcher.Default.OpenAsync(new OpenFileRequest
            {
                Title = "تقرير الديون الشامل",
                File = new ReadOnlyFile(_lastAllDebtsPdfPath)
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر فتح عارض PDF لتقرير الديون: {ex.Message}");
        }
    }

    private static async Task<string?> TryLoadPackageAssetBase64Async(string assetFileName)
    {
        byte[]? bytes = await TryLoadPackageAssetBytesAsync(assetFileName);
        return bytes is { Length: > 0 } ? Convert.ToBase64String(bytes) : null;
    }

    private static async Task<byte[]?> TryLoadPackageAssetBytesAsync(string assetFileName)
    {
        try
        {
            await using Stream stream = await FileSystem.OpenAppPackageFileAsync(assetFileName);
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            return memory.ToArray();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر قراءة ملف المورد {assetFileName}: {ex.Message}");
            return null;
        }
    }

    private void DeleteAllDebtsPdfFile()
    {
        if (string.IsNullOrEmpty(_lastAllDebtsPdfPath))
        {
            return;
        }

        try
        {
            if (File.Exists(_lastAllDebtsPdfPath))
            {
                File.Delete(_lastAllDebtsPdfPath);
            }
        }
        catch (IOException ex)
        {
            Debug.WriteLine($"تعذّر حذف ملف تقرير الديون المؤقت: {ex.Message}");
        }
        finally
        {
            _lastAllDebtsPdfPath = null;
        }
    }

    /// <summary>
    /// يفتح صفحة سياسة الخصوصية وشروط الاستخدام الرسمية في المتصفح.
    /// </summary>
    private void SyncSuppliersSwitchAndUi(bool isEnabled)
    {
        _isSyncingSuppliersSwitch = true;
        try
        {
            SuppliersFeatureSwitch.IsToggled = isEnabled;
        }
        finally
        {
            _isSyncingSuppliersSwitch = false;
        }

        ApplySuppliersFeatureUi(isEnabled);
    }

    private void ApplySuppliersFeatureUi(bool isEnabled)
    {
        TemplateAccountTypeSwitchBorder.IsVisible = isEnabled;
        AllDebtsReportSubtitleLabel.Text = isEnabled
            ? "تقرير جاهز للطباعة بأرصدة العملاء والموردين"
            : "تقرير جاهز للطباعة بأرصدة جميع العملاء";

        if (!isEnabled && _activeTemplateAccountType == CustomerAccountType.Supplier)
        {
            SelectTemplateAccountType(CustomerAccountType.Customer);
        }
    }

    private async void OnSuppliersFeatureToggled(object? sender, ToggledEventArgs e)
    {
        if (_isSyncingSuppliersSwitch)
        {
            return;
        }

        AppFeaturePreferences.IsSuppliersEnabled = e.Value;
        ApplySuppliersFeatureUi(e.Value);
        ClearGeneratedAllDebtsFiles();

        if (!e.Value)
        {
            await SafeUiHelper.RunSafeAsync(async () =>
            {
                int suppliersCount = await Task.Run(() => _customerService.GetActiveCountAsync(CustomerAccountType.Supplier));
                if (suppliersCount > 0)
                {
                    await DisplayAlertAsync(
                        "تم إخفاء قسم الموردين",
                        "تم إخفاء قسم الموردين للتبسيط. بيانات الموردين المسجّلة محفوظة بأمان ولن تُحذف، ويمكنك إظهارها مجدداً في أي وقت.",
                        "حسناً");
                }
            }, nameof(OnSuppliersFeatureToggled));
        }
    }

    private void OnSettingsYerCurrencyTapped(object? sender, TappedEventArgs e)
        => ChangeAppCurrency(CurrencyHelper.YemeniRialCode);

    private void OnSettingsSarCurrencyTapped(object? sender, TappedEventArgs e)
        => ChangeAppCurrency(CurrencyHelper.SaudiRiyalCode);

    private void ChangeAppCurrency(string currencyCode)
    {
        if (string.Equals(AppFeaturePreferences.CurrencyCode, currencyCode, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        AppFeaturePreferences.CurrencyCode = currencyCode;
        UpdateCurrencyButtonsStyle();
        ClearGeneratedAllDebtsFiles();
        SelectTemplateTab(_activeTemplate);
    }

    private void UpdateCurrencyButtonsStyle()
    {
        bool isSar = CurrencyHelper.IsSaudiRiyal;
        Color activeBg = GetColorResource("BrandNavy");
        Color inactiveFg = GetColorResource("LightOnSurfaceVariant");

        SettingsYerButton.BackgroundColor = isSar ? Colors.Transparent : activeBg;
        SettingsYerLabel.TextColor = isSar ? inactiveFg : Colors.White;
        SettingsYerLabel.FontFamily = isSar ? "CairoSemiBold" : "CairoBold";

        SettingsSarButton.BackgroundColor = isSar ? activeBg : Colors.Transparent;
        SettingsSarLabel.TextColor = isSar ? Colors.White : inactiveFg;
        SettingsSarLabel.FontFamily = isSar ? "CairoBold" : "CairoSemiBold";
    }

    private void OnOpenWelcomeGuideTapped(object? sender, TappedEventArgs e)
    {
        WelcomeGuideOverlay.ResetToFirstStep();
        WelcomeGuideOverlay.IsVisible = true;
    }

    private void OnWelcomeGuideCompleted(object? sender, EventArgs e)
    {
        AppFeaturePreferences.HasSeenWelcomeGuide = true;
        WelcomeGuideOverlay.IsVisible = false;
    }

    private async void OnPrivacyPolicyTapped(object? sender, TappedEventArgs e)
    {
        if (_isOpeningPrivacy)
        {
            return;
        }

        _isOpeningPrivacy = true;
        SetActionBusy(PrivacyPolicyRow, true);
        try
        {
            await Launcher.Default.OpenAsync("https://debtaman.com/privacy.html");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("سياسة الخصوصية", "يمكنك الاطلاع على سياسة الخصوصية عبر الموقع: https://debtaman.com/privacy.html", "حسناً");
        }
        finally
        {
            SetActionBusy(PrivacyPolicyRow, false);
            _isOpeningPrivacy = false;
        }
    }

    /// <summary>
    /// يعطّل الزر ويخفّض شفافيته ويظهر مؤشر التحميل فورياً لمنع الضغط المتكرر وإبلاغ المستخدم ببدء العملية.
    /// </summary>
    private static void SetActionBusy(
        VisualElement container,
        bool isBusy,
        ActivityIndicator? spinner = null,
        VisualElement? trailingIcon = null)
    {
        container.IsEnabled = !isBusy;
        container.Opacity = isBusy ? BusyOpacity : 1;

        if (spinner is not null)
        {
            spinner.IsVisible = isBusy;
            spinner.IsRunning = isBusy;
        }

        if (trailingIcon is not null)
        {
            trailingIcon.IsVisible = !isBusy;
        }
    }

    private async void OnClientsTabTapped(object? sender, TappedEventArgs e) => await SafeUiHelper.GoToRouteSafeAsync("//ClientsPage", false);

    private async void OnTransactionsTabTapped(object? sender, TappedEventArgs e) => await SafeUiHelper.GoToRouteSafeAsync("//TransactionsPage", false);

    private static Color GetColorResource(string key)
    {
        if (Application.Current?.Resources.TryGetValue(key, out object? value) == true && value is Color color)
        {
            return color;
        }

        return Colors.Black;
    }
}
