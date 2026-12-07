using System.Text;

namespace DebtAman.Logic.Helpers;

/// <summary>
/// أداة مساعدة تحوّل الأرقام العربية والهندية والفارسية (٠-٩) إلى أرقام إنجليزية (0-9).
/// نستخدمها لضمان عرض الأرقام بوضوح بخط IBMPlexMono ولضمان دقة البحث والتحويل الرقمي على كل الأجهزة.
/// </summary>
public static class DigitNormalizer
{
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
