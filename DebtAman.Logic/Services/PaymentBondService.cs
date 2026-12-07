using DebtAman.Data.Models;
using DebtAman.Data.Repositories;
using DebtAman.Logic.Constants;
using DebtAman.Logic.Helpers;

namespace DebtAman.Logic.Services;

/// <summary>
/// كلاس طبقة المنطق المسؤول عن قواعد العمل وتوزيع سندات القبض (السداد) على الفواتير المفتوحة.
/// يعتمد على PaymentBondRepository وInvoiceRepository فقط بدون أي اتصال مباشر بـ SQLite أو الواجهة.
/// </summary>
public class PaymentBondService
{
    // مراجع مستودعات طبقة البيانات المحقونة عبر الـ Constructor.
    private readonly PaymentBondRepository _paymentBondRepository;
    private readonly InvoiceRepository _invoiceRepository;

    // صيغة التاريخ والوقت القياسية المعتمدة في مخطط قاعدة البيانات.
    private const string IsoDateTimeFormat = "yyyy-MM-ddTHH:mm:ss";

    /// <summary>
    /// يهيئ خدمة سندات القبض بمستودعي السندات والفواتير.
    /// </summary>
    public PaymentBondService(PaymentBondRepository paymentBondRepository, InvoiceRepository invoiceRepository)
    {
        _paymentBondRepository = paymentBondRepository;
        _invoiceRepository = invoiceRepository;
    }

    /// <summary>
    /// يتحقق من سند القبض، ويوزّع مبلغه تلقائيًا على فواتير العميل المفتوحة (الأقدم أولًا)، ثم يحفظه.
    /// </summary>
    /// <param name="bond">بيانات سند القبض المراد تسجيله.</param>
    /// <returns>سند القبض بعد توليد رقمه وتوزيعاته وحفظه.</returns>
    public async Task<PaymentBond> AddAsync(PaymentBond bond)
    {
        // نتحقق من صحة العميل والمبلغ قبل الحفظ.
        ValidateBond(bond);

        // نجهّز المعرّف والرقم التسلسلي وتاريخ الإصدار.
        await PrepareNewBondMetadataAsync(bond);

        // نوزّع مبلغ السند تلقائيًا على الفواتير غير المسدّدة (الأقدم أولًا FIFO).
        bond.Allocations = await BuildAutomaticAllocationsAsync(bond);
        bond.AllocatedAmount = bond.Allocations.Sum(a => a.AllocatedAmount);

        // نحفظ السند وتوزيعاته ونحدّث آخر حركة للعميل داخل معاملة واحدة.
        await _paymentBondRepository.AddWithAllocationsAsync(bond);
        return bond;
    }

    /// <summary>
    /// يجلب سند قبض نشطًا واحدًا بمعرّفه مع تفاصيل توزيعاته.
    /// </summary>
    public async Task<PaymentBond?> GetByIdWithAllocationsAsync(string bondId)
    {
        if (string.IsNullOrWhiteSpace(bondId))
        {
            throw new ArgumentException("معرّف سند القبض مطلوب.", nameof(bondId));
        }

        return await _paymentBondRepository.GetByIdWithAllocationsAsync(bondId.Trim());
    }

    /// <summary>
    /// يجلب سندات القبض النشطة لعميل محدد (الأحدث أولًا) مع دعم التصفح بالصفحات.
    /// </summary>
    public async Task<List<PaymentBond>> GetByCustomerIdAsync(
        string customerId,
        int pageNumber = PagingConstants.FirstPageNumber,
        int pageSize = PagingConstants.DefaultPageSize)
    {
        if (string.IsNullOrWhiteSpace(customerId))
        {
            throw new ArgumentException("معرّف العميل مطلوب.", nameof(customerId));
        }

        ValidatePaging(pageNumber, pageSize);
        return await _paymentBondRepository.GetByCustomerIdAsync(customerId.Trim(), pageNumber, pageSize);
    }

    /// <summary>
    /// يبحث عن سندات القبض بذكاء: برقم هاتف العميل إذا كان النص أرقامًا، أو باسم العميل.
    /// </summary>
    public async Task<List<PaymentBond>> SearchAsync(
        string query,
        int pageNumber = PagingConstants.FirstPageNumber,
        int pageSize = PagingConstants.DefaultPageSize)
    {
        ValidatePaging(pageNumber, pageSize);
        if (string.IsNullOrWhiteSpace(query))
        {
            return new List<PaymentBond>();
        }

        string normalizedQuery = DigitNormalizer.NormalizeToEnglishDigits(query);
        if (IsPhoneQuery(normalizedQuery))
        {
            return await _paymentBondRepository.SearchByCustomerPhoneAsync(normalizedQuery, pageNumber, pageSize);
        }

        return await _paymentBondRepository.SearchByCustomerNameAsync(query, pageNumber, pageSize);
    }

