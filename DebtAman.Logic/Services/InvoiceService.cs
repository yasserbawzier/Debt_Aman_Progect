using System.Globalization;
using DebtAman.Data.Models;
using DebtAman.Data.Repositories;
using DebtAman.Logic.Constants;
using DebtAman.Logic.Helpers;

namespace DebtAman.Logic.Services;

/// <summary>
/// كلاس طبقة المنطق المسؤول عن قواعد العمل والحسابات والتحقق من بيانات الفواتير (السريعة والتفصيلية).
/// يعتمد على InvoiceRepository فقط ولا يتعامل مع SQLite أو الواجهة مباشرة.
/// </summary>
public class InvoiceService
{
    // مرجع مستودع الفواتير المحقون عبر الـ Constructor.
    private readonly InvoiceRepository _invoiceRepository;

    // صيغة التاريخ والوقت القياسية المعتمدة في مخطط قاعدة البيانات.
    private const string IsoDateTimeFormat = "yyyy-MM-ddTHH:mm:ss";

    /// <summary>
    /// يهيئ خدمة الفواتير بمستودع الفواتير.
    /// </summary>
    /// <param name="invoiceRepository">مستودع الفواتير في طبقة البيانات.</param>
    public InvoiceService(InvoiceRepository invoiceRepository)
    {
        _invoiceRepository = invoiceRepository;
    }

    /// <summary>
    /// يتحقق من بيانات الفاتورة السريعة ويولّد معرّفها ورقمها التسلسلي وتاريخها ثم يحفظها.
    /// </summary>
    /// <param name="invoice">بيانات الفاتورة السريعة (المبلغ والعميل والملاحظة).</param>
    /// <returns>كائن الفاتورة بعد تجهيزه وحفظه.</returns>
    public async Task<Invoice> AddQuickAsync(Invoice invoice)
    {
        // نتحقق من صحة العميل والمبلغ قبل الحفظ.
        ValidateCommonInvoiceFields(invoice);
        invoice.Total = Math.Round(invoice.Total, 0, MidpointRounding.AwayFromZero);
        if (invoice.Total <= 0m)
        {
            throw new ArgumentException("يرجى إدخال مبلغ صحيح أكبر من صفر.", nameof(invoice));
        }

        // نجهّز المعرّف وتاريخ الإصدار، ويُولَّد الرقم التسلسلي ذريًا داخل معاملة الحفظ في المستودع.
        PrepareNewInvoiceMetadata(invoice, isDetailed: false);
        invoice.Items = null;
        await _invoiceRepository.AddQuickAsync(invoice);
        return invoice;
    }

    /// <summary>
    /// يتحقق من الفاتورة التفصيلية وأصنافها ويحسب الإجمالي تلقائيًا من الأصناف ثم يحفظها.
    /// </summary>
    /// <param name="invoice">بيانات الفاتورة التفصيلية وبداخلها قائمة الأصناف.</param>
    /// <returns>كائن الفاتورة بعد حساب الإجمالي وتجهيز الأصناف وحفظها.</returns>
    public async Task<Invoice> AddDetailedAsync(Invoice invoice)
    {
        // نتحقق من العميل ووجود صنف واحد على الأقل.
        ValidateCommonInvoiceFields(invoice);
        if (invoice.Items is null || invoice.Items.Count == 0)
        {
            throw new ArgumentException("يرجى إضافة صنف واحد على الأقل للفاتورة التفصيلية.", nameof(invoice));
        }

        // نجهّز المعرّف والتاريخ ثم نجهّز الأصناف ونحسب الإجمالي، ويُولَّد الرقم التسلسلي ذريًا داخل معاملة الحفظ.
        PrepareNewInvoiceMetadata(invoice, isDetailed: true);
        invoice.Total = ValidateAndCalculateItemsTotal(invoice.Id, invoice.Items);

        // نحفظ الفاتورة التفصيلية مع أصنافها داخل معاملة واحدة.
        await _invoiceRepository.AddDetailedAsync(invoice);
        return invoice;
    }

