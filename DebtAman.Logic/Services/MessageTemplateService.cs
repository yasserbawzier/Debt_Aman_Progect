using DebtAman.Data.Models;

namespace DebtAman.Logic.Services;

/// <summary>
/// خدمة طبقة المنطق المسؤولة عن قوالب رسائل واتساب وSMS واستبدال متغيراتها بالبيانات الحقيقية.
/// تُعد المصدر الموحّد للنصوص الافتراضية وأسماء المتغيرات في كامل التطبيق.
/// </summary>
public class MessageTemplateService
{
    // الاسم الافتراضي الاحتياطي إذا لم يُسجّل اسم متجر بعد.
    private const string FallbackStoreName = "أمان الديون";

    // طول الجزء الخاص بالتاريخ (yyyy-MM-dd) في نصوص ISO8601.
    private const int IsoDatePrefixLength = 10;

    // ثوابت توقيع رسائل الواتساب (الخط الفاصل ورابط الموقع ورابط واتساب التواصل المباشر).
    private const string WhatsAppSignatureSeparator = "———————————————————";
    private const string AppWebsiteUrl = "https://debtaman.com/";
    private const string AppSupportWhatsAppUrl = "https://wa.me/967736664065";

    /// <summary>
    /// القالب الافتراضي لرسالة سند القبض بالريال اليمني.
    /// </summary>
    public const string DefaultReceiptTemplate =
        "شكراً لك {اسم_العميل}، تم استلام دفعة بموجب سند قبض رقم {رقم_السند} بمبلغ {المبلغ} ر.ي بتاريخ {التاريخ}. مع تحيات {اسم_المتجر}.";

    /// <summary>
    /// القالب الافتراضي لرسالة الفاتورة بالريال اليمني.
    /// </summary>
    public const string DefaultInvoiceTemplate =
        "مرحباً {اسم_العميل}، تم إصدار فاتورة رقم {رقم_الفاتورة} بتاريخ {التاريخ} بإجمالي {الإجمالي} ر.ي (المدفوع: {المدفوع} ر.ي | المتبقي: {المتبقي} ر.ي). {اسم_المتجر}.";

    /// <summary>
    /// القالب الافتراضي لرسالة تفاصيل رصيد العميل بالريال اليمني.
    /// </summary>
    public const string DefaultCustomerTemplate =
        "مرحباً {اسم_العميل}، كيف حالك؟ معك {اسم_المتجر}، {حالة_الرصيد} {الرصيد} ر.ي. شكراً لتعاملكم معنا.";

    /// <summary>
    /// المتغيرات المتاحة لقالب سند القبض.
    /// </summary>
    public static readonly string[] ReceiptVariables = { "{اسم_العميل}", "{رقم_السند}", "{المبلغ}", "{التاريخ}", "{اسم_المتجر}" };

    /// <summary>
    /// المتغيرات المتاحة لقالب الفاتورة.
    /// </summary>
    public static readonly string[] InvoiceVariables = { "{اسم_العميل}", "{رقم_الفاتورة}", "{الإجمالي}", "{المدفوع}", "{المتبقي}", "{التاريخ}", "{اسم_المتجر}" };

    /// <summary>
    /// المتغيرات المتاحة لقالب تفاصيل العميل.
    /// </summary>
    public static readonly string[] CustomerVariables = { "{اسم_العميل}", "{الرصيد}", "{حالة_الرصيد}", "{اسم_المتجر}" };

    /// <summary>
    /// يكوّن رسالة سند القبض النهائية باستبدال متغيرات القالب المحفوظ ببيانات السند الحقيقية.
    /// </summary>
    public string FormatReceiptMessage(string? customTemplate, TransactionItem bond, string storeName)
    {
        // نستخدم القالب المحفوظ من الإعدادات أو الافتراضي إذا كان فارغًا.
        string template = string.IsNullOrWhiteSpace(customTemplate) ? DefaultReceiptTemplate : customTemplate.Trim();
        string safeStore = GetSafeStoreName(storeName);
        string dateText = ExtractDateOnly(bond.IssueDate);

        // نستبدل جميع المتغيرات المدعومة بقيم السند الفعلية.
        string message = template
            .Replace("{اسم_العميل}", bond.CustomerName)
            .Replace("{رقم_السند}", $"#RC-{bond.Number}")
            .Replace("{المبلغ}", $"{bond.Amount:N0}")
            .Replace("{التاريخ}", dateText)
            .Replace("{اسم_المتجر}", safeStore);

        // نضيف الملاحظات في سطر مستقل إن وُجدت في السند.
        if (!string.IsNullOrWhiteSpace(bond.Notes))
        {
            message += $"{Environment.NewLine}ملاحظة: {bond.Notes.Trim()}";
        }

        return message;
    }

