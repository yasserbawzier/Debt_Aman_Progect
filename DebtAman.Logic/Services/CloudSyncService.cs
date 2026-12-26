using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DebtAman.Data.Models;
using DebtAman.Data.Repositories;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Models;

namespace DebtAman.Logic.Services;

/// <summary>
/// خدمة طبقة المنطق المسؤولة عن المزامنة السحابية مع Google Apps Script:
/// تسجيل المتجر وفحص الاشتراك في Google Sheets، وضغط ورفع النسخة الاحتياطية (.zip) إلى Google Drive.
/// </summary>
public class CloudSyncService
{
    // إعدادات الرابط والمفتاح السري ومهل الانتظار.
    private readonly CloudSyncOptions _options;

    // خدمة المتجر للتحقق من كلمة المرور وإنشاء النسخة الاحتياطية الآمنة.
    private readonly StoreService _storeService;

    // مستودع جدول الاشتراكات المحلي للعمل أوفلاين عند انقطاع الإنترنت.
    private readonly SubscriptionRepository _subscriptionRepository;

    // عميل HTTP المشترك للتواصل مع رابط Google Apps Script.
    private readonly HttpClient _httpClient;

    // قفل لمنع تداخل المزامنة السحابية التلقائية اليومية مع المزامنة اليدوية في نفس اللحظة.
    private readonly SemaphoreSlim _backupLock = new(1, 1);

    // ثوابت أسماء الأوامر والخطط المطابقة للسكربت بدون نصوص سحرية.
    private const string ActionRegisterStore = "registerStore";
    private const string ActionCheckSubscription = "checkSubscription";
    private const string ActionUploadBackup = "uploadBackup";
    private const string ActionLogoutStore = "logoutStore";
    private const string ReasonDeviceMismatch = "device_mismatch";
    private const string ReasonExpired = "expired";
    private const string TrialPlanName = "Trial";
    private const string SupportContactPhone = "736664065";

    /// <summary>
    /// حدث يُطلق عند اكتشاف اختلاف الجهاز أو انتهاء/إيقاف الاشتراك (مثل تساوي تاريخ البدء مع الانتهاء) لإغلاق التطبيق فورًا.
    /// </summary>
    public event EventHandler<string>? DeviceMismatchDetected;
    private const string ZipExtension = "zip";
    private const string BackupDbEntryName = "debt_aman.db";
    private const string DateFormat = "yyyy-MM-dd";
    private const int DefaultTrialDays = 30;
    private const int ExpiringSoonThresholdDays = 5;

    // خيارات تحليل JSON (لم نعد نحتاج Reflection بفضل Utf8JsonWriter و JsonDocument).

    /// <summary>
    /// يهيئ خدمة المزامنة السحابية بجميع اعتمادياتها عبر Dependency Injection.
    /// </summary>
    public CloudSyncService(
        CloudSyncOptions options,
        StoreService storeService,
        SubscriptionRepository subscriptionRepository,
        HttpClient httpClient)
    {
        // نحفظ مراجع الإعدادات والخدمات المحقونة.
        _options = options;
        _storeService = storeService;
        _subscriptionRepository = subscriptionRepository;
        _httpClient = httpClient;
    }

    /// <summary>
    /// يسجّل حساب متجر جديد؛ يشترط توفر الإنترنت للتحقق من عدم تكرار رقم المتجر في Google Sheets
    /// وتوثيق الفترة التجريبية قبل حفظ الحساب محليًا.
    /// </summary>
    public async Task<SubscriptionCheckResult> RegisterStoreWithSyncAsync(
        string storeName,
        string storePhone,
        string password,
        string deviceId,
        bool privacyPolicyAccepted = true)
    {
        // 1. نجهّز كائن المتجر الجديد بعد التحقق من المدخلات والموافقة على سياسة الخصوصية وتشفير كلمة المرور.
        Store newStore = await _storeService.PrepareNewStoreAsync(storeName, storePhone, password, privacyPolicyAccepted);

        // 2. نرسل طلب التسجيل أونلاين إلى Google Sheets للتحقق من عدم تكرار رقم المتجر.
        ScriptSubscriptionResponse? serverResponse = await TrySendSubscriptionRequestAsync(
            ActionRegisterStore, newStore, deviceId);

        // 3. نمنع إنشاء الحساب إذا لم يتوفر اتصال بالإنترنت أو تعذّر الوصول للخادم.
        if (serverResponse is null)
        {
            throw new InvalidOperationException("يتطلب إنشاء حساب متجر جديد اتصالاً بالإنترنت . يرجى الاتصال بالإنترنت والمحاولة مجددًا.");
        }

        // 4. إذا رفض الخادم الطلب بسبب خطأ عام (مثل مفتاح سري غير مطابق).
        if (!serverResponse.Ok)
        {
            throw new InvalidOperationException("تعذّر إتمام التسجيل لدى الخادم حاليًا. يرجى المحاولة مرة أخرى.");
        }

        // 5. إذا رد الخادم برفض التسجيل (مثل تكرار رقم الهاتف) نمنع الحفظ ونعرض الرسالة.
        if (!serverResponse.IsAllowed)
        {
            string message = !string.IsNullOrWhiteSpace(serverResponse.Error)
                ? serverResponse.Error
                : MapReasonToArabicMessage(serverResponse.Reason);
            throw new InvalidOperationException(message);
        }

        // 6. بعد موافقة الخادم نحفظ المتجر محليًا في جدول Stores ونحفظ اشتراكه التجريبي.
        await _storeService.SaveStoreAsync(newStore);
        return await SaveInitialSubscriptionAsync(serverResponse);
    }

