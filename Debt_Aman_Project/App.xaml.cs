using System.Diagnostics;
using Debt_Aman_Project.Helpers;
using DebtAman.Logic.Models;
using DebtAman.Logic.Services;

namespace Debt_Aman_Project;

/// <summary>
/// الكلاس الرئيسي للتطبيق؛ يتواصل مع طبقة المنطق فقط لتهيئة التطبيق عند البدء وينشئ النافذة الرئيسية.
/// </summary>
public partial class App : Application
{
    // مرجع خدمة بدء التشغيل في طبقة المنطق المحقون عبر الـ Constructor.
    private readonly AppStartupService _appStartupService;

    // مرجع خدمة المزامنة السحابية للاستماع لتنبيه اختلاف الجهاز (device_mismatch).
    private readonly CloudSyncService _cloudSyncService;

    // يمنع تكرار نافذة إغلاق التطبيق إذا وصل تنبيه اختلاف الجهاز أكثر من مرة بالتوازي.
    private int _isHandlingDeviceMismatch;

    /// <summary>
    /// يهيئ التطبيق ويستقبل خدمات طبقة المنطق عبر Dependency Injection.
    /// </summary>
    public App(AppStartupService appStartupService, CloudSyncService cloudSyncService)
    {
        // نهيئ موارد XAML الأساسية للتطبيق.
        InitializeComponent();

        // نثبّت التطبيق على الثيم الفاتح دائمًا لمنع انقلاب ألوان النصوص في الجوالات المفعّل فيها الوضع الليلي.
        UserAppTheme = AppTheme.Light;
        AppFeaturePreferences.InitializeCurrency();

        // نحفظ مراجع الخدمات ونربط حدث إغلاق التطبيق عند اكتشاف جهاز غير مصرح به.
        _appStartupService = appStartupService;
        _cloudSyncService = cloudSyncService;
        _cloudSyncService.DeviceMismatchDetected += OnDeviceMismatchDetected;
        Connectivity.Current.ConnectivityChanged += OnConnectivityChanged;
    }