    /// <summary>
    /// يتحقق هل إضافة فاتورة بالمبلغ المحدد ستتجاوز الحد الائتماني للعميل،
    /// ويرجع رسالة تنبيه عربية واضحة إذا وُجد تجاوز أو null إذا كان ضمن الحد المسموح.
    /// </summary>
    public string? BuildCreditLimitWarningMessage(Customer customer, decimal invoiceAmount)
    {
        if (customer is null || customer.CreditLimit <= 0m || invoiceAmount <= 0m)
        {
            return null;
        }

        decimal projectedBalance = customer.Balance + invoiceAmount;
        if (projectedBalance <= customer.CreditLimit)
        {
            return null;
        }

        decimal exceededBy = projectedBalance - customer.CreditLimit;
        string accountRole = AccountTypeLabels.ForRole(customer.AccountType);
        return $"ستتجاوز هذه الفاتورة سقف الدين المسموح {accountRole} «{customer.Name}».\n\n" +
               $"• سقف الدين: {customer.CreditLimit:N0} {CurrencyHelper.Symbol}\n" +
               $"• الرصيد بعد الفاتورة: {projectedBalance:N0} {CurrencyHelper.Symbol}\n" +
               $"• مقدار التجاوز: {exceededBy:N0} {CurrencyHelper.Symbol}\n\n" +
               "هل تريد المتابعة وحفظ الفاتورة رغم التجاوز؟";
    }

    /// <summary>
    /// يتحقق من تجاوز الحد الائتماني لفاتورة تفصيلية بعد حساب إجمالي أصنافها في طبقة المنطق.
    /// </summary>
    public string? BuildDetailedCreditLimitWarningMessage(Customer customer, List<InvoiceItem> items)
    {
        if (items is null || items.Count == 0)
        {
            return null;
        }

        decimal roundedTotal = InvoiceItemCalculator.CalculateInvoiceTotal(items);
        return BuildCreditLimitWarningMessage(customer, roundedTotal);
    }

    /// <summary>
    /// يجلب فاتورة نشطة واحدة بمعرّفها مع أصنافها إذا كانت تفصيلية.
    /// </summary>
    public async Task<Invoice?> GetByIdWithItemsAsync(string invoiceId)
    {
        if (string.IsNullOrWhiteSpace(invoiceId))
        {
            throw new ArgumentException("معرّف الفاتورة مطلوب.", nameof(invoiceId));
        }

        return await _invoiceRepository.GetByIdWithItemsAsync(invoiceId.Trim());
    }

    /// <summary>
    /// يجلب فواتير عميل محدد (الأحدث أولًا) مع دعم التصفح بالصفحات.
    /// </summary>
    public async Task<List<Invoice>> GetByCustomerIdAsync(
        string customerId,
        int pageNumber = PagingConstants.FirstPageNumber,
        int pageSize = PagingConstants.DefaultPageSize)
    {
        if (string.IsNullOrWhiteSpace(customerId))
        {
            throw new ArgumentException("معرّف العميل مطلوب.", nameof(customerId));
        }

        ValidatePaging(pageNumber, pageSize);
        return await _invoiceRepository.GetByCustomerIdAsync(customerId.Trim(), pageNumber, pageSize);
    }

    /// <summary>
    /// يجلب الفواتير غير المسدّدة بالكامل لعميل محدد (الأقدم أولًا لتوزيع سندات القبض).
    /// </summary>
    public async Task<List<Invoice>> GetUnpaidByCustomerIdAsync(string customerId)
    {
        if (string.IsNullOrWhiteSpace(customerId))
        {
            throw new ArgumentException("معرّف العميل مطلوب.", nameof(customerId));
        }

        return await _invoiceRepository.GetUnpaidByCustomerIdAsync(customerId.Trim());
    }