    /// <summary>
    /// يتحقق من كلمة المرور والاشتراك محليًا بشكل فوري (أوفلاين أولاً)،
    /// ثم يزامن حالة الاشتراك مع Google Sheets في الخلفية دون تأخير دخول التاجر.
    /// </summary>
    public async Task<SubscriptionCheckResult> LoginWithSubscriptionCheckAsync(
        string? enteredStorePhone,
        string password,
        string deviceId)
    {
        // 1. نتحقق أولاً من صحة كلمة المرور محليًا بشكل فوري.
        Store store = await _storeService.LoginAsync(enteredStorePhone, password);

        // 2. نفحص سجل الاشتراك المحلي فورًا: إذا كان ساريًا نسمح بالدخول فورًا ونزامن الشيت في الخلفية!
        SubscriptionCheckResult? instantLocalResult = await TryFastLocalLoginAsync();
        if (instantLocalResult is not null)
        {
            // نحدّث حالة الاشتراك من Google Sheets في الخلفية بدون أي انتظار على واجهة المستخدم.
            _ = RefreshSubscriptionInBackgroundAsync(store, deviceId);
            return instantLocalResult;
        }

        // 3. إذا كان الاشتراك المحلي منتهيًا أو موقوفًا فقط، نفحص الخادم الآن (ربما جدّدت له الإدارة).
        ScriptSubscriptionResponse? serverResponse = await TrySendSubscriptionRequestAsync(
            ActionCheckSubscription, store, deviceId);

        if (serverResponse is { Ok: true })
        {
            return await ProcessServerSubscriptionResponseAsync(serverResponse);
        }

        // 4. إذا لم يتوفر إنترنت والاشتراك المحلي منتهٍ أو موقوف، نظهر رسالة السبب الدقيقة.
        return await VerifyLocalSubscriptionOfflineAsync();
    }

    /// <summary>
    /// يجلب ملخص آخر اشتراك محفوظ محليًا لعرضه في شاشة الإعدادات.
    /// </summary>
    public async Task<SubscriptionSummary?> GetCurrentSubscriptionSummaryAsync()
    {
        Subscription? latestSub = await _subscriptionRepository.GetLatestAsync();
        return latestSub is null ? null : BuildSubscriptionSummary(latestSub);
    }

    /// <summary>
    /// يزامن حالة الاشتراك مباشرة من Google Sheets عند الضغط على «تحديث حالة الاشتراك» في الإعدادات.
    /// </summary>
    public async Task<SubscriptionSummary?> RefreshSubscriptionNowAsync(string deviceId)
    {
        Store? store = await _storeService.GetStoreAsync();
        if (store is null)
        {
            throw new InvalidOperationException("لا يوجد متجر مسجل حاليًا.");
        }

        ScriptSubscriptionResponse? serverResponse = await TrySendSubscriptionRequestAsync(
            ActionCheckSubscription, store, deviceId);

        if (serverResponse is null)
        {
            throw new InvalidOperationException("يجب عليك الاتصال بالإنترنت لتحديث حالة الاشتراك.");
        }

        if (!serverResponse.Ok)
        {
            throw new InvalidOperationException("تعذّر تحديث حالة الاشتراك من الخادم حاليًا. يرجى المحاولة لاحقًا.");
        }

        // في حالة اختلاف DeviceId لا نضيف أي سطر في جدول Subscriptions ونغلق التطبيق فورًا.
        if (!serverResponse.IsAllowed &&
            string.Equals(serverResponse.Reason, ReasonDeviceMismatch, StringComparison.OrdinalIgnoreCase))
        {
            DeviceMismatchDetected?.Invoke(this, MapReasonToArabicMessage(ReasonDeviceMismatch));
            return null;
        }

        string today = GetTodayIsoDate();
        string status = NormalizeStatus(serverResponse.Status);
        string startDate = NormalizeIsoDateOrDefault(serverResponse.StartDate, today);
        string endDate = ResolveServerEndDate(status, serverResponse.EndDate);
        bool isExpiredByDates = IsSubscriptionExpired(status, startDate, endDate, today);
        bool effectiveAllowed = serverResponse.IsAllowed && !isExpiredByDates;

        await SyncLocalSubscriptionIfChangedAsync(status, startDate, endDate, effectiveAllowed, today);

        // إذا تساوى تاريخ البدء مع الانتهاء أو أوقف/أنهى الخادم الاشتراك نغلق التطبيق ونطلب التواصل مع الدعم الفني.
        if (!effectiveAllowed)
        {
            string reason = isExpiredByDates ? ReasonExpired : serverResponse.Reason ?? ReasonExpired;
            DeviceMismatchDetected?.Invoke(this, MapReasonToArabicMessage(reason));
            return null;
        }

        return await GetCurrentSubscriptionSummaryAsync();
    }

    /// <summary>
    /// يتحقق سريعًا من سريان الاشتراك المحلي للدخول الفوري؛ يرجع null إذا كان منتهيًا أو موقوفًا أو اختلفت الساعة ليُفحص أونلاين أولًا.
    /// </summary>
    private async Task<SubscriptionCheckResult?> TryFastLocalLoginAsync()
    {
        string today = GetTodayIsoDate();
        Subscription? latestSub = await _subscriptionRepository.GetLatestAsync();

        // إذا لم يوجد أي سجل اشتراك سابق (متجر قديم قبل إضافة الاشتراكات) ننشئ له فترة تجريبية محلية.
        if (latestSub is null)
        {
            string endDate = GetOffsetIsoDate(DefaultTrialDays);
            await SaveLocalSubscriptionAsync(TrialPlanName, today, endDate, true, today);
            return new SubscriptionCheckResult { IsAllowed = true, IsFromServer = false, Status = TrialPlanName, StartDate = today, EndDate = endDate };
        }

        // إذا كان تاريخ الجهاز أقدم من آخر فحص مسجل نرجع null للتحقق من الخادم أونلاين أولًا بدل قفل المستخدم المتصل بالإنترنت.
        string lastCheckDate = NormalizeIsoDate(latestSub.LastCheckDate);
        if (!string.IsNullOrWhiteSpace(lastCheckDate) &&
            string.CompareOrdinal(today, lastCheckDate) < 0)
        {
            return null;
        }

        // إذا كان الحساب موقوفًا أو منتهي الصلاحية محليًا (بما في ذلك تساوي تاريخ البدء مع الانتهاء)، نرجع null ليفحص الخادم.
        bool isExpired = IsSubscriptionExpired(latestSub.PlanType, latestSub.StartDate, latestSub.EndDate, today);
        if (!latestSub.IsActive || isExpired)
        {
            return null;
        }

        // الاشتراك سارٍ محليًا → نحدّث آخر تاريخ فتح ونسمح بالدخول الفوري!
        await _subscriptionRepository.UpdateLastCheckDateAsync(latestSub.Id, today);
        return new SubscriptionCheckResult
        {
            IsAllowed = true,
            IsFromServer = false,
            Status = latestSub.PlanType,
            StartDate = latestSub.StartDate,
            EndDate = latestSub.EndDate
        };
    }