    /// <summary>
    /// يعرض رسالة تنبيه واضحة ثم يغلق التطبيق فورًا إذا كان الحساب مربوطًا بجهاز آخر.
    /// </summary>
    private void OnDeviceMismatchDetected(object? sender, string message)
    {
        if (Interlocked.Exchange(ref _isHandlingDeviceMismatch, 1) == 1)
        {
            return;
        }

        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                Page? currentPage = Shell.Current?.CurrentPage ?? Windows.FirstOrDefault()?.Page;
                if (currentPage is not null)
                {
                    await currentPage.DisplayAlertAsync("تنبيه الاشتراك", message, "إغلاق التطبيق");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"تعذّر عرض رسالة إغلاق الجهاز المختلف: {ex.Message}");
            }
            finally
            {
                Quit();
            }
        });
    }

    /// <summary>
    /// ينشئ نافذة التطبيق الرئيسية المحتوية على AppShell.
    /// </summary>
    /// <param name="activationState">حالة تفعيل التطبيق من نظام التشغيل.</param>
    /// <returns>النافذة الرئيسية للتطبيق.</returns>
    protected override Window CreateWindow(IActivationState? activationState)
    {
        // ننشئ النافذة الرئيسية ونربطها بالتنقل الرئيسي AppShell.
        return new Window(new AppShell());
    }

    /// <summary>
    /// يُستدعى تلقائيًا عند بدء تشغيل التطبيق لطلب تهيئة التطبيق من طبقة المنطق.
    /// </summary>
    protected override async void OnStart()
    {
        // نستدعي السلوك الافتراضي لبدء التطبيق.
        base.OnStart();

        // ننفّذ التهيئة داخل try/catch لمنع أي انهيار غير متوقع عند البدء.
        try
        {
            await _appStartupService.InitializeAppAsync();

            // نشغّل فحص المزامنة السحابية اليومية التلقائية بصمت في الخلفية (مرة واحدة يوميًا على الأقل).
            _ = TryRunDailyAutoBackupAsync();
        }
        catch (Exception ex)
        {
            // نسجّل الخطأ في مخرجات التصحيح لسهولة تتبّعه أثناء التطوير.
            Debug.WriteLine($"فشل تهيئة التطبيق: {ex.Message}");
        }
    }

    /// <summary>
    /// يُستدعى عند عودة التطبيق للواجهة لفحص ما إذا حان موعد المزامنة السحابية اليومية.
    /// </summary>
    protected override void OnResume()
    {
        base.OnResume();
        _ = TryRunDailyAutoBackupAsync();
    }

    /// <summary>
    /// يطلق المزامنة اليومية تلقائيًا فور عودة الاتصال بالإنترنت إذا لم تكن قد تمت اليوم بعد.
    /// </summary>
    private void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e)
    {
        if (e.NetworkAccess == NetworkAccess.Internet)
        {
            _ = TryRunDailyAutoBackupAsync();
        }
    }

    /// <summary>
    /// ينفّذ النسخ اليومي التلقائي: يحفظ قاعدة البيانات في مجلد التنزيلات بالجوال (حتى بدون إنترنت)
    /// ويرفع نسخة إلى Google Drive عند توفر الإنترنت، وذلك فقط إذا حدث تغيير في البيانات.
    /// </summary>
    private async Task TryRunDailyAutoBackupAsync()
    {
        await TryRunDailyDeviceBackupAsync();

        if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
        {
            return;
        }

        await TryRunDailyCloudBackupAsync();
    }

    private async Task TryRunDailyDeviceBackupAsync()
    {
        string? tempDbPath = null;
        try
        {
            await _appStartupService.InitializeAppAsync();
            string lastDeviceDay = BackupSyncPreferences.GetLastDeviceBackupDay();
            string lastDeviceFingerprint = BackupSyncPreferences.GetLastDeviceBackupFingerprint();

            (string TempDbPath, string DataFingerprint)? prep = await Task.Run(async () =>
                await _cloudSyncService.PrepareAutoDeviceBackupIfDueAsync(
                    FileSystem.CacheDirectory,
                    lastDeviceDay,
                    lastDeviceFingerprint));

            if (prep is null)
            {
                return;
            }

            tempDbPath = prep.Value.TempDbPath;
            string savedLocation = await Helpers.PlatformPdfExporter.SaveDatabaseBackupToDownloadsAsync(tempDbPath);
            BackupSyncPreferences.MarkDeviceBackupSucceeded(prep.Value.DataFingerprint);
            Debug.WriteLine($"تم تحديث النسخة اليومية في مجلد التنزيلات: {savedLocation}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر حفظ النسخة اليومية في مجلد التنزيلات: {ex.Message}");
        }
        finally
        {
            if (!string.IsNullOrEmpty(tempDbPath) && File.Exists(tempDbPath))
            {
                try
                {
                    File.Delete(tempDbPath);
                }
                catch (IOException)
                {
                    // تجاهل خطأ حذف الملف المؤقت
                }
            }
        }
    }

    private async Task TryRunDailyCloudBackupAsync()
    {
        try
        {
            await _appStartupService.InitializeAppAsync();
            string lastCloudDay = BackupSyncPreferences.GetLastCloudBackupDay();
            string lastCloudFingerprint = BackupSyncPreferences.GetLastCloudBackupFingerprint();

            BackupUploadResult? result = await Task.Run(async () =>
                await _cloudSyncService.TryAutoBackupIfDueAsync(
                    FileSystem.CacheDirectory,
                    lastCloudDay,
                    lastCloudFingerprint));

            if (result is { Success: true })
            {
                BackupSyncPreferences.MarkCloudBackupSucceeded(result.UploadedAt, result.DataFingerprint);
                Debug.WriteLine($"تمت المزامنة السحابية التلقائية اليومية بنجاح: {result.FileName}");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّرت المزامنة السحابية التلقائية اليومية: {ex.Message}");
        }
    }
}
