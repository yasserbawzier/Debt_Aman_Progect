using DebtAman.Logic.Helpers;
using Xunit;

namespace DebtAman.Tests;

/// <summary>
/// اختبارات تطبيع الأرقام العربية/الفارسية وتنسيق فواصل الآلاف وتحليل المبالغ المالية.
/// </summary>
public class DigitNormalizerTests
{
    [Theory]
    [InlineData("١٢٣٤٥", "12345")]
    [InlineData("۰۱۲۳۴۵۶۷۸۹", "0123456789")]
    [InlineData("736664065", "736664065")]
    [InlineData("", "")]
    public void NormalizeToEnglishDigits_ConvertsArabicAndPersianDigits(string input, string expected)
    {
        Assert.Equal(expected, DigitNormalizer.NormalizeToEnglishDigits(input));
    }

    [Theory]
    [InlineData("355", "355")]
    [InlineData("3554", "3,554")]
    [InlineData("150000", "150,000")]
    [InlineData("1250000", "1,250,000")]
    [InlineData("١٥٠٠٠٠", "150,000")]
    [InlineData("0", "0")]
    [InlineData("05", "5")]
    [InlineData("000", "0")]
    [InlineData("0000000000005", "5")]
    [InlineData("150.50", "150")]
    [InlineData("1,500.00", "1,500")]
    [InlineData("١٥٠٫٥٠", "150")]
    [InlineData("", "")]
    public void FormatAmountWithCommas_FormatsCorrectly(string input, string expected)
    {
        Assert.Equal(expected, DigitNormalizer.FormatAmountWithCommas(input));
    }

    [Theory]
    [InlineData("150,000", true, 150000)]
    [InlineData("3,554", true, 3554)]
    [InlineData("١٥٠٬٠٠٠", true, 150000)]
    [InlineData("0", true, 0)]
    [InlineData("", false, 0)]
    [InlineData("abc", false, 0)]
    public void TryParseAmount_ParsesFormattedAndUnformattedValues(string input, bool expectedSuccess, decimal expectedAmount)
    {
        bool parsed = DigitNormalizer.TryParseAmount(input, out decimal amount);

        Assert.Equal(expectedSuccess, parsed);
        Assert.Equal(expectedAmount, amount);
    }
}