    /// <summary>
    /// يحدّث سجل الاشتراك المحلي من Google Sheets بصمت في الخلفية بعد الدخول الفوري،
    /// ويغلق التطبيق فورًا إذا تساوى تاريخ البدء مع الانتهاء أو تم إيقاف/إنهاء الاشتراك أو تغيّر الجهاز.
    /// </summary>
    private async Task RefreshSubscriptionInBackgroundAsync(Store store, string deviceId)
    {
        try
        {
            ScriptSubscriptionResponse? serverResponse = await TrySendSubscriptionRequestAsync(
                ActionCheckSubscription, store, deviceId);

            if (serverResponse is not { Ok: true })
            {
                return;
            }

            // في حالة اختلاف DeviceId لا نضيف أي سطر في جدول Subscriptions، بل نطلق حدث الإغلاق الفوري للتطبيق.
            if (!serverResponse.IsAllowed &&
                string.Equals(serverResponse.Reason, ReasonDeviceMismatch, StringComparison.OrdinalIgnoreCase))
            {
                DeviceMismatchDetected?.Invoke(this, MapReasonToArabicMessage(ReasonDeviceMismatch));
                return;
            }

            string today = GetTodayIsoDate();
            string status = NormalizeStatus(serverResponse.Status);
            string startDate = NormalizeIsoDateOrDefault(serverResponse.StartDate, today);
            string endDate = ResolveServerEndDate(status, serverResponse.EndDate);
            bool isExpiredByDates = IsSubscriptionExpired(status, startDate, endDate, today);
            bool effectiveAllowed = serverResponse.IsAllowed && !isExpiredByDates;

            await SyncLocalSubscriptionIfChangedAsync(status, startDate, endDate, effectiveAllowed, today);

            // إذا تساوى تاريخ البدء مع تاريخ الانتهاء في الشيت أو أوقف/انتهى الاشتراك نغلق التطبيق ونطلب التواصل مع الدعم الفني.
            if (!effectiveAllowed)
            {
                string reason = isExpiredByDates ? ReasonExpired : serverResponse.Reason ?? ReasonExpired;
                DeviceMismatchDetected?.Invoke(this, MapReasonToArabicMessage(reason));
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر التحديث الخلفي للاشتراك: {ex.Message}");
        }
    }

    /// <summary>
    /// يرفع نسخة احتياطية سحابية تلقائيًا بصمت في الخلفية إذا لم تتم مزامنة اليوم بعد
    /// وبشرط حدوث تغيير فعلي في بيانات قاعدة البيانات منذ آخر رفع ناجح.
    /// يرجع null إذا تمت مزامنة اليوم مسبقًا، أو لم تتغير البيانات، أو لم يوجد متجر، أو كانت هناك مزامنة جارية.
    /// </summary>
    public async Task<BackupUploadResult?> TryAutoBackupIfDueAsync(
        string tempDirectory,
        string? lastCloudBackupDay,
        string? lastCloudBackupFingerprint = null)
    {
        string? currentFingerprint = await GetDueBackupFingerprintAsync(lastCloudBackupDay, lastCloudBackupFingerprint);
        if (string.IsNullOrEmpty(currentFingerprint))
        {
            return null;
        }

        // إذا كانت هناك عملية مزامنة جارية بالفعل نخرج فورًا دون تعطيل أي خيط.
        if (!await _backupLock.WaitAsync(0))
        {
            return null;
        }

        try
        {
            return await UploadCloudBackupCoreAsync(tempDirectory, currentFingerprint);
        }
        finally
        {
            _backupLock.Release();
        }
    }

    /// <summary>
    /// يجهّز نسخة قاعدة بيانات آمنة في مجلد مؤقت لحفظها في مجلد التنزيلات بالجوال يوميًا عند تغيّر البيانات فقط.
    /// </summary>
    public async Task<(string TempDbPath, string DataFingerprint)?> PrepareAutoDeviceBackupIfDueAsync(
        string tempDirectory,
        string? lastDeviceBackupDay,
        string? lastDeviceBackupFingerprint = null)
    {
        string? currentFingerprint = await GetDueBackupFingerprintAsync(lastDeviceBackupDay, lastDeviceBackupFingerprint);
        if (string.IsNullOrEmpty(currentFingerprint))
        {
            return null;
        }

        if (!await _backupLock.WaitAsync(0))
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(tempDirectory);
            string tempDbPath = Path.Combine(tempDirectory, $"device_backup_{Guid.NewGuid():N}.db");
            await _storeService.CreateLocalBackupAsync(tempDbPath);
            return (tempDbPath, currentFingerprint);
        }
        finally
        {
            _backupLock.Release();
        }
    }

