using DebtAman.Logic.Services;

namespace Debt_Aman_Project.Helpers;

/// <summary>
/// أداة مساعدة لقراءة وحفظ قوالب الرسائل المخصصة في Preferences بمفاتيح موحّدة بين الإعدادات وبقية الصفحات.
/// </summary>
public static class MessageTemplateStore
{
    /// <summary>
    /// مفتاح حفظ قالب رسالة سند القبض.
    /// </summary>
    public const string ReceiptTemplateKey = "template_receipt";

    /// <summary>
    /// مفتاح حفظ قالب رسالة الفاتورة.
    /// </summary>
    public const string InvoiceTemplateKey = "template_invoice";

    /// <summary>
    /// مفتاح حفظ قالب رسالة تفاصيل العميل.
    /// </summary>
    public const string CustomerTemplateKey = "template_customer";

    /// <summary>
    /// يجلب قالب رسالة سند القبض المحفوظ (ويرقّي القالب القديم ذا السطر الواحد تلقائيًا إلى القالب المرتب).
    /// </summary>
    public static string GetReceiptTemplate()
    {
        return GetUpgradedTemplate(
            ReceiptTemplateKey,
            MessageTemplateService.DefaultReceiptTemplate,
            MessageTemplateService.LegacySingleLineReceiptTemplate);
    }

    /// <summary>
    /// يجلب قالب رسالة الفاتورة المحفوظ (ويرقّي القالب القديم ذا السطر الواحد تلقائيًا إلى القالب المرتب).
    /// </summary>
    public static string GetInvoiceTemplate()
    {
        return GetUpgradedTemplate(
            InvoiceTemplateKey,
            MessageTemplateService.DefaultInvoiceTemplate,
            MessageTemplateService.LegacySingleLineInvoiceTemplate);
    }

    /// <summary>
    /// يجلب قالب رسالة تفاصيل العميل المحفوظ (ويرقّي القالب القديم ذا السطر الواحد تلقائيًا إلى القالب المرتب).
    /// </summary>
    public static string GetCustomerTemplate()
    {
        return GetUpgradedTemplate(
            CustomerTemplateKey,
            MessageTemplateService.DefaultCustomerTemplate,
            MessageTemplateService.LegacySingleLineCustomerTemplate);
    }

    /// <summary>
    /// يقرأ القالب من Preferences ويرقّي القالب الافتراضي القديم ذي السطر الواحد مع الحفاظ على أي قالب مخصص كتبه التاجر.
    /// </summary>
    private static string GetUpgradedTemplate(string key, string currentDefault, string legacyDefault)
    {
        string saved = Preferences.Default.Get(key, currentDefault);
        return string.Equals(saved.Trim(), legacyDefault, StringComparison.Ordinal)
            ? currentDefault
            : saved;
    }
}
