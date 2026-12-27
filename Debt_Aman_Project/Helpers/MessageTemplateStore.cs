using DebtAman.Data.Models;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Services;

namespace Debt_Aman_Project.Helpers;

/// <summary>
/// أداة مساعدة لقراءة وحفظ قوالب الرسائل المخصصة في Preferences بمفاتيح موحّدة بين الإعدادات وبقية الصفحات،
/// مع فصل كامل بين قوالب العملاء وقوالب الموردين.
/// </summary>
public static class MessageTemplateStore
{
    /// <summary>مفتاح حفظ قالب رسالة سند القبض للعملاء.</summary>
    public const string ReceiptTemplateKey = "template_receipt";

    /// <summary>مفتاح حفظ قالب رسالة الفاتورة للعملاء.</summary>
    public const string InvoiceTemplateKey = "template_invoice";

    /// <summary>مفتاح حفظ قالب رسالة تفاصيل العميل.</summary>
    public const string CustomerTemplateKey = "template_customer";

    /// <summary>مفتاح حفظ قالب رسالة سند السداد للموردين.</summary>
    public const string SupplierReceiptTemplateKey = "template_supplier_receipt";

    /// <summary>مفتاح حفظ قالب رسالة الفاتورة للموردين.</summary>
    public const string SupplierInvoiceTemplateKey = "template_supplier_invoice";

    /// <summary>مفتاح حفظ قالب رسالة تفاصيل المورد.</summary>
    public const string SupplierCustomerTemplateKey = "template_supplier_customer";

    /// <summary>مفتاح حفظ قالب ملخص كشف حساب العميل النصي.</summary>
    public const string StatementTemplateKey = "template_statement";

    /// <summary>مفتاح حفظ قالب ملخص كشف حساب المورد النصي.</summary>
    public const string SupplierStatementTemplateKey = "template_supplier_statement";

    /// <summary>
    /// يجلب قالب رسالة السند المحفوظ حسب نوع الحساب (عميل / مورد).
    /// </summary>
    public static string GetReceiptTemplate(CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        string template = accountType == CustomerAccountType.Supplier
            ? Preferences.Default.Get(SupplierReceiptTemplateKey, MessageTemplateService.DefaultSupplierReceiptTemplate)
            : GetUpgradedTemplate(
                ReceiptTemplateKey,
                MessageTemplateService.DefaultReceiptTemplate,
                MessageTemplateService.LegacySingleLineReceiptTemplate);

        return CurrencyHelper.ApplyActiveSymbol(template);
    }

    /// <summary>
    /// يجلب قالب رسالة الفاتورة المحفوظ حسب نوع الحساب (عميل / مورد).
    /// </summary>
    public static string GetInvoiceTemplate(CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        string template = accountType == CustomerAccountType.Supplier
            ? Preferences.Default.Get(SupplierInvoiceTemplateKey, MessageTemplateService.DefaultSupplierInvoiceTemplate)
            : GetUpgradedTemplate(
                InvoiceTemplateKey,
                MessageTemplateService.DefaultInvoiceTemplate,
                MessageTemplateService.LegacySingleLineInvoiceTemplate);

        return CurrencyHelper.ApplyActiveSymbol(template);
    }

    /// <summary>
    /// يجلب قالب رسالة تفاصيل الحساب المحفوظ حسب نوع الحساب (عميل / مورد).
    /// </summary>
    public static string GetCustomerTemplate(CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        string template = accountType == CustomerAccountType.Supplier
            ? Preferences.Default.Get(SupplierCustomerTemplateKey, MessageTemplateService.DefaultSupplierCustomerTemplate)
            : GetUpgradedTemplate(
                CustomerTemplateKey,
                MessageTemplateService.DefaultCustomerTemplate,
                MessageTemplateService.LegacySingleLineCustomerTemplate);

        return CurrencyHelper.ApplyActiveSymbol(template);
    }

    /// <summary>
    /// يجلب قالب ملخص كشف الحساب النصي المحفوظ حسب نوع الحساب (عميل / مورد).
    /// </summary>
    public static string GetStatementTemplate(CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        string template = accountType == CustomerAccountType.Supplier
            ? GetUpgradedTemplate(
                SupplierStatementTemplateKey,
                MessageTemplateService.DefaultSupplierStatementTemplate,
                MessageTemplateService.LegacySupplierStatementTemplate)
            : GetUpgradedTemplate(
                StatementTemplateKey,
                MessageTemplateService.DefaultCustomerStatementTemplate,
                MessageTemplateService.LegacyCustomerStatementTemplate);

        return CurrencyHelper.ApplyActiveSymbol(template);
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
