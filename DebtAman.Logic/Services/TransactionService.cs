using System.Globalization;
using DebtAman.Data.Models;
using DebtAman.Data.Repositories;
using DebtAman.Logic.Constants;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Models;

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
        string? customerId = null,
        CustomerAccountType? accountType = null)
    {
        var query = new TransactionQuery
        {
            Filter = filter,
            SearchText = searchText,
            CustomerId = customerId,
            AccountType = accountType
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

    /// <summary>
    /// يحدّد تلقائيًا نطاق الحركات «من آخر إقفال» (آخر لحظة وصل فيها الرصيد التراكمي إلى 0 بالضبط).
    /// - إذا لم يتصفّر الحساب من قبل: يعيد النطاق من أول حركة إلى آخر حركة.
    /// - إذا كان الحساب مسدّدًا حاليًا (الرصيد = 0): يعيد آخر دورة حساب كاملة (من الإقفال السابق حتى الإقفال الحالي).
    /// - إذا دفع زيادة فصار له رصيد دائن (سالب) دون المرور بالصفر: يبدأ من آخر تصفير حقيقي (= 0) لضمان تطابق الرصيد 100%.
    /// </summary>
    public async Task<CustomerClosureRange?> GetLastClosureRangeAsync(string customerId)
    {
        if (string.IsNullOrWhiteSpace(customerId))
        {
            throw new ArgumentException("معرّف العميل مطلوب.", nameof(customerId));
        }

        var timeline = await _transactionRepository.GetCustomerChronologicalTimelineAsync(customerId.Trim());
        if (timeline.Count == 0)
        {
            return null;
        }

        var zeroIndices = new List<int>();
        decimal runningBalance = 0m;

        for (int i = 0; i < timeline.Count; i++)
        {
            runningBalance += timeline[i].TypeCode == 0 ? timeline[i].Amount : -timeline[i].Amount;
            if (runningBalance == 0m)
            {
                zeroIndices.Add(i);
            }
        }

        bool isCurrentlySettled = zeroIndices.Count > 0 && zeroIndices[^1] == timeline.Count - 1;
        int closureIndex;

        if (zeroIndices.Count == 0)
        {
            closureIndex = -1;
        }
        else if (isCurrentlySettled)
        {
            closureIndex = zeroIndices.Count >= 2 ? zeroIndices[^2] : -1;
        }
        else
        {
            closureIndex = zeroIndices[^1];
        }

        int startIndex = closureIndex + 1;
        DateTime fromDate = ParseIssueDateOrToday(timeline[startIndex].IssueDate);
        DateTime toDate = ParseIssueDateOrToday(timeline[^1].IssueDate);

        if (closureIndex >= 0)
        {
            var boundary = timeline[closureIndex];
            return new CustomerClosureRange(
                FromDate: fromDate,
                ToDate: toDate,
                AfterIssueDate: boundary.IssueDate,
                AfterTypeCode: boundary.TypeCode,
                AfterNumber: boundary.Number,
                AfterId: boundary.Id,
                HasPreviousClosure: true,
                IsCurrentlySettled: isCurrentlySettled);
        }

        return new CustomerClosureRange(
            FromDate: fromDate,
            ToDate: toDate,
            AfterIssueDate: null,
            AfterTypeCode: null,
            AfterNumber: null,
            AfterId: null,
            HasPreviousClosure: false,
            IsCurrentlySettled: isCurrentlySettled);
    }

    private static DateTime ParseIssueDateOrToday(string issueDate)
    {
        if (DateTime.TryParse(issueDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed))
        {
            return parsed.Date;
        }

        return DateTime.Today;
    }

    private static TransactionQuery NormalizeQuery(TransactionQuery query)
    {
        return new TransactionQuery
        {
            Filter = query.Filter,
            SearchText = NormalizeSearchText(query.SearchText),
            CustomerId = string.IsNullOrWhiteSpace(query.CustomerId) ? null : query.CustomerId.Trim(),
            AccountType = query.AccountType,
            FromDate = query.FromDate,
            ToDate = query.ToDate,
            AfterIssueDate = string.IsNullOrWhiteSpace(query.AfterIssueDate) ? null : query.AfterIssueDate.Trim(),
            AfterTypeCode = query.AfterTypeCode,
            AfterNumber = query.AfterNumber,
            AfterId = string.IsNullOrWhiteSpace(query.AfterId) ? null : query.AfterId.Trim(),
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