    /// <summary>
    /// يكوّن رسالة الفاتورة النهائية باستبدال متغيرات القالب المحفوظ وإلحاق جدول الأصناف للفواتير التفصيلية.
    /// </summary>
    public string FormatInvoiceMessage(string? customTemplate, TransactionItem invoice, List<InvoiceItem>? items, string storeName)
    {
        // نستخدم القالب المحفوظ من الإعدادات أو الافتراضي إذا كان فارغًا.
        string template = string.IsNullOrWhiteSpace(customTemplate) ? DefaultInvoiceTemplate : customTemplate.Trim();
        string safeStore = GetSafeStoreName(storeName);
        string dateText = ExtractDateOnly(invoice.IssueDate);
        decimal remaining = Math.Max(0m, invoice.Amount - invoice.SettledAmount);

        // نستبدل جميع المتغيرات المدعومة بقيم الفاتورة الفعلية.
        string message = template
            .Replace("{اسم_العميل}", invoice.CustomerName)
            .Replace("{رقم_الفاتورة}", $"#INV-{invoice.Number}")
            .Replace("{الإجمالي}", $"{invoice.Amount:N0}")
            .Replace("{المدفوع}", $"{invoice.SettledAmount:N0}")
            .Replace("{المتبقي}", $"{remaining:N0}")
            .Replace("{التاريخ}", dateText)
            .Replace("{اسم_المتجر}", safeStore);

        // إذا كانت الفاتورة تفصيلية نلحق قائمة الأصناف أسفل الرسالة.
        if (items is { Count: > 0 })
        {
            message += BuildItemsSection(items);
        }

        // نضيف الملاحظة إن وُجدت.
        if (!string.IsNullOrWhiteSpace(invoice.Notes))
        {
            message += $"{Environment.NewLine}ملاحظة: {invoice.Notes.Trim()}";
        }

        return message;
    }

    /// <summary>
    /// يكوّن رسالة تفاصيل العميل باستبدال متغيرات القالب المحفوظ بحالة رصيد العميل الفعلية.
    /// </summary>
    public string FormatCustomerMessage(string? customTemplate, Customer customer, string storeName)
    {
        // نستخدم القالب المحفوظ من الإعدادات أو الافتراضي إذا كان فارغًا.
        string template = string.IsNullOrWhiteSpace(customTemplate) ? DefaultCustomerTemplate : customTemplate.Trim();
        string safeStore = GetSafeStoreName(storeName);
        string balanceStatus = GetBalanceStatusPhrase(customer.Balance);
        decimal displayAmount = Math.Abs(customer.Balance);

        // نستبدل جميع المتغيرات المدعومة بقيم العميل الفعلية.
        return template
            .Replace("{اسم_العميل}", customer.Name)
            .Replace("{الرصيد}", $"{displayAmount:N0}")
            .Replace("{حالة_الرصيد}", balanceStatus)
            .Replace("{اسم_المتجر}", safeStore);
    }

    /// <summary>
    /// يلحق توقيع التطبيق ورابط التحميل ورابط واتساب التواصل بأسفل رسائل الواتساب فقط.
    /// </summary>
    public string AppendWhatsAppSignature(string message)
    {
        string baseMessage = (message ?? string.Empty).TrimEnd();
        string signature = string.Join(
            Environment.NewLine,
            WhatsAppSignatureSeparator,
            "— أُرسلت عبر تطبيق أمان الديون",
            $"لتحميل التطبيق: {AppWebsiteUrl}",
            $"للتواصل: {AppSupportWhatsAppUrl}");

        return string.IsNullOrEmpty(baseMessage)
            ? signature
            : $"{baseMessage}{Environment.NewLine}{signature}";
    }

    /// <summary>
    /// يبني سطور قائمة الأصناف للفاتورة التفصيلية.
    /// </summary>
    private static string BuildItemsSection(List<InvoiceItem> items)
    {
        var lines = new List<string> { $"{Environment.NewLine}الأصناف:" };
        foreach (InvoiceItem item in items)
        {
            decimal lineTotal = Math.Round(item.Quantity * item.UnitPrice, 0, MidpointRounding.AwayFromZero);
            lines.Add($"- {item.ItemName} ({item.Quantity:0.##} × {item.UnitPrice:N0} = {lineTotal:N0} ر.ي)");
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// يرجع عبارة حالة الرصيد العربية المطابقة لإشارة رصيد العميل.
    /// </summary>
    private static string GetBalanceStatusPhrase(decimal balance)
    {
        if (balance > 0m) return "عليك رصيد";
        if (balance < 0m) return "لك رصيد";
        return "رصيدك مسدّد بالكامل";
    }

    /// <summary>
    /// يستخرج جزء التاريخ فقط (yyyy-MM-dd) من نص التاريخ المحفوظ.
    /// </summary>
    private static string ExtractDateOnly(string issueDate)
    {
        return issueDate.Length >= IsoDatePrefixLength ? issueDate[..IsoDatePrefixLength] : issueDate;
    }

    /// <summary>
    /// يضمن وجود اسم متجر صالح للعرض داخل الرسالة.
    /// </summary>
    private static string GetSafeStoreName(string storeName)
    {
        return string.IsNullOrWhiteSpace(storeName) ? FallbackStoreName : storeName.Trim();
    }
}