    /// <summary>
    /// يفحص هل حان موعد النسخ اليومي وهل تغيّرت بصمة البيانات عن آخر نسخة، ويعيد البصمة الحالية إذا وجب التنفيذ.
    /// </summary>
    private async Task<string?> GetDueBackupFingerprintAsync(string? lastBackupDay, string? lastBackupFingerprint)
    {
        string today = GetTodayIsoDate();
        if (string.Equals(lastBackupDay, today, StringComparison.Ordinal))
        {
            return null;
        }

        if (!await _storeService.HasRegisteredStoreAsync())
        {
            return null;
        }

        // نتحقق أولًا هل تغيّرت بيانات العملاء أو الفواتير أو السندات أو المتجر منذ آخر نسخة ناجحة.
        string currentFingerprint = await _storeService.GetBusinessDataFingerprintAsync();
        if (!string.IsNullOrWhiteSpace(lastBackupFingerprint) &&
            string.Equals(currentFingerprint, lastBackupFingerprint, StringComparison.Ordinal))
        {
            return null;
        }

        return currentFingerprint;
    }

    /// <summary>
    /// يأخذ نسخة احتياطية آمنة من SQLite، يضغطها بصيغة .zip، ويرفعها إلى مجلدك في Google Drive.
    /// </summary>
    public async Task<BackupUploadResult> UploadCloudBackupAsync(string tempDirectory)
    {
        await _backupLock.WaitAsync();
        try
        {
            string currentFingerprint = await _storeService.GetBusinessDataFingerprintAsync();
            return await UploadCloudBackupCoreAsync(tempDirectory, currentFingerprint);
        }
        finally
        {
            _backupLock.Release();
        }
    }

