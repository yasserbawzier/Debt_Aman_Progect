using System.Globalization;
using System.Text;

namespace DebtAman.Logic.Helpers;

/// <summary>
/// أداة مساعدة تحوّل الأرقام العربية والهندية والفارسية (٠-٩) إلى أرقام إنجليزية (0-9)
/// وتنسّق وتحلّل المبالغ المالية بفواصل الآلاف بدقة وأمان.
/// </summary>
public static class DigitNormalizer
{
    // الحد الأقصى لعدد خانات المبلغ المالي (حتى 999 مليار) لمنع تجاوز سعة decimal.
    private const int MaxAmountDigits = 12;

    // عدد الخانات بين كل فاصلة آلاف وأخرى.
    private const int ThousandsGroupSize = 3;

    // رمز فاصلة الآلاف المعتمد في العرض.
    private const char ThousandsSeparator = ',';

    /// <summary>
    /// يحوّل أي رقم عربي هندي أو فارسي داخل النص إلى مقابله الإنجليزي (0-9).
    /// </summary>
    /// <param name="input">النص المدخل من المستخدم.</param>
    /// <returns>النص بعد تحويل الأرقام إلى إنجليزية مع بقاء باقي الأحرف كما هي.</returns>
    public static string NormalizeToEnglishDigits(string? input)
    {
        // إذا كان النص فارغًا نرجع نصًا فارغًا مباشرة.
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        // نمر على كل حرف ونستبدل الأرقام العربية/الفارسية فقط.
        var builder = new StringBuilder(input.Length);
        foreach (char character in input)
        {
            builder.Append(ConvertDigitIfNeeded(character));
        }

        return builder.ToString();
    }

    // رموز الفاصلة العشرية (الإنجليزية والعربية) لتجاهل الكسور عند لصق مبلغ مالي مثل 150.50.
    private const char EnglishDecimalPoint = '.';
    private const char ArabicDecimalSeparator = '\u066B';

    /// <summary>
    /// يستخرج الأرقام الإنجليزية الصافية فقط من نص المبلغ، ويتجاهل الجزء العشري بعد النقطة (مثل 150.50 ← 150)
    /// ويزيل الأصفار الزائدة في البداية قبل تطبيق الحد الأقصى للخانات.
    /// </summary>
    /// <param name="input">النص المدخل وقد يحتوي على فواصل أو أرقام عربية أو كسر عشري.</param>
    /// <returns>سلسلة أرقام صافية (0-9) جاهزة للتنسيق أو التحويل الرقمي.</returns>
    public static string ExtractAmountDigits(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        // نحوّل الأرقام العربية/الفارسية ونأخذ الجزء الصحيح فقط قبل الفاصلة العشرية لمنع تضاعف المبلغ 100 مرة عند اللصق.
        string normalized = NormalizeToEnglishDigits(input);
        string integerPart = StripDecimalFraction(normalized);
        string allDigits = KeepAsciiDigits(integerPart);
        string trimmed = TrimLeadingZeros(allDigits);

        return trimmed.Length > MaxAmountDigits ? trimmed[..MaxAmountDigits] : trimmed;
    }

    /// <summary>
    /// ينسّق المبلغ المالي بإضافة فاصلة آلاف كل 3 أرقام من اليمين (مثل 150000 إلى 150,000).
    /// </summary>
    /// <param name="input">نص المبلغ المدخل من المستخدم.</param>
    /// <returns>المبلغ منسّقًا بفواصل الآلاف بدون أخطاء أو استثناءات.</returns>
    public static string FormatAmountWithCommas(string? input)
    {
        string digits = ExtractAmountDigits(input);
        if (digits.Length <= ThousandsGroupSize)
        {
            return digits;
        }

        return InsertThousandsSeparators(digits);
    }

    /// <summary>
    /// يحوّل نص المبلغ المالي (سواء كان بفواصل آلاف مثل 150,000 أو بدونها) إلى decimal بأمان.
    /// </summary>
    /// <param name="rawText">النص المكتوب داخل حقل المبلغ.</param>
    /// <param name="amount">القيمة الرقمية الناتجة عند النجاح.</param>
    /// <returns>true إذا كان النص يمثل مبلغًا صحيحًا، وfalse خلاف ذلك.</returns>
    public static bool TryParseAmount(string? rawText, out decimal amount)
    {
        string digits = ExtractAmountDigits(rawText);
        if (string.IsNullOrEmpty(digits))
        {
            amount = 0m;
            return false;
        }

        return decimal.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out amount);
    }

    /// <summary>
    /// يزيل الجزء العشري بعد أول نقطة (.) أو فاصلة عشرية عربية (٫) عند لصق مبلغ مالي.
    /// </summary>
    private static string StripDecimalFraction(string text)
    {
        int decimalIndex = text.IndexOfAny([EnglishDecimalPoint, ArabicDecimalSeparator]);
        return decimalIndex >= 0 ? text[..decimalIndex] : text;
    }

    /// <summary>
    /// يحتفظ بالأرقام الإنجليزية فقط (0-9) من النص الممرّر.
    /// </summary>
    private static string KeepAsciiDigits(string normalized)
    {
        var builder = new StringBuilder(normalized.Length);
        foreach (char character in normalized)
        {
            if (char.IsAsciiDigit(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// يزيل الأصفار غير المؤثرة في بداية الرقم ويُبقي صفرًا واحدًا إذا كان الرقم كله أصفارًا.
    /// </summary>
    private static string TrimLeadingZeros(string digits)
    {
        if (digits.Length <= 1)
        {
            return digits;
        }

        string trimmed = digits.TrimStart('0');
        return trimmed.Length == 0 ? "0" : trimmed;
    }

    /// <summary>
    /// يُدرج فاصلة الآلاف بين كل ثلاث خانات ابتداءً من يمين الرقم.
    /// </summary>
    private static string InsertThousandsSeparators(string digits)
    {
        int separatorCount = (digits.Length - 1) / ThousandsGroupSize;
        var builder = new StringBuilder(digits.Length + separatorCount);

        for (int index = 0; index < digits.Length; index++)
        {
            // نضيف فاصلة قبل الخانة إذا بقي بعدها مضاعف للعدد 3 ولم نكن في أول خانة.
            int remaining = digits.Length - index;
            if (index > 0 && remaining % ThousandsGroupSize == 0)
            {
                builder.Append(ThousandsSeparator);
            }

            builder.Append(digits[index]);
        }

        return builder.ToString();
    }

    /// <summary>
    /// يحوّل حرفًا واحدًا إذا كان رقمًا عربيًا هنديًا أو فارسيًا، ويترك غير ذلك دون تغيير.
    /// </summary>
    private static char ConvertDigitIfNeeded(char character)
    {
        // نطاق الأرقام العربية الهندية (٠ إلى ٩).
        if (character >= '\u0660' && character <= '\u0669')
        {
            return (char)('0' + (character - '\u0660'));
        }

        // نطاق الأرقام الفارسية (۰ إلى ۹).
        if (character >= '\u06F0' && character <= '\u06F9')
        {
            return (char)('0' + (character - '\u06F0'));
        }

        // أي حرف آخر يُترك كما هو.
        return character;
    }
}
