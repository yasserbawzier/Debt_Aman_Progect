using DebtAman.Data.Models;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Models;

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
    /// القالب الافتراضي لرسالة سند القبض بالريال اليمني (منسّق بأسطر مرتبة وواضحة للواتساب والرسائل).
    /// </summary>
    public const string DefaultReceiptTemplate =
        "شكراً لك {اسم_العميل}،\n" +
        "تم استلام دفعة مالية لحسابكم في {اسم_المتجر}:\n\n" +
        "• رقم السند: {رقم_السند}\n" +
        "• المبلغ المستلم: {المبلغ} ر.ي\n" +
        "• التاريخ: {التاريخ}";

    /// <summary>
    /// القالب الافتراضي لرسالة سند السداد للمورد بالريال اليمني.
    /// </summary>
    public const string DefaultSupplierReceiptTemplate =
        "مرحباً {اسم_المورد}،\n" +
        "تم تسديد دفعة مالية لحسابكم من {اسم_المتجر}:\n\n" +
        "• رقم السند: {رقم_السند}\n" +
        "• المبلغ المسدّد: {المبلغ} ر.ي\n" +
        "• التاريخ: {التاريخ}";

    /// <summary>
    /// النسخة القديمة ذات السطر الواحد من القالب الافتراضي لسند القبض، لترقيتها تلقائيًا إذا كانت محفوظة مسبقًا.
    /// </summary>
    public const string LegacySingleLineReceiptTemplate =
        "شكراً لك {اسم_العميل}، تم استلام دفعة بموجب سند قبض رقم {رقم_السند} بمبلغ {المبلغ} ر.ي بتاريخ {التاريخ}. مع تحيات {اسم_المتجر}.";

    /// <summary>
    /// القالب الافتراضي لرسالة الفاتورة بالريال اليمني (منسّق بأسطر مرتبة وواضحة للواتساب).
    /// </summary>
    public const string DefaultInvoiceTemplate =
        "مرحباً {اسم_العميل}،\n" +
        "تم إصدار فاتورة جديدة من {اسم_المتجر}:\n\n" +
        "• رقم الفاتورة: {رقم_الفاتورة}\n" +
        "• التاريخ: {التاريخ}\n" +
        "• الإجمالي: {الإجمالي} ر.ي\n" +
        "• المدفوع: {المدفوع} ر.ي\n" +
        "• المتبقي: {المتبقي} ر.ي";

    /// <summary>
    /// القالب الافتراضي لرسالة فاتورة المورد بالريال اليمني.
    /// </summary>
    public const string DefaultSupplierInvoiceTemplate =
        "مرحباً {اسم_المورد}،\n" +
        "تم تسجيل فاتورة مشتريات لحسابكم لدى {اسم_المتجر}:\n\n" +
        "• رقم الفاتورة: {رقم_الفاتورة}\n" +
        "• التاريخ: {التاريخ}\n" +
        "• الإجمالي: {الإجمالي} ر.ي\n" +
        "• المدفوع: {المدفوع} ر.ي\n" +
        "• المتبقي: {المتبقي} ر.ي";

    /// <summary>
    /// النسخة القديمة ذات السطر الواحد من القالب الافتراضي للفاتورة، لترقيتها تلقائيًا إذا كانت محفوظة مسبقًا.
    /// </summary>
    public const string LegacySingleLineInvoiceTemplate =
        "مرحباً {اسم_العميل}، تم إصدار فاتورة رقم {رقم_الفاتورة} بتاريخ {التاريخ} بإجمالي {الإجمالي} ر.ي (المدفوع: {المدفوع} ر.ي | المتبقي: {المتبقي} ر.ي). {اسم_المتجر}.";

    /// <summary>
    /// القالب الافتراضي لرسالة تفاصيل رصيد العميل بالريال اليمني (منسّق بأسطر مرتبة وواضحة للواتساب والرسائل).
    /// </summary>
    public const string DefaultCustomerTemplate =
        "مرحباً {اسم_العميل}،\n" +
        "نود تذكيركم بحالة حسابكم لدى {اسم_المتجر}:\n\n" +
        "• الحالة: {حالة_الرصيد}\n" +
        "• المبلغ: {الرصيد} ر.ي\n\n" +
        "شكراً لتعاملكم معنا.";

    /// <summary>
    /// القالب الافتراضي لرسالة تفاصيل رصيد المورد بالريال اليمني.
    /// </summary>
    public const string DefaultSupplierCustomerTemplate =
        "مرحباً {اسم_المورد}،\n" +
        "نود توضيح حالة حسابكم لدى {اسم_المتجر}:\n\n" +
        "• الحالة: {حالة_الرصيد}\n" +
        "• المبلغ: {الرصيد} ر.ي\n\n" +
        "شكراً لتعاملكم معنا.";

    /// <summary>
    /// القالب الافتراضي لملخص كشف حساب العميل النصي (مقتصر على الإجماليات لتخفيف الرسالة عبر واتساب).
    /// </summary>
    public const string DefaultCustomerStatementTemplate =
        "مرحباً {اسم_العميل}،\n" +
        "ملخص كشف حسابكم لدى {اسم_المتجر}\n" +
        "الفترة: {الفترة}\n\n" +
        "• إجمالي الفواتير: {إجمالي_الفواتير} ر.ي\n" +
        "• إجمالي السداد: {إجمالي_السداد} ر.ي\n" +
        "• الحالة: {حالة_الرصيد} ({المتبقي} ر.ي)";

    /// <summary>
    /// النسخة السابقة من القالب الافتراضي لملخص كشف حساب العميل (كانت تتضمن قائمة الحركات) لترقيتها تلقائياً.
    /// </summary>
    public const string LegacyCustomerStatementTemplate =
        DefaultCustomerStatementTemplate + "\n\n{قائمة_الحركات}";

    /// <summary>
    /// القالب الافتراضي لملخص كشف حساب المورد النصي (مقتصر على الإجماليات لتخفيف الرسالة عبر واتساب).
    /// </summary>
    public const string DefaultSupplierStatementTemplate =
        "مرحباً {اسم_المورد}،\n" +
        "ملخص كشف حسابكم لدى {اسم_المتجر}\n" +
        "الفترة: {الفترة}\n\n" +
        "• إجمالي الفواتير: {إجمالي_الفواتير} ر.ي\n" +
        "• إجمالي السداد: {إجمالي_السداد} ر.ي\n" +
        "• الحالة: {حالة_الرصيد} ({المتبقي} ر.ي)";

    /// <summary>
    /// النسخة السابقة من القالب الافتراضي لملخص كشف حساب المورد (كانت تتضمن قائمة الحركات) لترقيتها تلقائياً.
    /// </summary>
    public const string LegacySupplierStatementTemplate =
        DefaultSupplierStatementTemplate + "\n\n{قائمة_الحركات}";

    /// <summary>
    /// النسخة القديمة ذات السطر الواحد من القالب الافتراضي لتفاصيل العميل، لترقيتها تلقائيًا إذا كانت محفوظة مسبقًا.
    /// </summary>
    public const string LegacySingleLineCustomerTemplate =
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
    /// المتغيرات المتاحة لقالب سند السداد للموردين.
    /// </summary>
    public static readonly string[] SupplierReceiptVariables = { "{اسم_المورد}", "{رقم_السند}", "{المبلغ}", "{التاريخ}", "{اسم_المتجر}" };

    /// <summary>
    /// المتغيرات المتاحة لقالب الفاتورة للموردين.
    /// </summary>
    public static readonly string[] SupplierInvoiceVariables = { "{اسم_المورد}", "{رقم_الفاتورة}", "{الإجمالي}", "{المدفوع}", "{المتبقي}", "{التاريخ}", "{اسم_المتجر}" };

    /// <summary>
    /// المتغيرات المتاحة لقالب تفاصيل المورد.
    /// </summary>
    public static readonly string[] SupplierCustomerVariables = { "{اسم_المورد}", "{الرصيد}", "{حالة_الرصيد}", "{اسم_المتجر}" };

    /// <summary>
    /// المتغيرات المتاحة لقالب ملخص كشف حساب العميل النصي.
    /// </summary>
    public static readonly string[] StatementVariables = { "{اسم_العميل}", "{الفترة}", "{إجمالي_الفواتير}", "{إجمالي_السداد}", "{المتبقي}", "{حالة_الرصيد}", "{اسم_المتجر}" };

    /// <summary>
    /// المتغيرات المتاحة لقالب ملخص كشف حساب المورد النصي.
    /// </summary>
    public static readonly string[] SupplierStatementVariables = { "{اسم_المورد}", "{الفترة}", "{إجمالي_الفواتير}", "{إجمالي_السداد}", "{المتبقي}", "{حالة_الرصيد}", "{اسم_المتجر}" };

    /// <summary>
    /// يكوّن رسالة سند القبض النهائية باستبدال متغيرات القالب المحفوظ ببيانات السند الحقيقية.
    /// </summary>
    public string FormatReceiptMessage(string? customTemplate, TransactionItem bond, string storeName)
    {
        // نستخدم القالب المحفوظ من الإعدادات أو الافتراضي المناسب لنوع الحساب إذا كان فارغًا أو على القالب الافتراضي.
        bool isUsingDefault = string.IsNullOrWhiteSpace(customTemplate)
            || string.Equals(customTemplate.Trim(), DefaultReceiptTemplate, StringComparison.Ordinal);
        string template = isUsingDefault
            ? (AccountTypeLabels.IsSupplier(bond.AccountType) ? DefaultSupplierReceiptTemplate : DefaultReceiptTemplate)
            : customTemplate!.Trim();
        string safeStore = GetSafeStoreName(storeName);
        string dateText = ExtractDateOnly(bond.IssueDate);

        // نستبدل جميع المتغيرات المدعومة بقيم السند الفعلية ونطبّق رمز العملة النشطة.
        string message = CurrencyHelper.ApplyActiveSymbol(template)
            .Replace("{اسم_العميل}", bond.CustomerName)
            .Replace("{اسم_المورد}", bond.CustomerName)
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
    /// يكوّن رسالة الفاتورة النهائية (السريعة أو التفصيلية):
    /// في الفاتورة التفصيلية يضع الأصناف أولًا (اسم الصنف ثم سطر العملية) يليها الإجمالي والمدفوع والمتبقي.
    /// </summary>
    public string FormatInvoiceMessage(string? customTemplate, TransactionItem invoice, List<InvoiceItem>? items, string storeName)
    {
        string safeStore = GetSafeStoreName(storeName);
        string dateText = ExtractDateOnly(invoice.IssueDate);
        decimal remaining = Math.Max(0m, invoice.Amount - invoice.SettledAmount);
        bool isUsingDefaultTemplate = string.IsNullOrWhiteSpace(customTemplate)
            || string.Equals(customTemplate.Trim(), DefaultInvoiceTemplate, StringComparison.Ordinal)
            || string.Equals(customTemplate.Trim(), DefaultSupplierInvoiceTemplate, StringComparison.Ordinal);

        string message = items is { Count: > 0 } && isUsingDefaultTemplate
            ? BuildDefaultDetailedInvoiceMessage(invoice, items, safeStore, dateText, remaining)
            : BuildCustomOrQuickInvoiceMessage(customTemplate, invoice, items, safeStore, dateText, remaining);

        // نضيف الملاحظة في سطر مستقل إن وُجدت.
        if (!string.IsNullOrWhiteSpace(invoice.Notes))
        {
            message += $"{Environment.NewLine}{Environment.NewLine}ملاحظة: {invoice.Notes.Trim()}";
        }

        return message;
    }

    private static string BuildDefaultDetailedInvoiceMessage(
        TransactionItem invoice,
        List<InvoiceItem> items,
        string safeStore,
        string dateText,
        decimal remaining)
    {
        string headerLine = AccountTypeLabels.IsSupplier(invoice.AccountType)
            ? $"تم تسجيل فاتورة مشتريات تفصيلية لحسابكم لدى {safeStore}:"
            : $"تم إصدار فاتورة تفصيلية من {safeStore}:";

        var lines = new List<string>
        {
            $"مرحباً {invoice.CustomerName}،",
            headerLine,
            string.Empty,
            $"• رقم الفاتورة: #INV-{invoice.Number}",
            $"• التاريخ: {dateText}",
            BuildItemsSection(items),
            string.Empty,
            "الملخص المالي:",
            $"• الإجمالي: {invoice.Amount:N0} {CurrencyHelper.Symbol}",
            $"• المدفوع: {invoice.SettledAmount:N0} {CurrencyHelper.Symbol}",
            $"• المتبقي: {remaining:N0} {CurrencyHelper.Symbol}"
        };

        return string.Join(Environment.NewLine, lines);
    }

    private static string BuildCustomOrQuickInvoiceMessage(
        string? customTemplate,
        TransactionItem invoice,
        List<InvoiceItem>? items,
        string safeStore,
        string dateText,
        decimal remaining)
    {
        bool isUsingDefault = string.IsNullOrWhiteSpace(customTemplate)
            || string.Equals(customTemplate.Trim(), DefaultInvoiceTemplate, StringComparison.Ordinal);
        string template = isUsingDefault
            ? (AccountTypeLabels.IsSupplier(invoice.AccountType) ? DefaultSupplierInvoiceTemplate : DefaultInvoiceTemplate)
            : customTemplate!.Trim();
        string message = CurrencyHelper.ApplyActiveSymbol(template)
            .Replace("{اسم_العميل}", invoice.CustomerName)
            .Replace("{اسم_المورد}", invoice.CustomerName)
            .Replace("{رقم_الفاتورة}", $"#INV-{invoice.Number}")
            .Replace("{الإجمالي}", $"{invoice.Amount:N0}")
            .Replace("{المدفوع}", $"{invoice.SettledAmount:N0}")
            .Replace("{المتبقي}", $"{remaining:N0}")
            .Replace("{التاريخ}", dateText)
            .Replace("{اسم_المتجر}", safeStore);

        if (items is { Count: > 0 })
        {
            message += BuildItemsSection(items);
        }

        return message;
    }

    /// <summary>
    /// يكوّن رسالة تفاصيل العميل باستبدال متغيرات القالب المحفوظ بحالة رصيد العميل الفعلية.
    /// </summary>
    public string FormatCustomerMessage(string? customTemplate, Customer customer, string storeName)
    {
        // نستخدم القالب المحفوظ من الإعدادات أو الافتراضي المناسب لنوع الحساب إذا كان فارغًا.
        string defaultTemplate = AccountTypeLabels.IsSupplier(customer.AccountType)
            ? DefaultSupplierCustomerTemplate
            : DefaultCustomerTemplate;
        string template = string.IsNullOrWhiteSpace(customTemplate) ? defaultTemplate : customTemplate.Trim();
        string safeStore = GetSafeStoreName(storeName);
        string balanceStatus = GetBalanceStatusPhrase(customer.Balance, customer.AccountType);
        decimal displayAmount = Math.Abs(customer.Balance);

        // نستبدل جميع المتغيرات المدعومة بقيم الحساب الفعلية ونطبّق رمز العملة النشطة.
        return CurrencyHelper.ApplyActiveSymbol(template)
            .Replace("{اسم_العميل}", customer.Name)
            .Replace("{اسم_المورد}", customer.Name)
            .Replace("{الرصيد}", $"{displayAmount:N0}")
            .Replace("{حالة_الرصيد}", balanceStatus)
            .Replace("{اسم_المتجر}", safeStore);
    }

    /// <summary>
    /// يكوّن ملخص كشف الحساب النصي للعميل أو المورد من قالب الإعدادات المحفوظ
    /// لسرعة الإرسال عبر واتساب أو المشاركة حتى عند ضعف الإنترنت.
    /// </summary>
    public string FormatStatementTextMessage(string? customTemplate, StatementPdfData data, int maxListedTransactions = 25)
    {
        bool isSupplier = AccountTypeLabels.IsSupplier(data.AccountType);
        string defaultTemplate = isSupplier ? DefaultSupplierStatementTemplate : DefaultCustomerStatementTemplate;
        string template = string.IsNullOrWhiteSpace(customTemplate) ? defaultTemplate : customTemplate.Trim();
        string safeStore = GetSafeStoreName(data.StoreName);
        string periodText = data.IsUnpaidOnly
            ? "الفواتير غير المسددة"
            : $"{data.PeriodFromText} إلى {data.PeriodToText}";
        string balanceStatus = GetBalanceStatusPhrase(data.NetBalance, data.AccountType);
        decimal absBalance = Math.Abs(data.NetBalance);
        string result = CurrencyHelper.ApplyActiveSymbol(template)
            .Replace("{اسم_العميل}", data.CustomerName)
            .Replace("{اسم_المورد}", data.CustomerName)
            .Replace("{الفترة}", periodText)
            .Replace("{إجمالي_الفواتير}", $"{data.TotalInvoices:N0}")
            .Replace("{إجمالي_السداد}", $"{data.TotalPayments:N0}")
            .Replace("{المتبقي}", $"{absBalance:N0}")
            .Replace("{حالة_الرصيد}", balanceStatus)
            .Replace("{اسم_المتجر}", safeStore);

        if (result.Contains("{قائمة_الحركات}", StringComparison.Ordinal))
        {
            string transactionsList = BuildStatementTransactionsListText(data.Transactions, data.IsUnpaidOnly, maxListedTransactions);
            result = result.Replace("{قائمة_الحركات}", transactionsList);
        }

        return result;
    }

    private static string BuildStatementTransactionsListText(List<TransactionItem> transactions, bool isUnpaidOnly, int maxListed)
    {
        if (transactions.Count == 0)
        {
            return "لا توجد حركات ضمن هذه الفترة.";
        }

        int safeMax = Math.Max(1, maxListed);
        int skipCount = Math.Max(0, transactions.Count - safeMax);
        var lines = new List<string> { "الحركات:" };

        for (int i = skipCount; i < transactions.Count; i++)
        {
            TransactionItem item = transactions[i];
            string dateText = ExtractDateOnly(item.IssueDate);

            if (item.Type == TransactionType.Invoice)
            {
                string line = $"• فاتورة #INV-{item.Number} ({dateText}): {item.Amount:N0} {CurrencyHelper.Symbol}";
                if (isUnpaidOnly && item.SettledAmount > 0m)
                {
                    decimal remaining = Math.Max(0m, item.Amount - item.SettledAmount);
                    line += $" — مسدّد {item.SettledAmount:N0} | متبقي {remaining:N0}";
                }

                lines.Add(line);
            }
            else
            {
                lines.Add($"• سند #RC-{item.Number} ({dateText}): {item.Amount:N0} {CurrencyHelper.Symbol}");
            }
        }

        if (skipCount > 0)
        {
            lines.Add($"... وعدد {skipCount} حركة أقدم (للتفاصيل الكاملة راجع ملف PDF).");
        }

        return string.Join(Environment.NewLine, lines);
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
    /// يبني قائمة الأصناف للفاتورة التفصيلية: اسم المنتج في سطر، وتحته الكمية × السعر = الإجمالي.
    /// </summary>
    private static string BuildItemsSection(List<InvoiceItem> items)
    {
        var lines = new List<string> { $"{Environment.NewLine}الأصناف:" };
        foreach (InvoiceItem item in items)
        {
            lines.Add($"• {item.ItemName}");
            lines.Add($"  {InvoiceItemCalculator.FormatLineOperation(item.Quantity, item.UnitPrice)}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// يرجع عبارة حالة الرصيد العربية المطابقة لإشارة الرصيد ونوع الحساب (عميل / مورد).
    /// </summary>
    private static string GetBalanceStatusPhrase(decimal balance, CustomerAccountType accountType)
    {
        if (accountType == CustomerAccountType.Supplier)
        {
            if (balance > 0m) return "لك رصيد";
            if (balance < 0m) return "عليك رصيد";
            return "رصيدك مسدّد بالكامل";
        }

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
