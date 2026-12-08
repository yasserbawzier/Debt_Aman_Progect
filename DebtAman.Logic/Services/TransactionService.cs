using DebtAman.Data.Models;
using DebtAman.Data.Repositories;
using DebtAman.Logic.Constants;
using DebtAman.Logic.Helpers;

namespace DebtAman.Logic.Services;

/// <summary>
/// كلاس طبقة المنطق المسؤول عن جلب وتصفية والبحث في الحركات الموحّدة (الفواتير + سندات القبض)
/// وحساب ملخص كشف حساب العميل (إجمالي الفواتير، إجمالي السداد، والرصيد المستحق).
/// </summary>
public class TransactionService
{
    private readonly TransactionRepository _transactionRepository;

    public TransactionService(TransactionRepository transactionRepository)
    {
        _transactionRepository = transactionRepository;
    }

    /// <summary>
    /// يجلب دفعة من الحركات الموحّدة (20 بـ 20) مرتبة من الأحدث للأقدم بعد التحقق من معاملات التصفح.
    /// </summary>
    public async Task<List<TransactionItem>> GetPagedAsync(TransactionQuery query)
    {
        if (query is null)
        {
            throw new ArgumentNullException(nameof(query), "معاملات جلب الحركات مطلوبة.");
        }

        ValidatePaging(query.PageNumber, query.PageSize);
        return await _transactionRepository.GetPagedAsync(NormalizeQuery(query));
    }

    /// <summary>
    /// يجلب جميع حركات عميل محدد ضمن الفلتر الحالي مرتبة من الأقدم للأحدث لتصدير كشف الحساب PDF.
    /// </summary>
    public async Task<List<TransactionItem>> GetCustomerStatementForExportAsync(TransactionQuery query)
    {
        if (query is null || string.IsNullOrWhiteSpace(query.CustomerId))
        {
            throw new ArgumentException("معرّف العميل مطلوب لتصدير كشف الحساب.", nameof(query));
        }

        return await _transactionRepository.GetAllForCustomerExportAsync(NormalizeQuery(query));
    }

    /// <summary>
    /// يرجع العدد الإجمالي للحركات المطابقة لمعاملات الاستعلام (للعرض في شاشة الحركات أو كشف الحساب).
    /// </summary>
    public async Task<int> GetTotalCountAsync(TransactionQuery query)
    {
        if (query is null)
        {
            throw new ArgumentNullException(nameof(query), "معاملات عدّ الحركات مطلوبة.");
        }

        return await _transactionRepository.GetTotalCountAsync(NormalizeQuery(query));
    }

    /// <summary>
    /// يرجع العدد الإجمالي للحركات المطابقة للفلتر والبحث (اختصار ملائم لشاشة الحركات).
    /// </summary>
    public async Task<int> GetTotalCountAsync(
        TransactionFilter filter = TransactionFilter.All,
        string? searchText = null,
        string? customerId = null)
    {
        var query = new TransactionQuery
        {
            Filter = filter,
            SearchText = searchText,
            CustomerId = customerId
        };

        return await GetTotalCountAsync(query);
    }

    /// <summary>
    /// يحسب ملخص كشف حساب عميل محدد: إجمالي الفواتير، إجمالي السداد، والرصيد الصافي.
    /// </summary>
    public async Task<(decimal TotalInvoices, decimal TotalPayments, decimal Balance)> GetCustomerSummaryAsync(string customerId)
    {
        if (string.IsNullOrWhiteSpace(customerId))
        {
            throw new ArgumentException("معرّف العميل مطلوب.", nameof(customerId));
        }

        (decimal totalInvoices, decimal totalPayments) = await _transactionRepository.GetCustomerTotalsAsync(customerId.Trim());
        return (totalInvoices, totalPayments, totalInvoices - totalPayments);
    }

    /// <summary>
    /// يحسب الملخص المفتوح فقط للعميل باستخدام دالة الملخص الحالية دون جمع الفواتير أو السندات المغلقة:
    /// يرجع قيمة الفواتير المتبقية عليه، وقيمة السندات غير المغلقة التي له، والرصيد الصافي.
    /// </summary>
    public async Task<(decimal OpenInvoices, decimal OpenPayments, decimal Balance)> GetCustomerOpenSummaryAsync(string customerId)
    {
        // نعتمد على الرصيد الصافي المحسوب بـ SUM مع التوزيع التلقائي (FIFO) للفواتير والسندات.
        (_, _, decimal balance) = await GetCustomerSummaryAsync(customerId);
        decimal openInvoices = balance > 0m ? balance : 0m;
        decimal openPayments = balance < 0m ? Math.Abs(balance) : 0m;
        return (openInvoices, openPayments, balance);
    }

    private static TransactionQuery NormalizeQuery(TransactionQuery query)
    {
        return new TransactionQuery
        {
            Filter = query.Filter,
            SearchText = NormalizeSearchText(query.SearchText),
            CustomerId = string.IsNullOrWhiteSpace(query.CustomerId) ? null : query.CustomerId.Trim(),
            FromDate = query.FromDate,
            ToDate = query.ToDate,
            UnpaidInvoicesOnly = query.UnpaidInvoicesOnly,
            PageNumber = query.PageNumber,
            PageSize = query.PageSize
        };
    }

    private static string? NormalizeSearchText(string? searchText)
    {
        if (string.IsNullOrWhiteSpace(searchText))
        {
            return null;
        }

        return DigitNormalizer.NormalizeToEnglishDigits(searchText.Trim());
    }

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
}
