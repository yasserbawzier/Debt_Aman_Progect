using DebtAman.Logic.Helpers;

namespace Debt_Aman_Project.Helpers;

/// <summary>
/// يدير إعدادات الميزات الاختيارية في التطبيق (مثل تفعيل قسم الموردين، اختيار العملة، وعرض الشرح الترحيبي لأول استخدام)
/// بمفاتيح موحّدة في Preferences عبر جميع الشاشات.
/// </summary>
public static class AppFeaturePreferences
{
    private const string SuppliersEnabledKey = "feature_suppliers_enabled";
    private const string WelcomeGuideSeenKey = "onboarding_welcome_guide_seen";
    private const string CurrencyCodeKey = "app_currency_code";

    /// <summary>
    /// هل قسم الموردين (التبويب، الفلاتر، القوالب، وقسم الموردين في التقرير) مفعّل في الواجهة أم مخفي للتبسيط.
    /// </summary>
    public static bool IsSuppliersEnabled
    {
        get => Preferences.Default.Get(SuppliersEnabledKey, false);
        set => Preferences.Default.Set(SuppliersEnabledKey, value);
    }

    /// <summary>
    /// رمز العملة المختارة للتطبيق (YER للريال اليمني افتراضيًا، أو SAR للريال السعودي).
    /// </summary>
    public static string CurrencyCode
    {
        get => Preferences.Default.Get(CurrencyCodeKey, CurrencyHelper.YemeniRialCode);
        set
        {
            CurrencyHelper.SetCurrency(value);
            Preferences.Default.Set(CurrencyCodeKey, CurrencyHelper.CurrentCode);
        }
    }

    /// <summary>
    /// يزامن العملة المحفوظة في Preferences مع CurrencyHelper عند بدء تشغيل التطبيق.
    /// </summary>
    public static void InitializeCurrency()
    {
        CurrencyHelper.SetCurrency(CurrencyCode);
    }

    /// <summary>
    /// هل شاهد التاجر الشرح الترحيبي السريع عند أول استخدام للتطبيق.
    /// </summary>
    public static bool HasSeenWelcomeGuide
    {
        get => Preferences.Default.Get(WelcomeGuideSeenKey, false);
        set => Preferences.Default.Set(WelcomeGuideSeenKey, value);
    }
}
