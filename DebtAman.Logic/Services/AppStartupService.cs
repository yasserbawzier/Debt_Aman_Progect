using DebtAman.Data.Database;

namespace DebtAman.Logic.Services;

/// <summary>
/// خدمة طبقة المنطق المسؤولة عن خطوات بدء تشغيل التطبيق.
/// تضمن تنفيذ تهيئة قاعدة البيانات مرة واحدة فقط في الجلسة دون تجميد واجهة المستخدم.
/// </summary>
public class AppStartupService
{
    // مرجع مُهيّئ قاعدة البيانات من طبقة البيانات المحقون عبر الـ Constructor.
    private readonly DatabaseInitializer _databaseInitializer;

    // قفل يمنع تداخل استدعاءين للتهيئة في نفس اللحظة عند إقلاع التطبيق.
    private readonly SemaphoreSlim _initializationLock = new(1, 1);

    // علم يحفظ أن الجداول والفهارس تم التحقق منها بالفعل في هذه الجلسة.
    private bool _isInitialized;

    /// <summary>
    /// يهيئ خدمة بدء التشغيل بمُهيّئ قاعدة البيانات.
    /// </summary>
    /// <param name="databaseInitializer">كلاس إنشاء جداول قاعدة البيانات في طبقة البيانات.</param>
    public AppStartupService(DatabaseInitializer databaseInitializer)
    {
        // نحفظ مرجع مُهيّئ قاعدة البيانات لتشغيله عند بدء التطبيق.
        _databaseInitializer = databaseInitializer;
    }

    /// <summary>
    /// ينفّذ تهيئة قاعدة البيانات مرة واحدة فقط على خيط خلفي حتى لا يتجمد التنقل بين الصفحات.
    /// </summary>
    public async Task InitializeAppAsync()
    {
        // إذا تمت التهيئة مسبقًا نخرج فورًا بدون أي عملية قرص أو معاملة SQLite.
        if (_isInitialized)
        {
            return;
        }

        await _initializationLock.WaitAsync();
        try
        {
            // نعيد الفحص داخل القفل لمنع التكرار عند الإقلاع المتزامن.
            if (_isInitialized)
            {
                return;
            }

            // ننفّذ تهيئة الجداول والفهارس على خيط خلفي لبقاء الواجهة سلسة 100%.
            await Task.Run(() => _databaseInitializer.InitializeAsync());
            _isInitialized = true;
        }
        finally
        {
            _initializationLock.Release();
        }
    }
}
