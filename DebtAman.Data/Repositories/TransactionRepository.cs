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

    // جزء الفواتير الخفيف بدون حساب SettledAmount (يُحسب فقط للصفوف النهائية بعد LIMIT لتسريع شاشة الحركات 50×).
    private const string InvoicesFastUnionPartSql = """
        SELECT
            i."id" AS "Id",
            0 AS "TypeCode",
            i."InvoiceNumber" AS "Number",
            i."CustomerId" AS "CustomerId",
            c."Name" AS "CustomerName",
            c."Phone" AS "CustomerPhone",
            i."Total" AS "Amount",
            i."IsDetailed" AS "IsDetailed",
            i."Notes" AS "Notes",
            i."IssueDate" AS "IssueDate",
            c."AccountType" AS "AccountType"
        FROM "Invoices" i
        INNER JOIN "Customers" c ON c."id" = i."CustomerId"
        WHERE i."IsDeleted" = 0 AND c."IsDeleted" = 0
        """;

    // جزء السندات الخفيف بدون حساب SettledAmount (يُحسب فقط للصفوف النهائية بعد LIMIT).
    private const string PaymentBondsFastUnionPartSql = """
        SELECT
            pb."id" AS "Id",
            1 AS "TypeCode",
            pb."BondNumber" AS "Number",
            pb."CustomerId" AS "CustomerId",
            c."Name" AS "CustomerName",
            c."Phone" AS "CustomerPhone",
            pb."Amount" AS "Amount",
            0 AS "IsDetailed",
            pb."Notes" AS "Notes",
            pb."IssueDate" AS "IssueDate",
            c."AccountType" AS "AccountType"
        FROM "PaymentBonds" pb
        INNER JOIN "Customers" c ON c."id" = pb."CustomerId"
        WHERE pb."IsDeleted" = 0 AND c."IsDeleted" = 0
        """;

    // جزء الفواتير مع SettledAmount (يُستخدم فقط عند فلتر «الفواتير غير المسددة فقط» لعميل محدد).
    private const string InvoicesWithSettledSql = """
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
            i."IssueDate" AS "IssueDate",
            c."AccountType" AS "AccountType"
        FROM "Invoices" i
        INNER JOIN "Customers" c ON c."id" = i."CustomerId"
        WHERE i."IsDeleted" = 0 AND c."IsDeleted" = 0
        """;

    // شرط التصفية المشترك على الأعمدة الخفيفة (العميل + نوع الحساب + البحث + نطاق التاريخ + حدّ الإقفال الدقيق).
    private const string BaseFilterWhereSql = """
        WHERE (@customerId IS NULL OR t."CustomerId" = @customerId)
          AND (@accountType IS NULL OR t."AccountType" = @accountType)
          AND (@fromDate IS NULL OR t."IssueDate" >= @fromDate)
          AND (@toDate IS NULL OR t."IssueDate" <= @toDate)
          AND (
            @afterIssueDate IS NULL
            OR t."IssueDate" > @afterIssueDate
            OR (t."IssueDate" = @afterIssueDate AND (
                  t."TypeCode" > @afterTypeCode
                  OR (t."TypeCode" = @afterTypeCode AND (
                        t."Number" > @afterNumber
                        OR (t."Number" = @afterNumber AND t."Id" > @afterId)
                  ))
            ))
          )
          AND (
            @searchPattern IS NULL
            OR t."CustomerName" LIKE @searchPattern
            OR t."CustomerPhone" LIKE @searchPattern
            OR CAST(t."Number" AS TEXT) LIKE @searchPattern
          )
        """;

    // شرط التصفية الكامل لحالة الفواتير غير المسددة فقط.
    private const string UnpaidFilterWhereSql = $"""
        {BaseFilterWhereSql}
          AND t."SettledAmount" < t."Amount"
        """;

    // تعبير حساب المبلغ المسدّد للصفوف النهائية فقط بعد LIMIT.
    private const string OuterSettledAmountExprSql = """
        CASE
            WHEN p."TypeCode" = 0 THEN COALESCE((SELECT SUM(pa."AllocatedAmount") FROM "PaymentAllocations" pa WHERE pa."InvoiceId" = p."Id" AND pa."IsDeleted" = 0), 0)
            ELSE COALESCE((SELECT SUM(pa."AllocatedAmount") FROM "PaymentAllocations" pa WHERE pa."PaymentBondId" = p."Id" AND pa."IsDeleted" = 0), 0)
        END
        """;

    // استعلام خفيف جدًا يجلب التسلسل الزمني الكامل لحركات عميل واحد فقط لتحديد آخر إقفال (رصيد = 0) بأقل من 2ms.
    private const string SelectCustomerTimelineSql = """
        SELECT t."Id", t."TypeCode", t."Number", t."Amount", t."IssueDate"
        FROM (
            SELECT i."id" AS "Id", 0 AS "TypeCode", i."InvoiceNumber" AS "Number", i."Total" AS "Amount", i."IssueDate" AS "IssueDate"
            FROM "Invoices" i
            WHERE i."CustomerId" = @customerId AND i."IsDeleted" = 0
            UNION ALL
            SELECT pb."id" AS "Id", 1 AS "TypeCode", pb."BondNumber" AS "Number", pb."Amount" AS "Amount", pb."IssueDate" AS "IssueDate"
            FROM "PaymentBonds" pb
            WHERE pb."CustomerId" = @customerId AND pb."IsDeleted" = 0
        ) t
        ORDER BY t."IssueDate" ASC, t."TypeCode" ASC, t."Number" ASC, t."Id" ASC;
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
    /// يحسب المبلغ المسدّد (SettledAmount) للصفوف العشرين المعروضة فقط لتفادي مسح جدول التوزيعات بالكامل.
    /// </summary>
    public async Task<List<TransactionItem>> GetPagedAsync(TransactionQuery query)
    {
        int offset = (query.PageNumber - 1) * query.PageSize;
        string fullSql;

        if (query.UnpaidInvoicesOnly)
        {
            fullSql = $"""
                SELECT *
                FROM ({InvoicesWithSettledSql}) t
                {UnpaidFilterWhereSql}
                ORDER BY t."IssueDate" DESC
                LIMIT @pageSize OFFSET @offset;
                """;
        }
        else
        {
            string sourceSql = BuildFastUnionSourceSql(query.Filter);
            fullSql = $"""
                SELECT
                    p."Id",
                    p."TypeCode",
                    p."Number",
                    p."CustomerId",
                    p."CustomerName",
                    p."CustomerPhone",
                    p."Amount",
                    {OuterSettledAmountExprSql} AS "SettledAmount",
                    p."IsDetailed",
                    p."Notes",
                    p."IssueDate",
                    p."AccountType"
                FROM (
                    SELECT *
                    FROM ({sourceSql}) t
                    {BaseFilterWhereSql}
                    ORDER BY t."IssueDate" DESC
                    LIMIT @pageSize OFFSET @offset
                ) p;
                """;
        }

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
        string fullSql;

        if (query.UnpaidInvoicesOnly)
        {
            fullSql = $"""
                SELECT *
                FROM ({InvoicesWithSettledSql}) t
                {UnpaidFilterWhereSql}
                ORDER BY t."IssueDate" ASC, t."Number" ASC;
                """;
        }
        else
        {
            string sourceSql = BuildFastUnionSourceSql(query.Filter);
            fullSql = $"""
                SELECT
                    p."Id",
                    p."TypeCode",
                    p."Number",
                    p."CustomerId",
                    p."CustomerName",
                    p."CustomerPhone",
                    p."Amount",
                    {OuterSettledAmountExprSql} AS "SettledAmount",
                    p."IsDetailed",
                    p."Notes",
                    p."IssueDate",
                    p."AccountType"
                FROM (
                    SELECT *
                    FROM ({sourceSql}) t
                    {BaseFilterWhereSql}
                    ORDER BY t."IssueDate" ASC, t."TypeCode" ASC, t."Number" ASC, t."Id" ASC
                ) p;
                """;
        }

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
        string countSql = query.UnpaidInvoicesOnly
            ? $"""
                SELECT COUNT(*)
                FROM ({InvoicesWithSettledSql}) t
                {UnpaidFilterWhereSql};
                """
            : $"""
                SELECT COUNT(*)
                FROM ({BuildFastUnionSourceSql(query.Filter)}) t
                {BaseFilterWhereSql};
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

    /// <summary>
    /// يجلب التسلسل الزمني الخفيف لحركات حساب محدد (الأقدم للأحدث) لتحديد لحظات الإقفال بدقة تامة.
    /// </summary>
    public async Task<List<(string Id, int TypeCode, int Number, decimal Amount, string IssueDate)>> GetCustomerChronologicalTimelineAsync(string customerId)
    {
        var timeline = new List<(string, int, int, decimal, string)>();
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectCustomerTimelineSql;
        command.Parameters.AddWithValue("@customerId", customerId);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            timeline.Add((
                reader.GetString(0),
                reader.GetInt32(1),
                reader.GetInt32(2),
                Convert.ToDecimal(reader.GetInt64(3)),
                reader.GetString(4)));
        }

        return timeline;
    }

    private static string BuildFastUnionSourceSql(TransactionFilter filter)
    {
        return filter switch
        {
            TransactionFilter.InvoicesOnly => InvoicesFastUnionPartSql,
            TransactionFilter.PaymentBondsOnly => PaymentBondsFastUnionPartSql,
            _ => $"{InvoicesFastUnionPartSql}\nUNION ALL\n{PaymentBondsFastUnionPartSql}"
        };
    }

    private static void AddFilterParameters(SqliteCommand command, TransactionQuery query)
    {
        object customerIdValue = string.IsNullOrWhiteSpace(query.CustomerId) ? DBNull.Value : query.CustomerId.Trim();
        object accountTypeValue = query.AccountType.HasValue ? (int)query.AccountType.Value : DBNull.Value;
        object searchPatternValue = string.IsNullOrWhiteSpace(query.SearchText) ? DBNull.Value : $"%{query.SearchText.Trim()}%";
        object fromDateValue = query.FromDate.HasValue ? query.FromDate.Value.Date.ToString("yyyy-MM-ddT00:00:00", CultureInfo.InvariantCulture) : DBNull.Value;
        object toDateValue = query.ToDate.HasValue ? query.ToDate.Value.Date.ToString("yyyy-MM-ddT23:59:59", CultureInfo.InvariantCulture) : DBNull.Value;
        object afterIssueDateValue = string.IsNullOrWhiteSpace(query.AfterIssueDate) ? DBNull.Value : query.AfterIssueDate.Trim();
        object afterTypeCodeValue = query.AfterTypeCode.HasValue ? query.AfterTypeCode.Value : DBNull.Value;
        object afterNumberValue = query.AfterNumber.HasValue ? query.AfterNumber.Value : DBNull.Value;
        object afterIdValue = string.IsNullOrWhiteSpace(query.AfterId) ? DBNull.Value : query.AfterId.Trim();

        command.Parameters.AddWithValue("@customerId", customerIdValue);
        command.Parameters.AddWithValue("@accountType", accountTypeValue);
        command.Parameters.AddWithValue("@searchPattern", searchPatternValue);
        command.Parameters.AddWithValue("@fromDate", fromDateValue);
        command.Parameters.AddWithValue("@toDate", toDateValue);
        command.Parameters.AddWithValue("@afterIssueDate", afterIssueDateValue);
        command.Parameters.AddWithValue("@afterTypeCode", afterTypeCodeValue);
        command.Parameters.AddWithValue("@afterNumber", afterNumberValue);
        command.Parameters.AddWithValue("@afterId", afterIdValue);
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
            IssueDate = reader.GetString(10),
            AccountType = reader.IsDBNull(11) ? CustomerAccountType.Customer : (CustomerAccountType)reader.GetInt32(11)
        };
    }
}