    /// <summary>
    /// يحذف سند القبض وتوزيعاته حذفًا ناعمًا داخل معاملة واحدة.
    /// </summary>
    public async Task<bool> SoftDeleteAsync(string bondId)
    {
        if (string.IsNullOrWhiteSpace(bondId))
        {
            throw new ArgumentException("معرّف سند القبض مطلوب لإتمام الحذف.", nameof(bondId));
        }

        return await _paymentBondRepository.SoftDeleteAsync(bondId.Trim());
    }

    /// <summary>
    /// يبني رسالة إيصال عربية واضحة لتفاصيل سند القبض لإرسالها للعميل عبر واتساب أو SMS.
    /// </summary>
    /// <param name="transaction">بيانات حركة سند القبض.</param>
    /// <param name="storeName">اسم المتجر.</param>
    /// <returns>نص رسالة الإيصال الجاهز للإرسال.</returns>
    public string BuildReceiptMessage(TransactionItem transaction, string storeName)
    {
        string safeStoreName = string.IsNullOrWhiteSpace(storeName) ? "أمان الديون" : storeName.Trim();
        string dateText = transaction.IssueDate.Length >= 10 ? transaction.IssueDate[..10] : transaction.IssueDate;
        string notesPart = string.IsNullOrWhiteSpace(transaction.Notes) ? string.Empty : $" | ملاحظة: {transaction.Notes.Trim()}";

        return $"مرحباً {transaction.CustomerName}، معك متجر {safeStoreName}. تم استلام مبلغ {transaction.Amount:N0} ر.ي بموجب سند قبض رقم #RC-{transaction.Number} بتاريخ {dateText}{notesPart}. شكراً لتعاملكم معنا.";
    }

    /// <summary>
    /// يجهّز المعرّف والرقم التسلسلي وتاريخ الإصدار ونظافة الملاحظات لسند القبض الجديد.
    /// </summary>
    private async Task PrepareNewBondMetadataAsync(PaymentBond bond)
    {
        bond.Id = Guid.NewGuid().ToString();
        bond.BondNumber = await _paymentBondRepository.GetNextBondNumberAsync();
        bond.CustomerId = bond.CustomerId.Trim();
        bond.Notes = string.IsNullOrWhiteSpace(bond.Notes) ? null : bond.Notes.Trim();
        bond.IsDeleted = false;
        bond.IssueDate = string.IsNullOrWhiteSpace(bond.IssueDate)
            ? DateTime.Now.ToString(IsoDateTimeFormat)
            : bond.IssueDate.Trim();
    }

    /// <summary>
    /// يوزّع مبلغ السند تلقائيًا على فواتير العميل غير المسدّدة بالكامل من الأقدم إلى الأحدث (FIFO).
    /// إذا كان مبلغ السند أكبر من الفواتير المفتوحة، يبقى الفائض رصيدًا دائنًا للعميل.
    /// </summary>
    private async Task<List<PaymentAllocation>> BuildAutomaticAllocationsAsync(PaymentBond bond)
    {
        var allocations = new List<PaymentAllocation>();
        List<Invoice> unpaidInvoices = await _invoiceRepository.GetUnpaidByCustomerIdAsync(bond.CustomerId);
        decimal remainingAmount = bond.Amount;

        foreach (Invoice invoice in unpaidInvoices)
        {
            if (remainingAmount <= 0m)
            {
                break;
            }

            decimal invoiceRemaining = invoice.Total - invoice.PaidAmount;
            if (invoiceRemaining <= 0m)
            {
                continue;
            }

            decimal allocated = Math.Min(remainingAmount, invoiceRemaining);
            allocations.Add(new PaymentAllocation
            {
                Id = Guid.NewGuid().ToString(),
                PaymentBondId = bond.Id,
                InvoiceId = invoice.Id,
                AllocatedAmount = allocated,
                IsDeleted = false
            });

            remainingAmount -= allocated;
        }

        return allocations;
    }

    /// <summary>
    /// يتحقق من صحة بيانات سند القبض قبل الحفظ.
    /// </summary>
    private static void ValidateBond(PaymentBond bond)
    {
        if (bond is null)
        {
            throw new ArgumentNullException(nameof(bond), "بيانات سند القبض مطلوبة.");
        }

        if (string.IsNullOrWhiteSpace(bond.CustomerId))
        {
            throw new ArgumentException("يرجى اختيار العميل قبل حفظ سند القبض.", nameof(bond));
        }

        if (bond.Amount <= 0m)
        {
            throw new ArgumentException("يرجى إدخال مبلغ سداد صحيح أكبر من صفر.", nameof(bond));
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
