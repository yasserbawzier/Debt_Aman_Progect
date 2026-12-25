using System.Diagnostics;
using System.Globalization;
using Debt_Aman_Project.Controls;
using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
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

    private enum TemplateKind { Receipt, Invoice, Customer }

    private readonly StoreService _storeService;
    private readonly CloudSyncService _cloudSyncService;
    private readonly AppStartupService _appStartupService;
    private readonly CustomerService _customerService;
    private readonly AllDebtsReportPdfService _allDebtsReportPdfService;
    private TemplateKind _activeTemplate = TemplateKind.Receipt;
    private bool _isCloudSyncing;
    private bool _isLocalBackingUp;
    private bool _isRefreshingSubscription;
    private bool _isExportingAllDebtsPdf;
    private bool _isDownloadingAllReports;
    private CancellationTokenSource? _allDebtsExportCts;
    private string? _lastAllDebtsPdfPath;
    private readonly List<GeneratedReportFile> _generatedAllDebtsFiles = new();
    private const double BusyOpacity = 0.6;
    private const int LoadingRenderDelayMs = 90;

    private sealed record GeneratedReportFile(
        bool IsCreditSection,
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
        SelectTemplateTab(TemplateKind.Receipt);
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
        RefreshSubscriptionLabel.Text = "جاري تحديث الاشتراك...";

        try
        {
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

        (string title, string _, string _, string[] variables) = GetTemplateConfig(kind);
        string currentTemplate = GetStoredTemplate(kind);
        TemplateTitleLabel.Text = title;
        PopupTemplateTitleLabel.Text = title;
        TemplatePreviewLabel.Text = currentTemplate;
        TemplateEditor.Text = currentTemplate;
        BuildVariableChips(variables);
    }

    private static string GetStoredTemplate(TemplateKind kind)
    {
        return kind switch
        {
            TemplateKind.Invoice => MessageTemplateStore.GetInvoiceTemplate(),
            TemplateKind.Customer => MessageTemplateStore.GetCustomerTemplate(),
            _ => MessageTemplateStore.GetReceiptTemplate()
        };
    }

    private void OnOpenTemplateEditorTapped(object? sender, TappedEventArgs e)
    {
        (string title, _, _, string[] variables) = GetTemplateConfig(_activeTemplate);
        PopupTemplateTitleLabel.Text = title;
        TemplateEditor.Text = GetStoredTemplate(_activeTemplate);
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

    private (string Title, string Key, string DefaultText, string[] Variables) GetTemplateConfig(TemplateKind kind)
    {
        return kind switch
        {
            TemplateKind.Invoice => ("قالب رسالة الفاتورة", MessageTemplateStore.InvoiceTemplateKey, MessageTemplateService.DefaultInvoiceTemplate, MessageTemplateService.InvoiceVariables),
            TemplateKind.Customer => ("قالب رسالة تفاصيل العميل", MessageTemplateStore.CustomerTemplateKey, MessageTemplateService.DefaultCustomerTemplate, MessageTemplateService.CustomerVariables),
            _ => ("قالب رسالة سند القبض", MessageTemplateStore.ReceiptTemplateKey, MessageTemplateService.DefaultReceiptTemplate, MessageTemplateService.ReceiptVariables)
        };
    }

    private void UpdateTemplateTabsStyle(TemplateKind active)
    {
        SetTabStyle(ReceiptTabButton, ReceiptTabIconPath, ReceiptTabLabel, active == TemplateKind.Receipt);
        SetTabStyle(InvoiceTabButton, InvoiceTabIconPath, InvoiceTabLabel, active == TemplateKind.Invoice);
        SetTabStyle(CustomerTabButton, CustomerTabIconPath, CustomerTabLabel, active == TemplateKind.Customer);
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
        SaveTemplateIconPath.Data = IconGeometryHelper.GetGeometry("Icon_CheckCircle");
        ResetTemplateIconPath.Data = IconGeometryHelper.GetGeometry("Icon_LockReset");
        LogoutIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Logout");
        LogoutChevronIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ChevronLeft");
        InfoIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Info");
        SupportIconPath.Data = IconGeometryHelper.GetGeometry("Icon_SupportAgent");
        SupportChevronIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ChevronLeft");
        PrivacyIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Info");
        PrivacyChevronIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ChevronLeft");
        DeleteAccountIconPath.Data = IconGeometryHelper.GetGeometry("Icon_DeleteForever");
        DeleteChevronIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ChevronLeft");

        ClientsTabIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Group");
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
        LastBackupLabel.Text = "جاري حفظ النسخة على الإنترنت...";

        try
        {
            // نستدعي خدمة المزامنة السحابية لضغط القاعدة ورفعها إلى Drive.
            BackupUploadResult result = await _cloudSyncService.UploadCloudBackupAsync(FileSystem.CacheDirectory);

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
        LastBackupLabel.Text = "جاري إنشاء نسخة احتياطية...";

        try
        {
            string? backupPath = await TryCreateVerifiedLocalBackupAsync(previousDate);
            if (string.IsNullOrEmpty(backupPath))
            {
                return;
            }

            await ShareVerifiedLocalBackupAsync(backupPath);
        }
        finally
        {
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
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string backupPath = System.IO.Path.Combine(FileSystem.AppDataDirectory, "Backups", $"debt_aman_backup_{timestamp}.db");

            await _storeService.CreateLocalBackupAsync(backupPath);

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

    private async void OnSaveTemplateTapped(object? sender, TappedEventArgs e)
    {
        await SafeUiHelper.RunSafeAsync(async () =>
        {
            (_, string key, _, _) = GetTemplateConfig(_activeTemplate);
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
            (_, string key, string defaultText, _) = GetTemplateConfig(_activeTemplate);
            Preferences.Default.Remove(key);
            TemplateEditor.Text = defaultText;
            TemplatePreviewLabel.Text = defaultText;
            await DisplayAlertAsync("تمت الاستعادة", "تمت استعادة نص القالب الافتراضي.", "حسناً");
        }, nameof(OnResetTemplateTapped), this, "تعذّر استعادة القالب الافتراضي.");
    }

    /// <summary>
    /// يقفل التطبيق بعد تأكيد المستخدم ويعيده لشاشة تسجيل الدخول بالرمز السري.
    /// </summary>
    private async void OnLogoutTapped(object? sender, TappedEventArgs e)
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

    /// <summary>
    /// يفتح محادثة واتساب مباشرة مع المبرمج/الدعم الفني مرفقة باسم ورقم المتجر لتسهيل الخدمة.
    /// </summary>
    private async void OnContactDeveloperTapped(object? sender, TappedEventArgs e)
    {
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

            // يرفع القاعدة أولاً إلى Drive، ولا يحذف أي بيانات محلية إذا تعذّر الاتصال أو الرفع.
            await _cloudSyncService.DeleteAccountAfterCloudBackupAsync(FileSystem.CacheDirectory);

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

        SetAllDebtsLoadingVisible(true, "يرجى الانتظار قليلاً، جاري جلب أرصدة العملاء...");

        try
        {
            // نمنح أندرويد مهلة كافية لرسم نافذة الانتظار قبل بدء أي عمل ثقيل.
            await Task.Delay(LoadingRenderDelayMs, cancellationToken);
            ClearGeneratedAllDebtsFiles();

            AllDebtsReportData reportData = await BuildAllDebtsReportDataAsync();
            cancellationToken.ThrowIfCancellationRequested();

            int totalCustomers = reportData.Debtors.Count + reportData.Creditors.Count;
            if (totalCustomers == 0)
            {
                SetAllDebtsLoadingVisible(false);
                await DisplayAlertAsync("تنبيه", "لا يوجد عملاء عليهم ديون أو لهم أرصدة حاليًا.", "حسناً");
                return;
            }

            UpdateAllDebtsLoadingStatus($"تم جلب {totalCustomers} عميل، جاري تقسيم وتجهيز الملفات...");
            List<AllDebtsReportPart> parts = await BuildAllDebtsReportPartsAsync(reportData);
            cancellationToken.ThrowIfCancellationRequested();

            await GenerateAllDebtsPdfFilesAsync(parts, cancellationToken);
            RenderGeneratedAllDebtsFilesList(totalCustomers);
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
        DownloadAllReportsButton.Opacity = BusyOpacity;

        try
        {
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
            DownloadAllReportsButton.Opacity = 1;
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
                part.DisplayTitle,
                part.Subtitle,
                part.SuggestedFileName,
                cachePath));
        }
    }

    private void RenderGeneratedAllDebtsFilesList(int totalCustomers)
    {
        AllDebtsFilesList.Children.Clear();
        int count = _generatedAllDebtsFiles.Count;
        AllDebtsFilesSummaryLabel.Text = $"ملفات كشف الأرصدة ({count} ملف • {totalCustomers} عميل) — اضغط على الملف للعرض";

        for (int i = 0; i < count; i++)
        {
            if (i > 0)
            {
                AllDebtsFilesList.Children.Add(new BoxView
                {
                    HeightRequest = 1,
                    Color = GetColorResource("LightOutlineVariant")
                });
            }

            AllDebtsFilesList.Children.Add(CreateGeneratedFileRow(_generatedAllDebtsFiles[i]));
        }

        AllDebtsFilesContainer.IsVisible = count > 0;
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
            string[] patterns = ["تقرير_الديون_الشامل_*.pdf", "كشف_الأرصدة_الجزء_*.pdf", "*_عليهم_ديون_*.pdf", "*_لهم_فلوس_*.pdf"];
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
        Store? store = await Task.Run(() => _storeService.GetStoreAsync());
        List<Customer> debtors = await Task.Run(() => _customerService.GetAllDebtorsForReportAsync());
        List<Customer> creditors = await Task.Run(() => _customerService.GetAllCreditorsForReportAsync());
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
            LogoBytes = logoBytes
        };
    }

    private void SetAllDebtsLoadingVisible(bool isVisible, string? statusMessage = null)
    {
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
    private async void OnPrivacyPolicyTapped(object? sender, TappedEventArgs e)
    {
        try
        {
            await Launcher.Default.OpenAsync("https://debtaman.com/privacy.html");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("سياسة الخصوصية", "يمكنك الاطلاع على سياسة الخصوصية عبر الموقع: https://debtaman.com/privacy.html", "حسناً");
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
