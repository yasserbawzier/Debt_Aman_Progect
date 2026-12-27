namespace DebtAman.Logic.Helpers;

/// <summary>
/// مصدر موحّد لعملة التطبيق النشطة (ريال يمني ر.ي أو ريال سعودي ر.س)
/// لتجنب تكرار رمز العملة الثابت عبر الخدمات والواجهات وملفات PDF ورسائل الواتساب.
/// </summary>
public static class CurrencyHelper
{
    public const string YemeniRialCode = "YER";
    public const string SaudiRiyalCode = "SAR";

    public const string YemeniRialSymbol = "ر.ي";
    public const string SaudiRiyalSymbol = "ر.س";

    private static volatile string _currentCode = YemeniRialCode;

    /// <summary>رمز العملة النشطة حاليًا (YER أو SAR).</summary>
    public static string CurrentCode => _currentCode;

    /// <summary>هل العملة النشطة هي الريال السعودي.</summary>
    public static bool IsSaudiRiyal => string.Equals(_currentCode, SaudiRiyalCode, StringComparison.OrdinalIgnoreCase);

    /// <summary>الاختصار القصير للعملة النشطة (ر.ي أو ر.س).</summary>
    public static string Symbol => IsSaudiRiyal ? SaudiRiyalSymbol : YemeniRialSymbol;

    /// <summary>الاسم العربي الكامل للعملة النشطة.</summary>
    public static string DisplayName => IsSaudiRiyal ? "ريال سعودي" : "ريال يمني";

    /// <summary>
    /// يضبط العملة النشطة على مستوى التطبيق (يقبل YER أو SAR، وأي قيمة أخرى ترجع إلى YER).
    /// </summary>
    public static void SetCurrency(string? currencyCode)
    {
        _currentCode = string.Equals(currencyCode?.Trim(), SaudiRiyalCode, StringComparison.OrdinalIgnoreCase)
            ? SaudiRiyalCode
            : YemeniRialCode;
    }

    /// <summary>
    /// يوحّد رمز العملة داخل القوالب النصية ليتطابق مع العملة النشطة حاليًا في الاتجاهين (ر.ي ↔ ر.س).
    /// </summary>
    public static string ApplyActiveSymbol(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        return IsSaudiRiyal
            ? text.Replace(YemeniRialSymbol, SaudiRiyalSymbol, StringComparison.Ordinal)
            : text.Replace(SaudiRiyalSymbol, YemeniRialSymbol, StringComparison.Ordinal);
    }
}