    /// <summary>
    /// يبحث عن الفواتير بذكاء: برقم هاتف العميل إذا كان النص أرقامًا، أو باسم العميل في غير ذلك.
    /// </summary>
    public async Task<List<Invoice>> SearchAsync(
        string query,
        int pageNumber = PagingConstants.FirstPageNumber,
        int pageSize = PagingConstants.DefaultPageSize)
    {
        ValidatePaging(pageNumber, pageSize);
        if (string.IsNullOrWhiteSpace(query))
        {
            return new List<Invoice>();
        }

        string normalizedQuery = DigitNormalizer.NormalizeToEnglishDigits(query);
        if (IsPhoneQuery(normalizedQuery))
        {
            return await _invoiceRepository.SearchByCustomerPhoneAsync(normalizedQuery, pageNumber, pageSize);
        }

        return await _invoiceRepository.SearchByCustomerNameAsync(query, pageNumber, pageSize);
    }

    /// <summary>
    /// يتحقق من بيانات الفاتورة السريعة المعدّلة ويحدّثها في قاعدة البيانات مع إعادة توزيع FIFO عند تغيّر المبلغ أو التاريخ.
    /// </summary>
    public async Task<Invoice> UpdateQuickAsync(Invoice invoice)
    {
        if (invoice is null)
        {
            throw new ArgumentNullException(nameof(invoice), "بيانات الفاتورة مطلوبة.");
        }

        if (string.IsNullOrWhiteSpace(invoice.Id))
        {
            throw new ArgumentException("معرّف الفاتورة مطلوب لإتمام التعديل.", nameof(invoice));
        }

        invoice.Id = invoice.Id.Trim();
        invoice.Total = Math.Round(invoice.Total, 0, MidpointRounding.AwayFromZero);
        if (invoice.Total <= 0m)
        {
            throw new ArgumentException("يرجى إدخال مبلغ صحيح أكبر من صفر.", nameof(invoice));
        }

        invoice.Notes = string.IsNullOrWhiteSpace(invoice.Notes) ? null : invoice.Notes.Trim();
        invoice.IsDetailed = false;
        invoice.Items = null;

        bool updated = await _invoiceRepository.UpdateAsync(invoice);
        if (!updated)
        {
            throw new InvalidOperationException("تعذّر العثور على الفاتورة المطلوب تعديلها.");
        }

        return invoice;
    }

    /// <summary>
    /// يتحقق من بيانات الفاتورة التفصيلية المعدّلة وأصنافها ويعيد حساب الإجمالي ويحدّثها في قاعدة البيانات.
    /// </summary>
    public async Task<Invoice> UpdateDetailedAsync(Invoice invoice)
    {
        if (invoice is null)
        {
            throw new ArgumentNullException(nameof(invoice), "بيانات الفاتورة مطلوبة.");
        }

        if (string.IsNullOrWhiteSpace(invoice.Id))
        {
            throw new ArgumentException("معرّف الفاتورة مطلوب لإتمام التعديل.", nameof(invoice));
        }

        if (invoice.Items is null || invoice.Items.Count == 0)
        {
            throw new ArgumentException("يرجى إضافة صنف واحد على الأقل للفاتورة التفصيلية.", nameof(invoice));
        }

        invoice.Id = invoice.Id.Trim();
        invoice.Notes = string.IsNullOrWhiteSpace(invoice.Notes) ? null : invoice.Notes.Trim();
        invoice.IsDetailed = true;
        invoice.Total = ValidateAndCalculateItemsTotal(invoice.Id, invoice.Items);

        bool updated = await _invoiceRepository.UpdateAsync(invoice);
        if (!updated)
        {
            throw new InvalidOperationException("تعذّر العثور على الفاتورة المطلوب تعديلها.");
        }

        return invoice;
    }

