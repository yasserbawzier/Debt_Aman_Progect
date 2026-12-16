using System.Globalization;
using DebtAman.Data.Database;
using DebtAman.Data.Models;
using Microsoft.Data.Sqlite;

namespace DebtAman.Data.Repositories;

/// <summary>
/// مستودع طبقة البيانات المسؤول عن جلب الحركات الموحّدة (الفواتير + سندات القبض) بـ UNION ALL
/// مرتبة من الأحدث للأقدم مع Paging دقيق (20 بـ 20) ودعم الفلترة والبحث ونطاق التاريخ وكشف الحساب.
/// </summary>
public class TransactionRepository
{
    // مصنع فتح اتصالات SQLite المحقون عبر الـ Constructor.
    private readonly SqliteConnectionFactory _connectionFactory;

    // جزء الفواتير في الاستعلام الموحّد (TypeCode = 0 يمثّل فاتورة).
    private const string InvoicesUnionPartSql = """
        SELECT
            i."id" AS "Id",
            0 AS "TypeCode",
            i."InvoiceNumber" AS "Number",
            i."CustomerId" AS "CustomerId",
            c."Name" AS "CustomerName",
            c."Phone" AS "CustomerPhone",
            i."Total" AS "Amount",
            COALESCE((SELECT SUM(pa."AllocatedAmount") FROM "PaymentAllocations" pa WHERE pa."InvoiceId" = i."id" AND pa."IsDeleted" = 0), 0) AS "SettledAmount",
            i."IsDetailed" AS "IsDetailed",
            i."Notes" AS "Notes",
            i."IssueDate" AS "IssueDate"
        FROM "Invoices" i
        INNER JOIN "Customers" c ON c."id" = i."CustomerId"
        WHERE i."IsDeleted" = 0 AND c."IsDeleted" = 0
        """;

    // جزء سندات القبض في الاستعلام الموحّد (TypeCode = 1 يمثّل سند قبض).
    private const string PaymentBondsUnionPartSql = """
        SELECT
            pb."id" AS "Id",
            1 AS "TypeCode",
            pb."BondNumber" AS "Number",
            pb."CustomerId" AS "CustomerId",
            c."Name" AS "CustomerName",
            c."Phone" AS "CustomerPhone",
            pb."Amount" AS "Amount",
            COALESCE((SELECT SUM(pa."AllocatedAmount") FROM "PaymentAllocations" pa WHERE pa."PaymentBondId" = pb."id" AND pa."IsDeleted" = 0), 0) AS "SettledAmount",
            0 AS "IsDetailed",
            pb."Notes" AS "Notes",
            pb."IssueDate" AS "IssueDate"
        FROM "PaymentBonds" pb
        INNER JOIN "Customers" c ON c."id" = pb."CustomerId"
        WHERE pb."IsDeleted" = 0 AND c."IsDeleted" = 0
        """;

    // شرط التصفية المشترك (العميل + البحث + نطاق التاريخ + الفواتير غير المسددة فقط).
    private const string SharedFilterWhereSql = """
        WHERE (@customerId IS NULL OR t."CustomerId" = @customerId)
          AND (@fromDate IS NULL OR t."IssueDate" >= @fromDate)
          AND (@toDate IS NULL OR t."IssueDate" <= @toDate)
          AND (@unpaidOnly = 0 OR (t."TypeCode" = 0 AND t."SettledAmount" < t."Amount"))
          AND (
            @searchPattern IS NULL
            OR t."CustomerName" LIKE @searchPattern
            OR t."CustomerPhone" LIKE @searchPattern
            OR CAST(t."Number" AS TEXT) LIKE @searchPattern
          )
        """;

    // استعلام حساب ملخص العميل (إجمالي الفواتير النشطة + إجمالي السدادات النشطة) بـ SUM في استعلام واحد.
    private const string SelectCustomerSummarySql = """
        SELECT
            COALESCE((SELECT SUM(i."Total") FROM "Invoices" i WHERE i."CustomerId" = @customerId AND i."IsDeleted" = 0), 0) AS "TotalInvoices",
            COALESCE((SELECT SUM(p."Amount") FROM "PaymentBonds" p WHERE p."CustomerId" = @customerId AND p."IsDeleted" = 0), 0) AS "TotalPayments";
        """;

    /// <summary>
    /// يهيئ مستودع الحركات بمصنع فتح اتصالات SQLite.
    /// </summary>
    public TransactionRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>
    /// يجلب صفحة من الحركات الموحّدة (20 بـ 20) مرتبة من الأحدث للأقدم حسب الفلتر والبحث والتاريخ.
    /// </summary>
    public async Task<List<TransactionItem>> GetPagedAsync(TransactionQuery query)
    {
        int offset = (query.PageNumber - 1) * query.PageSize;
        TransactionFilter effectiveFilter = query.UnpaidInvoicesOnly ? TransactionFilter.InvoicesOnly : query.Filter;
        string sourceSql = BuildUnionSourceSql(effectiveFilter);

        string fullSql = $"""
            SELECT *
            FROM ({sourceSql}) t
            {SharedFilterWhereSql}
            ORDER BY t."IssueDate" DESC
            LIMIT @pageSize OFFSET @offset;
            """;

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = fullSql;
        AddFilterParameters(command, query);
        command.Parameters.AddWithValue("@pageSize", query.PageSize);
        command.Parameters.AddWithValue("@offset", offset);

        return await ReadTransactionsAsync(command);
    }