    /// <summary>
    /// المنطق الداخلي لضغط قاعدة SQLite ورفعها إلى Google Drive بعد أخذ قفل المزامنة.
    /// </summary>
    private async Task<BackupUploadResult> UploadCloudBackupCoreAsync(string tempDirectory, string dataFingerprint)
    {
        // نتأكد من وجود متجر مسجل قبل البدء بالرفع.
        Store? store = await _storeService.GetStoreAsync();
        if (store is null)
        {
            return CreateFailedBackupResult("لا يوجد حساب متجر مسجل لرفع نسخته الاحتياطية.");
        }

        // نجهّز مسارات مؤقتة آمنة لملف القاعدة وملف الضغط.
        string runId = Guid.NewGuid().ToString("N");
        string tempDbPath = Path.Combine(tempDirectory, $"backup_{runId}.db");
        string tempZipPath = Path.Combine(tempDirectory, $"backup_{runId}.zip");

        try
        {
            // ننشئ نسخة SQLite آمنة (منظّفة بـ VACUUM) ثم نضغطها بأعلى ضغط zip ونرسلها مباشرة بـ UTF-8 لتقليل استهلاك الذاكرة.
            await _storeService.CreateLocalBackupAsync(tempDbPath);
            CompressDatabaseFile(tempDbPath, tempZipPath);
            byte[] zipBytes = await File.ReadAllBytesAsync(tempZipPath);

            // نرسل النسخة المضغوطة إلى سكربت Google Drive ونقرأ النتيجة ونرفق بصمة البيانات.
            BackupUploadResult result = await SendBackupPayloadAsync(store, zipBytes);
            if (result.Success)
            {
                result.DataFingerprint = dataFingerprint;
            }

            return result;
        }
        catch (TaskCanceledException)
        {
            return CreateFailedBackupResult("يجب عليك الاتصال بالإنترنت لمزامنة قاعدة البيانات (انتهت مهلة الاتصال).");
        }
        catch (HttpRequestException)
        {
            return CreateFailedBackupResult("يجب عليك الاتصال بالإنترنت لمزامنة قاعدة البيانات ورفعها إلى Drive.");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"فشل رفع النسخة السحابية: {ex}");
            return CreateFailedBackupResult("تعذّر تجهيز أو رفع النسخة الاحتياطية حاليًا. تأكد من الاتصال بالإنترنت وحاول مرة أخرى.");
        }
        finally
        {
            // نحذف الملفات المؤقتة دائمًا حتى لا تستهلك مساحة الجهاز.
            DeleteFileQuietly(tempDbPath);
            DeleteFileQuietly(tempZipPath);
        }
    }

    /// <summary>
    /// يرفع نسخة احتياطية مضغوطة من قاعدة البيانات إلى Google Drive أولاً؛
    /// وإذا نجح الرفع فقط يحذف جميع بيانات قاعدة البيانات والحساب من هذا الجهاز.
    /// </summary>
    public async Task DeleteAccountAfterCloudBackupAsync(string tempDirectory)
    {
        // 1. نتحقق من وجود متجر مسجل قبل البدء.
        Store? store = await _storeService.GetStoreAsync();
        if (store is null)
        {
            throw new InvalidOperationException("لا يوجد حساب متجر مسجل لحذفه.");
        }

        // 2. نرفع نسخة قاعدة البيانات إلى Google Drive أولاً؛ لا نحذف أي شيء إذا فشل الرفع أو انقطع الإنترنت.
        BackupUploadResult backupResult = await UploadCloudBackupAsync(tempDirectory);
        if (!backupResult.Success)
        {
            string reason = !string.IsNullOrWhiteSpace(backupResult.ErrorMessage)
                ? backupResult.ErrorMessage
                : "يجب عليك الاتصال بالإنترنت لمزامنة قاعدة البيانات ورفعها أولاً ثم حذف الحساب.";
            throw new InvalidOperationException(reason);
        }

        // 3. نُعلم السكربت بتفريغ DeviceId لهذا الجهاز بعد حفظ النسخة السحابية (بأفضل محاولة دون تعطيل الحذف).
        await TryNotifyStoreUnlinkAsync(store);

        // 4. بعد التأكد من وصول النسخة إلى Google Drive نحذف جميع البيانات المحلية نهائيًا.
        await _storeService.ClearAllLocalDataAsync();
    }

    /// <summary>
    /// يرسل إشعار فك ارتباط الجهاز (logoutStore) بعد رفع النسخة عند حذف الحساب لتمكين الاستعادة على جهاز جديد.
    /// </summary>
    private async Task TryNotifyStoreUnlinkAsync(Store store)
    {
        if (string.IsNullOrWhiteSpace(_options.WebAppUrl))
        {
            return;
        }

        try
        {
            var payload = new Dictionary<string, string>
            {
                ["secret"] = _options.SecretKey,
                ["action"] = ActionLogoutStore,
                ["storeId"] = store.Id,
                ["phone"] = store.StorePhone
            };

            await PostJsonAsync(payload, _options.RequestTimeoutSeconds);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر إرسال إشعار فك ارتباط الجهاز عند الحذف: {ex.Message}");
        }
    }

    /// <summary>
    /// يحفظ الاشتراك الابتدائي محليًا سواء جاء من الخادم أو كفترة تجريبية محلية أوفلاين.
    /// </summary>
    private async Task<SubscriptionCheckResult> SaveInitialSubscriptionAsync(ScriptSubscriptionResponse? serverResponse)
    {
        string today = GetTodayIsoDate();
        bool isFromServer = serverResponse is { Ok: true, IsAllowed: true };

        string status = isFromServer ? NormalizeStatus(serverResponse!.Status) : TrialPlanName;
        string startDate = isFromServer ? NormalizeIsoDateOrDefault(serverResponse!.StartDate, today) : today;
        string endDate = IsLifetimePlan(status)
            ? string.Empty
            : (isFromServer && !string.IsNullOrWhiteSpace(serverResponse!.EndDate)
                ? NormalizeIsoDate(serverResponse.EndDate)
                : GetOffsetIsoDate(DefaultTrialDays));

        await SaveLocalSubscriptionAsync(status, startDate, endDate, true, today);

        return new SubscriptionCheckResult
        {
            IsAllowed = true,
            IsFromServer = isFromServer,
            Status = status,
            StartDate = startDate,
            EndDate = endDate
        };
    }

    /// <summary>
    /// يحدّث جدول الاشتراكات المحلي برد الخادم ويمنع الدخول إذا كان الاشتراك منتهيًا أو موقوفًا
    /// أو تساوى تاريخ البدء مع تاريخ الانتهاء في Google Sheets.
    /// </summary>
    private async Task<SubscriptionCheckResult> ProcessServerSubscriptionResponseAsync(ScriptSubscriptionResponse response)
    {
        // في حالة اختلاف DeviceId نمنع الدخول ونغلق بدون إضافة أو تعديل أي سطر في جدول Subscriptions.
        if (!response.IsAllowed &&
            string.Equals(response.Reason, ReasonDeviceMismatch, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(MapReasonToArabicMessage(ReasonDeviceMismatch));
        }

        string today = GetTodayIsoDate();
        string status = NormalizeStatus(response.Status);
        string startDate = NormalizeIsoDateOrDefault(response.StartDate, today);
        string endDate = ResolveServerEndDate(status, response.EndDate);
        bool isExpiredByDates = IsSubscriptionExpired(status, startDate, endDate, today);
        bool effectiveAllowed = response.IsAllowed && !isExpiredByDates;

        // نضيف سطرًا جديدًا فقط إذا تغيّرت بيانات الاشتراك فعليًا، وإلا نحدّث تاريخ آخر فحص فقط.
        await SyncLocalSubscriptionIfChangedAsync(status, startDate, endDate, effectiveAllowed, today);

        if (!effectiveAllowed)
        {
            string reason = isExpiredByDates ? ReasonExpired : response.Reason ?? ReasonExpired;
            throw new InvalidOperationException(MapReasonToArabicMessage(reason));
        }

        return new SubscriptionCheckResult
        {
            IsAllowed = true,
            IsFromServer = true,
            Status = status,
            StartDate = startDate,
            EndDate = endDate
        };
    }

    /// <summary>
    /// يفحص الاشتراك المحفوظ محليًا عند انقطاع الإنترنت ويمنع التلاعب بساعة الجهاز.
    /// </summary>
    private async Task<SubscriptionCheckResult> VerifyLocalSubscriptionOfflineAsync()
    {
        string today = GetTodayIsoDate();
        Subscription? latestSub = await _subscriptionRepository.GetLatestAsync();

        // إذا لم يوجد سجل اشتراك محلي لمتجر قديم، ننشئ له فترة تجريبية محلية حتى يتصل بالإنترنت.
        if (latestSub is null)
        {
            string endDate = GetOffsetIsoDate(DefaultTrialDays);
            await SaveLocalSubscriptionAsync(TrialPlanName, today, endDate, true, today);
            return new SubscriptionCheckResult { IsAllowed = true, IsFromServer = false, Status = TrialPlanName, StartDate = today, EndDate = endDate };
        }

        // نمنع الدخول إذا كان الحساب موقوفًا في آخر تحديث من الخادم.
        if (!latestSub.IsActive)
        {
            throw new InvalidOperationException($"انتهى أو أُوقف اشتراك المتجر. يرجى الاتصال بالإنترنت للتحديث أو التواصل مع الدعم الفني على الرقم {SupportContactPhone}.");
        }

        // نمنع الدخول أوفلاين إذا أرجع المستخدم تاريخ الجوال للخلف قبل آخر تاريخ فتح مسجل.
        string lastCheckDate = NormalizeIsoDate(latestSub.LastCheckDate);
        if (!string.IsNullOrWhiteSpace(lastCheckDate) &&
            string.CompareOrdinal(today, lastCheckDate) < 0)
        {
            throw new InvalidOperationException("تم اكتشاف تغيير في تاريخ الجهاز للخلف. يرجى ضبط التاريخ الصحيح أو الاتصال بالإنترنت للتحديث ثم المحاولة مجددًا.");
        }

        // نمنع الدخول إذا تساوى تاريخ البدء مع الانتهاء أو تجاوز اليوم تاريخ انتهاء الاشتراك المحلي.
        if (IsSubscriptionExpired(latestSub.PlanType, latestSub.StartDate, latestSub.EndDate, today))
        {
            throw new InvalidOperationException($"انتهت صلاحية اشتراكك. يرجى الاتصال بالإنترنت للتحديث أو التواصل مع الدعم الفني على الرقم {SupportContactPhone} للاشتراك.");
        }

        // نحدّث آخر تاريخ فتح محلي ونسمح بالدخول أوفلاين.
        await _subscriptionRepository.UpdateLastCheckDateAsync(latestSub.Id, today);
        return new SubscriptionCheckResult
        {
            IsAllowed = true,
            IsFromServer = false,
            Status = latestSub.PlanType,
            StartDate = latestSub.StartDate,
            EndDate = latestSub.EndDate
        };
    }

    /// <summary>
    /// يرسل طلب registerStore أو checkSubscription إلى السكربت ويرجع null إذا تعذّر الاتصال (أوفلاين).
    /// </summary>
    private async Task<ScriptSubscriptionResponse?> TrySendSubscriptionRequestAsync(
        string action,
        Store store,
        string deviceId)
    {
        if (string.IsNullOrWhiteSpace(_options.WebAppUrl))
        {
            return null;
        }

        var payload = new Dictionary<string, string>
        {
            ["secret"] = _options.SecretKey,
            ["action"] = action,
            ["storeId"] = store.Id,
            ["storeName"] = store.StoreName,
            ["phone"] = store.StorePhone,
            ["deviceId"] = deviceId
        };

        try
        {
            string responseText = await PostJsonAsync(payload, _options.RequestTimeoutSeconds);
            return ParseSubscriptionResponse(responseText);
        }
        catch (Exception ex)
        {
            // نسجّل سبب تعذر الاتصال للتشخيص ثم نرجع null لتفعيل وضع الأوفلاين بسلاسة.
            Debug.WriteLine($"تعذّر الاتصال بخادم الاشتراكات ({action}): {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// يرسل ملف النسخة الاحتياطية المضغوط بصيغة Base64 مباشرة داخل UTF-8 JSON لتفادي تضخّم الذاكرة على الجوالات الاقتصادية.
    /// </summary>
    private async Task<BackupUploadResult> SendBackupPayloadAsync(Store store, byte[] zipBytes)
    {
        if (string.IsNullOrWhiteSpace(_options.WebAppUrl))
        {
            return CreateFailedBackupResult("رابط المزامنة السحابية غير مهيأ في إعدادات التطبيق.");
        }

        int estimatedCapacity = (zipBytes.Length * 4 / 3) + 512;
        using var stream = new MemoryStream(estimatedCapacity);
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("secret", _options.SecretKey ?? string.Empty);
            writer.WriteString("action", ActionUploadBackup);
            writer.WriteString("storeId", store.Id ?? string.Empty);
            writer.WriteString("storeName", store.StoreName ?? string.Empty);
            writer.WriteString("phone", store.StorePhone ?? string.Empty);
            writer.WriteBase64String("fileBase64", zipBytes);
            writer.WriteString("extension", ZipExtension);
            writer.WriteEndObject();
        }

        string responseText = await PostUtf8JsonStreamAsync(stream, _options.BackupTimeoutSeconds);
        ScriptBackupResponse? result = ParseBackupResponse(responseText);

        if (result is null || !result.Ok)
        {
            return CreateFailedBackupResult("رفض الخادم حفظ النسخة الاحتياطية. تأكد من إعدادات السكربت وصلاحيات المجلد.");
        }

        return new BackupUploadResult
        {
            Success = true,
            FileName = result.FileName ?? string.Empty,
            UploadedAt = result.UploadedAt ?? DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
        };
    }

    /// <summary>
    /// ينفّذ طلب HTTP POST بصيغة JSON (بناء آمن تمامًا ضد IL Trimming في نسخة Release لأندرويد).
    /// </summary>
    private async Task<string> PostJsonAsync(Dictionary<string, string> payload, int timeoutSeconds)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (KeyValuePair<string, string> pair in payload)
            {
                writer.WriteString(pair.Key, pair.Value ?? string.Empty);
            }
            writer.WriteEndObject();
        }

        return await PostUtf8JsonStreamAsync(stream, timeoutSeconds);
    }

    private async Task<string> PostUtf8JsonStreamAsync(MemoryStream utf8JsonStream, int timeoutSeconds)
    {
        using var content = new ReadOnlyMemoryContent(utf8JsonStream.GetBuffer().AsMemory(0, (int)utf8JsonStream.Length));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));

        using HttpResponseMessage response = await _httpClient.PostAsync(_options.WebAppUrl, content, cts.Token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cts.Token);
    }

    /// <summary>
    /// يقرأ رد السكربت الخاص بالاشتراك باستخدام JsonDocument بدون Reflection.
    /// </summary>
    private static ScriptSubscriptionResponse? ParseSubscriptionResponse(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new ScriptSubscriptionResponse
        {
            Ok = TryGetBool(root, "ok"),
            IsAllowed = TryGetBool(root, "isAllowed"),
            Reason = TryGetString(root, "reason"),
            Status = TryGetString(root, "status"),
            StartDate = TryGetString(root, "startDate"),
            EndDate = TryGetString(root, "endDate"),
            Error = TryGetString(root, "error")
        };
    }

    /// <summary>
    /// يقرأ رد السكربت الخاص برفع النسخة الاحتياطية باستخدام JsonDocument بدون Reflection.
    /// </summary>
    private static ScriptBackupResponse? ParseBackupResponse(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new ScriptBackupResponse
        {
            Ok = TryGetBool(root, "ok"),
            FileId = TryGetString(root, "fileId"),
            FileName = TryGetString(root, "fileName"),
            UploadedAt = TryGetString(root, "uploadedAt"),
            Error = TryGetString(root, "error")
        };
    }

    private static bool TryGetBool(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out JsonElement prop) &&
               (prop.ValueKind == JsonValueKind.True || prop.ValueKind == JsonValueKind.False) &&
               prop.GetBoolean();
    }

    private static string? TryGetString(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out JsonElement prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;
    }

    /// <summary>
    /// يضيف سطرًا جديدًا في جدول Subscriptions المحلي فقط إذا تغيّر نوع الخطة أو تاريخ البداية أو النهاية أو حالة التفعيل؛
    /// أما إذا لم تتغير بيانات الاشتراك (مثل تسجيل دخول عادي أو تغيير DeviceId فقط) فيحدّث LastCheckDate دون تكرار الصفوف.
    /// </summary>
    private async Task SyncLocalSubscriptionIfChangedAsync(
        string planType,
        string startDate,
        string endDate,
        bool isActive,
        string lastCheckDate)
    {
        Subscription? latest = await _subscriptionRepository.GetLatestAsync();
        bool isSameSubscription = latest is not null &&
                                  string.Equals(latest.PlanType, planType, StringComparison.OrdinalIgnoreCase) &&
                                  string.Equals(latest.StartDate, startDate, StringComparison.Ordinal) &&
                                  string.Equals(latest.EndDate, endDate, StringComparison.Ordinal) &&
                                  latest.IsActive == isActive;

        if (isSameSubscription)
        {
            // لم تتغير تفاصيل الاشتراك -> نحدّث تاريخ آخر فحص فقط بدون إضافة سطر جديد.
            await _subscriptionRepository.UpdateLastCheckDateAsync(latest!.Id, lastCheckDate);
            return;
        }

        // تغيّرت بيانات الاشتراك (تجديد / ترقية / إيقاف / تفعيل) -> نضيف سطرًا جديدًا كآخر تحديث ونحفظ القديم كأرشيف.
        await SaveLocalSubscriptionAsync(planType, startDate, endDate, isActive, lastCheckDate);
    }

    private static string GetTodayIsoDate()
    {
        return DateTime.Today.ToString(DateFormat, CultureInfo.InvariantCulture);
    }

    private static string GetOffsetIsoDate(int daysOffset)
    {
        return DateTime.Today.AddDays(daysOffset).ToString(DateFormat, CultureInfo.InvariantCulture);
    }

    private static string NormalizeStatus(string? status)
    {
        return string.IsNullOrWhiteSpace(status) ? TrialPlanName : status.Trim();
    }

    private static string NormalizeIsoDate(string? rawDate)
    {
        return string.IsNullOrWhiteSpace(rawDate)
            ? string.Empty
            : DigitNormalizer.NormalizeToEnglishDigits(rawDate.Trim());
    }

    private static string NormalizeIsoDateOrDefault(string? rawDate, string fallbackDate)
    {
        string normalized = NormalizeIsoDate(rawDate);
        return string.IsNullOrEmpty(normalized) ? fallbackDate : normalized;
    }

    private static string ResolveServerEndDate(string status, string? rawEndDate)
    {
        if (IsLifetimePlan(status))
        {
            return string.Empty;
        }

        return NormalizeIsoDate(rawEndDate);
    }

    private static bool IsLifetimePlan(string? planType)
    {
        return string.Equals(planType?.Trim(), "Lifetime", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// يتحقق هل تساوى تاريخ البدء مع تاريخ الانتهاء (أو كان الانتهاء أقدم من البدء) لخطة غير Lifetime.
    /// </summary>
    private static bool IsStartEqualOrAfterEnd(string? startDate, string? endDate)
    {
        string normalizedStart = NormalizeIsoDate(startDate);
        string normalizedEnd = NormalizeIsoDate(endDate);
        return !string.IsNullOrEmpty(normalizedStart)
            && !string.IsNullOrEmpty(normalizedEnd)
            && string.CompareOrdinal(normalizedEnd, normalizedStart) <= 0;
    }

    /// <summary>
    /// يحدد ما إذا كان الاشتراك منتهيًا: إما بتساوي تاريخ البدء مع الانتهاء أو بتجاوز اليوم لتاريخ الانتهاء.
    /// </summary>
    private static bool IsSubscriptionExpired(string? planType, string? startDate, string? endDate, string today)
    {
        if (IsLifetimePlan(planType))
        {
            return false;
        }

        string normalizedEnd = NormalizeIsoDate(endDate);
        if (string.IsNullOrEmpty(normalizedEnd))
        {
            return false;
        }

        return IsStartEqualOrAfterEnd(startDate, normalizedEnd)
            || string.CompareOrdinal(today, normalizedEnd) > 0;
    }

    /// <summary>
    /// يحفظ سجل اشتراك جديد في جدول Subscriptions المحلي.
    /// </summary>
    private async Task SaveLocalSubscriptionAsync(
        string planType,
        string startDate,
        string endDate,
        bool isActive,
        string lastCheckDate)
    {
        var subscription = new Subscription
        {
            Id = Guid.NewGuid().ToString(),
            PlanType = planType,
            StartDate = startDate,
            EndDate = endDate,
            IsActive = isActive,
            LastCheckDate = lastCheckDate
        };

        await _subscriptionRepository.AddAsync(subscription);
    }

    /// <summary>
    /// يضغط ملف قاعدة البيانات داخل ملف .zip باستخدام مكتبة .NET المدمجة.
    /// </summary>
    private static void CompressDatabaseFile(string sourceDbPath, string destinationZipPath)
    {
        using ZipArchive archive = ZipFile.Open(destinationZipPath, ZipArchiveMode.Create);
        archive.CreateEntryFromFile(sourceDbPath, BackupDbEntryName, CompressionLevel.SmallestSize);
    }

    /// <summary>
    /// يحوّل رمز سبب المنع القادم من السكربت إلى رسالة عربية واضحة للمستخدم.
    /// </summary>
    private static string MapReasonToArabicMessage(string? reason)
    {
        return reason switch
        {
            "duplicate_phone" => "رقم الهاتف مسجل مسبقاً لمتجر آخر، يرجى استخدام رقم آخر أو استيراد نسختك الاحتياطية.",
            "suspended" => $"تم إيقاف حساب المتجر مؤقتًا من قبل الإدارة. يرجى التواصل مع الدعم الفني على الرقم {SupportContactPhone}.",
            "expired" => $"انتهت صلاحية اشتراكك. يرجى التواصل مع الدعم الفني على الرقم {SupportContactPhone} للاشتراك وتفعيل الحساب.",
            "device_mismatch" => $"هذا الحساب مربوط حاليًا بجهاز آخر. يرجى التواصل مع الدعم الفني على الرقم {SupportContactPhone} لنقل الحساب.",
            _ => $"تعذّر التحقق من صلاحية الاشتراك حاليًا. يرجى التواصل مع الدعم الفني على الرقم {SupportContactPhone}."
        };
    }

    /// <summary>
    /// يبني ملخص اشتراك جاهزًا للعرض في شاشة الإعدادات مع حساب الأيام المتبقية وحالة الباقة.
    /// </summary>
    private static SubscriptionSummary BuildSubscriptionSummary(Subscription sub)
    {
        bool isLifetime = IsLifetimePlan(sub.PlanType);
        bool isActive = sub.IsActive;
        bool isExpired = false;
        bool isExpiringSoon = false;
        string remainingText;
        string statusBadge;
        string normalizedEnd = NormalizeIsoDate(sub.EndDate);

        if (!isActive)
        {
            statusBadge = "موقوف";
            remainingText = "موقوف";
        }
        else if (isLifetime)
        {
            statusBadge = "مدى الحياة";
            remainingText = "مدى الحياة";
        }
        else if (IsStartEqualOrAfterEnd(sub.StartDate, normalizedEnd))
        {
            isExpired = true;
            statusBadge = "منتهي";
            remainingText = "منتهي";
        }
        else if (DateTime.TryParseExact(normalizedEnd, DateFormat, CultureInfo.InvariantCulture,
                     DateTimeStyles.None, out DateTime endDateValue))
        {
            int daysLeft = (endDateValue.Date - DateTime.Today).Days;
            if (daysLeft < 0)
            {
                isExpired = true;
                statusBadge = "منتهي";
                remainingText = "منتهي";
            }
            else if (daysLeft == 0)
            {
                isExpiringSoon = true;
                statusBadge = "ينتهي اليوم";
                remainingText = "ينتهي اليوم";
            }
            else if (daysLeft <= ExpiringSoonThresholdDays)
            {
                isExpiringSoon = true;
                statusBadge = "قارب على الانتهاء";
                remainingText = $"{daysLeft} يوم";
            }
            else
            {
                statusBadge = string.Equals(sub.PlanType, TrialPlanName, StringComparison.OrdinalIgnoreCase)
                    ? "تجريبي"
                    : "نشط";
                remainingText = $"{daysLeft} يوم";
            }
        }
        else
        {
            statusBadge = "نشط";
            remainingText = "غير محدد";
        }

        return new SubscriptionSummary
        {
            PlanType = sub.PlanType,
            PlanDisplayName = MapPlanDisplayName(sub.PlanType, isLifetime),
            StatusBadgeText = statusBadge,
            StartDate = string.IsNullOrWhiteSpace(sub.StartDate) ? "غير محدد" : sub.StartDate,
            EndDateDisplay = isLifetime ? "مدى الحياة" : (string.IsNullOrEmpty(normalizedEnd) ? "غير محدد" : normalizedEnd),
            RemainingDaysText = remainingText,
            IsLifetime = isLifetime,
            IsActive = isActive,
            IsExpired = isExpired,
            IsExpiringSoon = isExpiringSoon
        };
    }

    /// <summary>
    /// يحوّل اسم الخطة الإنجليزي إلى مسمى عربي واضح للعرض.
    /// </summary>
    private static string MapPlanDisplayName(string planType, bool isLifetime)
    {
        if (isLifetime)
        {
            return "اشتراك مدى الحياة";
        }

        return (planType ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "trial" => "فترة تجريبية",
            "monthly" => "اشتراك شهري",
            "yearly" => "اشتراك سنوي",
            "active" => "اشتراك نشط",
            "suspended" => "اشتراك موقوف",
            _ => string.IsNullOrWhiteSpace(planType) ? "فترة تجريبية" : planType.Trim()
        };
    }

    /// <summary>
    /// ينشئ كائن نتيجة فشل لعملية رفع النسخة السحابية.
    /// </summary>
    private static BackupUploadResult CreateFailedBackupResult(string errorMessage)
    {
        return new BackupUploadResult
        {
            Success = false,
            ErrorMessage = errorMessage
        };
    }

    /// <summary>
    /// يحذف ملفًا مؤقتًا بأمان دون تعطيل سير العملية إذا لم يكن موجودًا.
    /// </summary>
    private static void DeleteFileQuietly(string filePath)
    {
        try
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
        catch (IOException ex)
        {
            Debug.WriteLine($"تعذّر حذف الملف المؤقت {filePath}: {ex.Message}");
        }
    }

    // نموذج داخلي لقراءة رد السكربت الخاص بالتسجيل وفحص الاشتراك.
    private sealed class ScriptSubscriptionResponse
    {
        [JsonPropertyName("ok")]
        public bool Ok { get; set; }

        [JsonPropertyName("isAllowed")]
        public bool IsAllowed { get; set; }

        [JsonPropertyName("reason")]
        public string? Reason { get; set; }

        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("startDate")]
        public string? StartDate { get; set; }

        [JsonPropertyName("endDate")]
        public string? EndDate { get; set; }

        [JsonPropertyName("error")]
        public string? Error { get; set; }
    }

    // نموذج داخلي لقراءة رد السكربت الخاص برفع النسخة الاحتياطية.
    private sealed class ScriptBackupResponse
    {
        [JsonPropertyName("ok")]
        public bool Ok { get; set; }

        [JsonPropertyName("fileId")]
        public string? FileId { get; set; }

        [JsonPropertyName("fileName")]
        public string? FileName { get; set; }

        [JsonPropertyName("uploadedAt")]
        public string? UploadedAt { get; set; }

        [JsonPropertyName("error")]
        public string? Error { get; set; }
    }
}