    /// <summary>
    /// يحذف الفاتورة وأصنافها وتوزيعات السداد المرتبطة بها حذفًا ناعمًا.
    /// </summary>
    public async Task<bool> SoftDeleteAsync(string invoiceId)
    {
        if (string.IsNullOrWhiteSpace(invoiceId))
        {
            throw new ArgumentException("معرّف الفاتورة مطلوب لإتمام الحذف.", nameof(invoiceId));
        }

        return await _invoiceRepository.SoftDeleteAsync(invoiceId.Trim());
    }

    /// <summary>
    /// يجلب اقتراحات أسماء المنتجات المطابقة لبداية ما كتبه التاجر مع آخر سعر مسجل لكل منتج.
    /// </summary>
    public async Task<List<(string ItemName, decimal LastUnitPrice)>> SearchItemSuggestionsAsync(string prefix, int limit = 6)
    {
        string trimmed = (prefix ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return new List<(string, decimal)>();
        }

        int safeLimit = Math.Clamp(limit, 1, 15);
        return await _invoiceRepository.SearchItemSuggestionsAsync(trimmed, safeLimit);
    }

    /// <summary>
    /// يرجع ملخصًا مختصرًا لمنتجات كل فاتورة تفصيلية لعميل محدد بصيغة «المنتج (السعر*الكمية=الإجمالي)، ...».
    /// </summary>
    public async Task<Dictionary<string, string>> GetDetailedItemsSummaryByCustomerAsync(string customerId)
    {
        if (string.IsNullOrWhiteSpace(customerId))
        {
            return new Dictionary<string, string>();
        }

        var groupedItems = await _invoiceRepository.GetItemsByCustomerIdAsync(customerId.Trim());
        var summaries = new Dictionary<string, string>(groupedItems.Count, StringComparer.Ordinal);

        foreach (var pair in groupedItems)
        {
            summaries[pair.Key] = string.Join("، ", pair.Value.Select(it =>
                InvoiceItemCalculator.FormatPdfItemSummary(it.ItemName, it.Quantity, it.UnitPrice)));
        }

        return summaries;
    }

    /// <summary>
    /// يبني رسالة عربية واضحة لتفاصيل الفاتورة (سريعة أو تفصيلية مع أصنافها) لإرسالها عبر واتساب أو SMS.
    /// </summary>
    public string BuildInvoiceMessage(TransactionItem transaction, List<InvoiceItem>? items, string storeName)
    {
        string safeStoreName = string.IsNullOrWhiteSpace(storeName) ? "أمان الديون" : storeName.Trim();
        string dateText = transaction.IssueDate.Length >= 10 ? transaction.IssueDate[..10] : transaction.IssueDate;
        decimal remaining = Math.Max(0m, transaction.Amount - transaction.SettledAmount);

        var lines = new List<string>
        {
            $"مرحباً {transaction.CustomerName}، معك متجر {safeStoreName}.",
            $"فاتورة رقم #INV-{transaction.Number} بتاريخ {dateText}",
            $"الإجمالي: {transaction.Amount:N0} {CurrencyHelper.Symbol} | المدفوع: {transaction.SettledAmount:N0} {CurrencyHelper.Symbol} | المتبقي: {remaining:N0} {CurrencyHelper.Symbol}"
        };

        if (items is { Count: > 0 })
        {
            lines.Add("الأصناف:");
            foreach (InvoiceItem item in items)
            {
                lines.Add($"- {item.ItemName} ({InvoiceItemCalculator.FormatLineOperation(item.Quantity, item.UnitPrice)})");
            }
        }

        if (!string.IsNullOrWhiteSpace(transaction.Notes))
        {
            lines.Add($"ملاحظة: {transaction.Notes.Trim()}");
        }

        lines.Add("شكراً لتعاملكم معنا.");
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// يجهّز المعرّف الفريد وتاريخ الإصدار ونظافة الملاحظات للفاتورة الجديدة (يُولد الرقم التسلسلي داخل معاملة الحفظ).
    /// </summary>
    private static void PrepareNewInvoiceMetadata(Invoice invoice, bool isDetailed)
    {
        invoice.Id = Guid.NewGuid().ToString();
        invoice.InvoiceNumber = 0;
        invoice.CustomerId = invoice.CustomerId.Trim();
        invoice.Notes = string.IsNullOrWhiteSpace(invoice.Notes) ? null : invoice.Notes.Trim();
        invoice.IsDetailed = isDetailed;
        invoice.IsDeleted = false;
        invoice.PaidAmount = 0m;
        invoice.IssueDate = string.IsNullOrWhiteSpace(invoice.IssueDate)
            ? DateTime.Now.ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture)
            : invoice.IssueDate.Trim();
    }