    /// <summary>
    /// يجلب جميع حركات عميل محدد المطابقة للفلتر الحالي مرتبة من الأقدم للأحدث لتوليد كشف الحساب PDF برصيد تراكمي دقيق.
    /// </summary>
    public async Task<List<TransactionItem>> GetAllForCustomerExportAsync(TransactionQuery query)
    {
        TransactionFilter effectiveFilter = query.UnpaidInvoicesOnly ? TransactionFilter.InvoicesOnly : query.Filter;
        string sourceSql = BuildUnionSourceSql(effectiveFilter);

        string fullSql = $"""
            SELECT *
            FROM ({sourceSql}) t
            {SharedFilterWhereSql}
            ORDER BY t."IssueDate" ASC, t."Number" ASC;
            """;

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = fullSql;
        AddFilterParameters(command, query);

        return await ReadTransactionsAsync(command);
    }

    /// <summary>
    /// يرجع العدد الإجمالي للحركات المطابقة لمعاملات الاستعلام (للعرض في الترويسة أو كشف الحساب).
    /// </summary>
    public async Task<int> GetTotalCountAsync(TransactionQuery query)
    {
        TransactionFilter effectiveFilter = query.UnpaidInvoicesOnly ? TransactionFilter.InvoicesOnly : query.Filter;
        string sourceSql = BuildUnionSourceSql(effectiveFilter);

        string countSql = $"""
            SELECT COUNT(*)
            FROM ({sourceSql}) t
            {SharedFilterWhereSql};
            """;

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = countSql;
        AddFilterParameters(command, query);

        object? result = await command.ExecuteScalarAsync();
        return Convert.ToInt32(result ?? 0);
    }

    /// <summary>
    /// يحسب إجمالي فواتير العميل النشطة وإجمالي سندات قبضه النشطة بـ SUM داخل SQLite.
    /// </summary>
    public async Task<(decimal TotalInvoices, decimal TotalPayments)> GetCustomerTotalsAsync(string customerId)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectCustomerSummarySql;
        command.Parameters.AddWithValue("@customerId", customerId);

        await using var reader = await command.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            decimal totalInvoices = reader.IsDBNull(0) ? 0m : Convert.ToDecimal(reader.GetInt64(0));
            decimal totalPayments = reader.IsDBNull(1) ? 0m : Convert.ToDecimal(reader.GetInt64(1));
            return (totalInvoices, totalPayments);
        }

        return (0m, 0m);
    }

    private static string BuildUnionSourceSql(TransactionFilter filter)
    {
        return filter switch
        {
            TransactionFilter.InvoicesOnly => InvoicesUnionPartSql,
            TransactionFilter.PaymentBondsOnly => PaymentBondsUnionPartSql,
            _ => $"{InvoicesUnionPartSql}\nUNION ALL\n{PaymentBondsUnionPartSql}"
        };
    }

    private static void AddFilterParameters(SqliteCommand command, TransactionQuery query)
    {
        object customerIdValue = string.IsNullOrWhiteSpace(query.CustomerId) ? DBNull.Value : query.CustomerId.Trim();
        object searchPatternValue = string.IsNullOrWhiteSpace(query.SearchText) ? DBNull.Value : $"%{query.SearchText.Trim()}%";
        object fromDateValue = query.FromDate.HasValue ? query.FromDate.Value.Date.ToString("yyyy-MM-ddT00:00:00", CultureInfo.InvariantCulture) : DBNull.Value;
        object toDateValue = query.ToDate.HasValue ? query.ToDate.Value.Date.ToString("yyyy-MM-ddT23:59:59", CultureInfo.InvariantCulture) : DBNull.Value;

        command.Parameters.AddWithValue("@customerId", customerIdValue);
        command.Parameters.AddWithValue("@searchPattern", searchPatternValue);
        command.Parameters.AddWithValue("@fromDate", fromDateValue);
        command.Parameters.AddWithValue("@toDate", toDateValue);
        command.Parameters.AddWithValue("@unpaidOnly", query.UnpaidInvoicesOnly ? 1 : 0);
    }

    private static async Task<List<TransactionItem>> ReadTransactionsAsync(SqliteCommand command)
    {
        var items = new List<TransactionItem>();

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(MapTransactionItem(reader));
        }

        return items;
    }

    private static TransactionItem MapTransactionItem(SqliteDataReader reader)
    {
        return new TransactionItem
        {
            Id = reader.GetString(0),
            Type = reader.GetInt32(1) == 0 ? TransactionType.Invoice : TransactionType.PaymentBond,
            Number = reader.GetInt32(2),
            CustomerId = reader.GetString(3),
            CustomerName = reader.GetString(4),
            CustomerPhone = reader.IsDBNull(5) ? null : reader.GetString(5),
            Amount = Convert.ToDecimal(reader.GetInt64(6)),
            SettledAmount = reader.IsDBNull(7) ? 0m : Convert.ToDecimal(reader.GetInt64(7)),
            IsDetailed = reader.GetBoolean(8),
            Notes = reader.IsDBNull(9) ? null : reader.GetString(9),
            IssueDate = reader.GetString(10)
        };
    }
}
