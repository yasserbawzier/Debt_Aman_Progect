using System.Diagnostics;

namespace Debt_Aman_Project.Helpers;

/// <summary>
/// أداة مساعدة تحمي أحداث الواجهة غير المتزامنة (async void) والتنقل بين الصفحات
/// من الاستثناءات غير المعالجة والضغط السريع المتكرر حتى لا يُغلق التطبيق فجأة.
/// </summary>
public static class SafeUiHelper
{
    // يمنع تداخل عمليتي تنقل Shell متزامنتين عند الضغط السريع مرتين.
    private static bool _isShellNavigating;

    /// <summary>
    /// ينفّذ مهمة واجهة غير متزامنة داخل حماية شاملة من الاستثناءات مع تسجيل الخطأ وعرض تنبيه عربي اختياري.
    /// </summary>
    public static async Task RunSafeAsync(
        Func<Task> action,
        string context,
        Page? alertPage = null,
        string? errorMessage = null)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[{context}] خطأ غير متوقع: {ex}");

            if (alertPage is not null && !string.IsNullOrWhiteSpace(errorMessage))
            {
                await TryDisplayAlertAsync(alertPage, "تنبيه", errorMessage);
            }
        }
    }

    /// <summary>
    /// ينقل المستخدم إلى مسار Shell بأمان مع منع التداخل عند الضغط المتكرر والتحقق من جاهزية Shell.Current.
    /// </summary>
    public static async Task GoToRouteSafeAsync(string route, bool animate = false)
    {
        if (_isShellNavigating || Shell.Current is null)
        {
            return;
        }

        _isShellNavigating = true;
        try
        {
            await Shell.Current.GoToAsync(route, animate);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Navigation:{route}] تعذّر التنقل: {ex.Message}");
        }
        finally
        {
            _isShellNavigating = false;
        }
    }

    /// <summary>
    /// يعرض نافذة تنبيه بأمان دون رمي استثناء إذا كانت الصفحة قد أُغلقت أثناء التنفيذ.
    /// </summary>
    private static async Task TryDisplayAlertAsync(Page page, string title, string message)
    {
        try
        {
            await page.DisplayAlertAsync(title, message, "حسناً");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Alert] تعذّر عرض رسالة التنبيه: {ex.Message}");
        }
    }
}