    /// <summary>
    /// يتحقق من كل صنف ويجهّز معرّفه ثم يحسب إجمالي الفاتورة بالريال اليمني الصحيح.
    /// </summary>
    private static decimal ValidateAndCalculateItemsTotal(string invoiceId, List<InvoiceItem> items)
    {
        decimal total = 0m;
        foreach (InvoiceItem item in items)
        {
            ValidateAndPrepareItem(invoiceId, item);
            total += InvoiceItemCalculator.CalculateLineTotal(item.Quantity, item.UnitPrice);
        }

        if (total <= 0m)
        {
            throw new ArgumentException("إجمالي الفاتورة بعد التقريب يجب أن يكون أكبر من صفر.", nameof(items));
        }

        return total;
    }

    /// <summary>
    /// يتحقق من صحة صنف واحد ويجهّز معرّفه وربطه بالفاتورة.
    /// </summary>
    private static void ValidateAndPrepareItem(string invoiceId, InvoiceItem item)
    {
        if (string.IsNullOrWhiteSpace(item.ItemName))
        {
            throw new ArgumentException("يرجى إدخال اسم كل صنف في الفاتورة.", nameof(item));
        }

        if (item.Quantity <= 0m)
        {
            throw new ArgumentException($"كمية الصنف «{item.ItemName}» يجب أن تكون أكبر من صفر.", nameof(item));
        }

        if (item.UnitPrice <= 0m)
        {
            throw new ArgumentException($"سعر الصنف «{item.ItemName}» يجب أن يكون أكبر من صفر.", nameof(item));
        }

        item.Id = Guid.NewGuid().ToString();
        item.InvoiceId = invoiceId;
        item.ItemName = item.ItemName.Trim();
        item.IsDeleted = false;
    }

    /// <summary>
    /// يتحقق من وجود كائن الفاتورة ومعرّف العميل.
    /// </summary>
    private static void ValidateCommonInvoiceFields(Invoice invoice)
    {
        if (invoice is null)
        {
            throw new ArgumentNullException(nameof(invoice), "بيانات الفاتورة مطلوبة.");
        }

        if (string.IsNullOrWhiteSpace(invoice.CustomerId))
        {
            throw new ArgumentException("يرجى اختيار الحساب قبل حفظ الفاتورة.", nameof(invoice));
        }
    }

    /// <summary>
    /// يتحقق أن رقم الصفحة وحجمها ضمن النطاق المسموح به.
    /// </summary>
    private static void ValidatePaging(int pageNumber, int pageSize)
    {
        if (pageNumber < PagingConstants.FirstPageNumber)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "رقم الصفحة يجب أن يكون 1 أو أكبر.");
        }

        if (pageSize < PagingConstants.FirstPageNumber || pageSize > PagingConstants.MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), "عدد العناصر في الصفحة خارج النطاق المسموح.");
        }
    }

    /// <summary>
    /// يتحقق هل نص البحث يمثّل رقم هاتف (أرقام ومسافات أو علامة + فقط).
    /// </summary>
    private static bool IsPhoneQuery(string query)
    {
        foreach (char character in query.Trim())
        {
            bool isAllowed = char.IsDigit(character) || character == ' ' || character == '-' || character == '+';
            if (!isAllowed)
            {
                return false;
            }
        }

        return true;
    }
}
