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
    /// يجلب قالب رسالة سند القبض المحفوظ (أو الافتراضي).
    /// </summary>
    public static string GetReceiptTemplate()
    {
        return Preferences.Default.Get(ReceiptTemplateKey, MessageTemplateService.DefaultReceiptTemplate);
    }

    /// <summary>
    /// يجلب قالب رسالة الفاتورة المحفوظ (أو الافتراضي).
    /// </summary>
    public static string GetInvoiceTemplate()
    {
        return Preferences.Default.Get(InvoiceTemplateKey, MessageTemplateService.DefaultInvoiceTemplate);
    }

    /// <summary>
    /// يجلب قالب رسالة تفاصيل العميل المحفوظ (أو الافتراضي).
    /// </summary>
    public static string GetCustomerTemplate()
    {
        return Preferences.Default.Get(CustomerTemplateKey, MessageTemplateService.DefaultCustomerTemplate);
    }
}
