using System.Globalization;
using DebtAman.Data.Database;
using DebtAman.Data.Models;
using Microsoft.Data.Sqlite;

namespace DebtAman.Data.Repositories;

/// <summary>
/// كلاس ينفّذ استعلامات جدولي سندات القبض (PaymentBonds) وتوزيعاتها (PaymentAllocations) في SQLite.
/// يقتصر دوره على قراءة وحفظ البيانات فقط بدون أي قواعد عمل أو حسابات.
/// </summary>
public class PaymentBondRepository
{
    // أداة فتح الاتصالات بقاعدة البيانات المحقونة عبر الـ Constructor.
    private readonly SqliteConnectionFactory _connectionFactory;

    // البذرة الابتدائية لترقيم سندات القبض حتى يبدأ أول سند بالرقم 100.
    private const int InitialBondNumberSeed = 99;

    // استعلام جلب أعلى رقم سند لحساب الرقم التسلسلي التالي.
    private const string SelectNextBondNumberSql = """
        SELECT COALESCE(MAX("BondNumber"), @seed) + 1
        FROM "PaymentBonds";
        """;

    // الجزء المشترك لاستعلامات جلب سندات القبض مع حساب المبلغ الموزّع لحظيًا بـ SUM.
    private const string PaymentBondSelectColumnsSql = """
        SELECT
            pb."id",
            pb."BondNumber",
            pb."CustomerId",
            pb."Amount",
            pb."Notes",
            pb."IsDeleted",
            pb."IssueDate",
            COALESCE((SELECT SUM(pa."AllocatedAmount") FROM "PaymentAllocations" pa WHERE pa."PaymentBondId" = pb."id" AND pa."IsDeleted" = 0), 0) AS "AllocatedAmount"
        FROM "PaymentBonds" pb
        """;

    // استعلام جلب سند قبض واحد نشط بمعرّفه.
    private const string SelectBondByIdSql = $"""
        {PaymentBondSelectColumnsSql}
        WHERE pb."IsDeleted" = 0 AND pb."id" = @bondId;
        """;

    // استعلام جلب سندات القبض النشطة لعميل محدد (الأحدث أولًا) مع دعم الصفحات.
    private const string SelectBondsByCustomerIdSql = $"""
        {PaymentBondSelectColumnsSql}
        WHERE pb."IsDeleted" = 0 AND pb."CustomerId" = @customerId
        ORDER BY pb."IssueDate" DESC
        LIMIT @pageSize OFFSET @offset;
        """;

    // استعلام البحث عن سندات القبض النشطة باسم العميل (الأحدث أولًا) مع دعم الصفحات.
    private const string SearchBondsByCustomerNameSql = $"""
        {PaymentBondSelectColumnsSql}
        INNER JOIN "Customers" c ON c."id" = pb."CustomerId"
        WHERE pb."IsDeleted" = 0 AND c."IsDeleted" = 0 AND c."Name" LIKE @searchPattern
        ORDER BY pb."IssueDate" DESC
        LIMIT @pageSize OFFSET @offset;
        """;

    // استعلام البحث عن سندات القبض النشطة برقم هاتف العميل (الأحدث أولًا) مع دعم الصفحات.
    private const string SearchBondsByCustomerPhoneSql = $"""
        {PaymentBondSelectColumnsSql}
        INNER JOIN "Customers" c ON c."id" = pb."CustomerId"
        WHERE pb."IsDeleted" = 0 AND c."IsDeleted" = 0 AND c."Phone" LIKE @searchPattern
        ORDER BY pb."IssueDate" DESC
        LIMIT @pageSize OFFSET @offset;
        """;

    // استعلام جلب توزيعات سند قبض محدد.
    private const string SelectAllocationsByBondIdSql = """
        SELECT "id", "PaymentBondId", "InvoiceId", "AllocatedAmount", "IsDeleted"
        FROM "PaymentAllocations"
        WHERE "PaymentBondId" = @bondId AND "IsDeleted" = 0;
        """;

    // استعلام جلب توزيعات السداد المرتبطة بفاتورة محددة.
    private const string SelectAllocationsByInvoiceIdSql = """
        SELECT "id", "PaymentBondId", "InvoiceId", "AllocatedAmount", "IsDeleted"
        FROM "PaymentAllocations"
        WHERE "InvoiceId" = @invoiceId AND "IsDeleted" = 0;
        """;

    // استعلام إضافة سند قبض جديد إلى جدول PaymentBonds.
    private const string InsertBondSql = """
        INSERT INTO "PaymentBonds" ("id", "BondNumber", "CustomerId", "Amount", "Notes", "IsDeleted", "IssueDate")
        VALUES (@id, @bondNumber, @customerId, @amount, @notes, @isDeleted, @issueDate);
        """;

    // استعلام إضافة توزيع واحد إلى جدول PaymentAllocations.
    private const string InsertAllocationSql = """
        INSERT INTO "PaymentAllocations" ("id", "PaymentBondId", "InvoiceId", "AllocatedAmount", "IsDeleted")
        VALUES (@id, @paymentBondId, @invoiceId, @allocatedAmount, @isDeleted);
        """;

    // استعلام تحديث تاريخ آخر حركة للعميل حتى يصعد لأعلى قائمة العملاء.
    private const string TouchCustomerUpdatedAtSql = """
        UPDATE "Customers"
        SET "UpdatedAt" = @updatedAt
        WHERE "id" = @customerId AND "IsDeleted" = 0;
        """;

    // استعلام جلب معرّف العميل من سند القبض النشط قبل حذفه لإعادة توزيع أي فائض من سندات أخرى.
    private const string SelectBondCustomerIdSql = """
        SELECT "CustomerId"
        FROM "PaymentBonds"
        WHERE "id" = @bondId AND "IsDeleted" = 0;
        """;

    // استعلام الحذف الناعم لسجل سند القبض نفسه.
    private const string SoftDeleteBondSql = """
        UPDATE "PaymentBonds"
        SET "IsDeleted" = 1
        WHERE "id" = @bondId AND "IsDeleted" = 0;
        """;

    // استعلام الحذف الناعم لتوزيعات السند المرتبطة به.
    private const string SoftDeleteBondAllocationsSql = """
        UPDATE "PaymentAllocations"
        SET "IsDeleted" = 1
        WHERE "PaymentBondId" = @bondId AND "IsDeleted" = 0;
        """;

    // استعلامات تعديل سند القبض مع التحقق من تغيّر المبلغ أو التاريخ لإعادة توزيع FIFO.
    private const string SelectBondHeaderForUpdateSql = """
        SELECT "CustomerId", "Amount", "IssueDate"
        FROM "PaymentBonds"
        WHERE "id" = @bondId AND "IsDeleted" = 0;
        """;

    private const string UpdateBondSql = """
        UPDATE "PaymentBonds"
        SET "Amount" = @amount, "Notes" = @notes, "IssueDate" = @issueDate
        WHERE "id" = @bondId AND "IsDeleted" = 0;
        """;

    /// <summary>
    /// يهيئ مستودع سندات القبض بمصنع فتح اتصالات SQLite.
    /// </summary>
    /// <param name="connectionFactory">مصنع فتح اتصالات SQLite.</param>
    public PaymentBondRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>
    /// يجلب رقم سند القبض التسلسلي التالي (يبدأ من 100 إذا لم توجد سندات مسبقًا).
    /// </summary>
    /// <returns>الرقم التسلسلي للسند القادم.</returns>
    public async Task<int> GetNextBondNumberAsync()
    {
        // نفتح اتصالًا ونستعلم عن أعلى رقم سند موجود مضافًا إليه 1.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectNextBondNumberSql;
        command.Parameters.AddWithValue("@seed", InitialBondNumberSeed);

        object? result = await command.ExecuteScalarAsync();
        return Convert.ToInt32(result ?? (InitialBondNumberSeed + 1));
    }

    /// <summary>
    /// يحفظ سند القبض ويولّد رقمه التسلسلي ويوزّع مبلغه تلقائيًا على الفواتير المفتوحة (FIFO)
    /// ويحدّث آخر حركة للعميل داخل معاملة كتابة فورية واحدة (BEGIN IMMEDIATE) لمنع أي تداخل أو تجاوز في التوزيع.
    /// </summary>
    /// <param name="bond">بيانات سند القبض المراد حفظه.</param>
    public async Task AddWithAllocationsAsync(PaymentBond bond)
    {
        // نفتح اتصالًا ونبدأ معاملة كتابة فورية حتى يتم الترقيم والحفظ والتوزيع الذري كوحدة واحدة.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using SqliteTransaction transaction = connection.BeginTransaction(deferred: false);

        if (bond.BondNumber <= 0)
        {
            bond.BondNumber = await GetNextBondNumberInTransactionAsync(transaction);
        }

        await InsertBondRowAsync(connection, transaction, bond);

        // إذا مُرّرت توزيعات يدوية نحفظها؛ وإلا ننفّذ التوزيع التلقائي (FIFO) داخل نفس المعاملة الذرية.
        if (bond.Allocations is { Count: > 0 })
        {
            foreach (PaymentAllocation allocation in bond.Allocations)
            {
                await InsertAllocationRowAsync(transaction, allocation);
            }
        }
        else
        {
            await PaymentAllocationReallocator.ReallocateAsync(transaction, bond.CustomerId);
            bond.AllocatedAmount = await GetBondAllocatedSumInTransactionAsync(transaction, bond.Id);
        }

        // نحدّث تاريخ آخر حركة للعميل ليظهر في أعلى قائمة العملاء.
        await TouchCustomerUpdatedAtAsync(transaction, bond.CustomerId, bond.IssueDate);

        // نعتمد المعاملة لحفظ جميع التغييرات نهائيًا.
        await transaction.CommitAsync();
    }

    /// <summary>
    /// يجلب الرقم التسلسلي التالي للسند داخل المعاملة المفتوحة لمنع تكرار الأرقام.
    /// </summary>
    private static async Task<int> GetNextBondNumberInTransactionAsync(SqliteTransaction transaction)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = SelectNextBondNumberSql;
        command.Parameters.AddWithValue("@seed", InitialBondNumberSeed);

        object? result = await command.ExecuteScalarAsync();
        return Convert.ToInt32(result ?? (InitialBondNumberSeed + 1));
    }

    /// <summary>
    /// يحسب مجموع المبالغ التي تم توزيعها فعليًا من هذا السند داخل المعاملة المفتوحة.
    /// </summary>
    private static async Task<decimal> GetBondAllocatedSumInTransactionAsync(SqliteTransaction transaction, string bondId)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT COALESCE(SUM("AllocatedAmount"), 0)
            FROM "PaymentAllocations"
            WHERE "PaymentBondId" = @bondId AND "IsDeleted" = 0;
            """;
        command.Parameters.AddWithValue("@bondId", bondId);

        object? result = await command.ExecuteScalarAsync();
        return Convert.ToDecimal(Convert.ToInt64(result ?? 0));
    }

    /// <summary>
    /// يجلب سند قبض نشطًا واحدًا بمعرّفه ويعبّئ تفاصيل توزيعاته داخل bond.Allocations.
    /// </summary>
    /// <param name="bondId">معرّف سند القبض المطلوب.</param>
    /// <returns>سند القبض مع توزيعاته أو null إذا لم يكن موجودًا.</returns>
    public async Task<PaymentBond?> GetByIdWithAllocationsAsync(string bondId)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectBondByIdSql;
        command.Parameters.AddWithValue("@bondId", bondId);

        List<PaymentBond> bonds = await ReadBondsAsync(command);
        if (bonds.Count == 0)
        {
            return null;
        }

        // نعبّئ تفاصيل التوزيعات المرتبطة بهذا السند.
        PaymentBond bond = bonds[0];
        bond.Allocations = await GetAllocationsByBondIdAsync(bond.Id);
        return bond;
    }

    /// <summary>
    /// يجلب سندات القبض النشطة لعميل محدد (الأحدث أولًا) مع دعم الصفحات.
    /// </summary>
    public async Task<List<PaymentBond>> GetByCustomerIdAsync(string customerId, int pageNumber, int pageSize)
    {
        int offset = (pageNumber - 1) * pageSize;

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectBondsByCustomerIdSql;
        command.Parameters.AddWithValue("@customerId", customerId);
        command.Parameters.AddWithValue("@pageSize", pageSize);
        command.Parameters.AddWithValue("@offset", offset);

        return await ReadBondsAsync(command);
    }

    /// <summary>
    /// يبحث عن سندات القبض النشطة باسم العميل (الأحدث أولًا) مع دعم الصفحات.
    /// </summary>
    public async Task<List<PaymentBond>> SearchByCustomerNameAsync(string customerName, int pageNumber, int pageSize)
    {
        int offset = (pageNumber - 1) * pageSize;
        string searchPattern = $"%{customerName.Trim()}%";

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SearchBondsByCustomerNameSql;
        command.Parameters.AddWithValue("@searchPattern", searchPattern);
        command.Parameters.AddWithValue("@pageSize", pageSize);
        command.Parameters.AddWithValue("@offset", offset);

        return await ReadBondsAsync(command);
    }

    /// <summary>
    /// يبحث عن سندات القبض النشطة برقم هاتف العميل (الأحدث أولًا) مع دعم الصفحات.
    /// </summary>
    public async Task<List<PaymentBond>> SearchByCustomerPhoneAsync(string customerPhone, int pageNumber, int pageSize)
    {
        int offset = (pageNumber - 1) * pageSize;
        string searchPattern = $"%{customerPhone.Trim()}%";

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SearchBondsByCustomerPhoneSql;
        command.Parameters.AddWithValue("@searchPattern", searchPattern);
        command.Parameters.AddWithValue("@pageSize", pageSize);
        command.Parameters.AddWithValue("@offset", offset);

        return await ReadBondsAsync(command);
    }

    /// <summary>
    /// يجلب جميع التوزيعات النشطة التابعة لسند قبض محدد.
    /// </summary>
    public async Task<List<PaymentAllocation>> GetAllocationsByBondIdAsync(string bondId)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectAllocationsByBondIdSql;
        command.Parameters.AddWithValue("@bondId", bondId);

        return await ReadAllocationsAsync(command);
    }

    /// <summary>
    /// يجلب جميع التوزيعات النشطة المرتبطة بفاتورة محددة.
    /// </summary>
    public async Task<List<PaymentAllocation>> GetAllocationsByInvoiceIdAsync(string invoiceId)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectAllocationsByInvoiceIdSql;
        command.Parameters.AddWithValue("@invoiceId", invoiceId);

        return await ReadAllocationsAsync(command);
    }

    /// <summary>
    /// يعدّل سند القبض داخل معاملة فورية واحدة، ويعيد توزيع FIFO للعميل فقط إذا تغيّر المبلغ أو التاريخ.
    /// </summary>
    public async Task<bool> UpdateAsync(PaymentBond bond)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using SqliteTransaction transaction = connection.BeginTransaction(deferred: false);

        (string CustomerId, long OldAmount, string OldIssueDate)? header =
            await GetBondHeaderForUpdateAsync(transaction, bond.Id);
        if (header is null)
        {
            return false;
        }

        string customerId = header.Value.CustomerId;
        long oldAmount = header.Value.OldAmount;
        string oldIssueDate = header.Value.OldIssueDate;
        long newAmount = Convert.ToInt64(bond.Amount);
        string effectiveIssueDate = string.IsNullOrWhiteSpace(bond.IssueDate) ? oldIssueDate : bond.IssueDate;

        await using (var updateCmd = connection.CreateCommand())
        {
            updateCmd.Transaction = transaction;
            updateCmd.CommandText = UpdateBondSql;
            updateCmd.Parameters.AddWithValue("@amount", newAmount);
            updateCmd.Parameters.AddWithValue("@notes", (object?)bond.Notes ?? DBNull.Value);
            updateCmd.Parameters.AddWithValue("@issueDate", effectiveIssueDate);
            updateCmd.Parameters.AddWithValue("@bondId", bond.Id);
            await updateCmd.ExecuteNonQueryAsync();
        }

        bool needsReallocation = newAmount != oldAmount ||
            !string.Equals(effectiveIssueDate, oldIssueDate, StringComparison.Ordinal);
        if (needsReallocation)
        {
            await PaymentAllocationReallocator.ResetAndReallocateCustomerAsync(transaction, customerId);
        }

        bond.AllocatedAmount = await GetBondAllocatedSumInTransactionAsync(transaction, bond.Id);

        await TouchCustomerUpdatedAtAsync(
            transaction,
            customerId,
            DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture));

        await transaction.CommitAsync();
        return true;
    }

    private static async Task<(string CustomerId, long OldAmount, string OldIssueDate)?> GetBondHeaderForUpdateAsync(
        SqliteTransaction transaction,
        string bondId)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = SelectBondHeaderForUpdateSql;
        command.Parameters.AddWithValue("@bondId", bondId);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return (reader.GetString(0), reader.GetInt64(1), reader.GetString(2));
    }

    /// <summary>
    /// يحذف سند القبض وتوزيعاته حذفًا ناعمًا داخل معاملة واحدة، ثم يعيد تقفيل الفواتير المفتوحة
    /// تلقائيًا إن وُجد للعميل فائض غير موزّع في سندات قبض أخرى (وإلا تبقى الفواتير غير مسددة).
    /// </summary>
    /// <param name="bondId">معرّف سند القبض المراد حذفه منطقيًا.</param>
    /// <returns>true إذا تم حذف السند وتوزيعاته، وfalse إذا لم يكن موجودًا أو كان محذوفًا مسبقًا.</returns>
    public async Task<bool> SoftDeleteAsync(string bondId)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync();

        // نجلب معرّف العميل من السند النشط قبل حذفه، وإذا لم يُوجد نخرج فورًا.
        string? customerId = await GetBondCustomerIdAsync(transaction, bondId);
        if (string.IsNullOrEmpty(customerId))
        {
            return false;
        }

        // نحذف سجل السند وتوزيعاته ناعمًا فتُفتح الفواتير التي كان يقفّلها.
        await ExecuteSoftDeleteAsync(transaction, SoftDeleteBondSql, bondId);
        await ExecuteSoftDeleteAsync(transaction, SoftDeleteBondAllocationsSql, bondId);

        // إذا كان للعميل فائض غير موزّع في سندات قبض أخرى، نوزّعه تلقائيًا لتقفيل الفواتير المفتوحة.
        await PaymentAllocationReallocator.ReallocateAsync(transaction, customerId);

        await transaction.CommitAsync();
        return true;
    }

    /// <summary>
    /// ينفّذ إضافة صف سند قبض واحد في جدول PaymentBonds.
    /// </summary>
    private static async Task InsertBondRowAsync(SqliteConnection connection, SqliteTransaction transaction, PaymentBond bond)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = InsertBondSql;
        command.Parameters.AddWithValue("@id", bond.Id);
        command.Parameters.AddWithValue("@bondNumber", bond.BondNumber);
        command.Parameters.AddWithValue("@customerId", bond.CustomerId);
        command.Parameters.AddWithValue("@amount", Convert.ToInt64(bond.Amount));
        command.Parameters.AddWithValue("@notes", (object?)bond.Notes ?? DBNull.Value);
        command.Parameters.AddWithValue("@isDeleted", bond.IsDeleted ? 1 : 0);
        command.Parameters.AddWithValue("@issueDate", bond.IssueDate);

        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// ينفّذ إضافة صف توزيع واحد في جدول PaymentAllocations داخل المعاملة الحالية.
    /// </summary>
    private static async Task InsertAllocationRowAsync(SqliteTransaction transaction, PaymentAllocation allocation)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = InsertAllocationSql;
        command.Parameters.AddWithValue("@id", allocation.Id);
        command.Parameters.AddWithValue("@paymentBondId", allocation.PaymentBondId);
        command.Parameters.AddWithValue("@invoiceId", allocation.InvoiceId);
        command.Parameters.AddWithValue("@allocatedAmount", Convert.ToInt64(allocation.AllocatedAmount));
        command.Parameters.AddWithValue("@isDeleted", allocation.IsDeleted ? 1 : 0);

        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// يحدّث تاريخ آخر حركة للعميل داخل المعاملة الحالية.
    /// </summary>
    private static async Task TouchCustomerUpdatedAtAsync(SqliteTransaction transaction, string customerId, string updatedAt)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = TouchCustomerUpdatedAtSql;
        command.Parameters.AddWithValue("@customerId", customerId);
        command.Parameters.AddWithValue("@updatedAt", updatedAt);

        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// يجلب معرّف العميل من سند القبض النشط داخل المعاملة الحالية.
    /// </summary>
    private static async Task<string?> GetBondCustomerIdAsync(SqliteTransaction transaction, string bondId)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = SelectBondCustomerIdSql;
        command.Parameters.AddWithValue("@bondId", bondId);

        object? result = await command.ExecuteScalarAsync();
        return result as string;
    }

    /// <summary>
    /// ينفّذ أمر حذف ناعم واحد داخل المعاملة الحالية باستخدام معرّف السند.
    /// </summary>
    private static async Task<int> ExecuteSoftDeleteAsync(SqliteTransaction transaction, string sql, string bondId)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("@bondId", bondId);

        return await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// يقرأ جميع صفوف سندات القبض الناتجة عن أمر استعلام ويحوّلها إلى قائمة.
    /// </summary>
    private static async Task<List<PaymentBond>> ReadBondsAsync(SqliteCommand command)
    {
        var bonds = new List<PaymentBond>();

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            bonds.Add(MapBond(reader));
        }

        return bonds;
    }

    /// <summary>
    /// يقرأ جميع صفوف التوزيعات الناتجة عن أمر استعلام ويحوّلها إلى قائمة.
    /// </summary>
    private static async Task<List<PaymentAllocation>> ReadAllocationsAsync(SqliteCommand command)
    {
        var allocations = new List<PaymentAllocation>();

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            allocations.Add(MapAllocation(reader));
        }

        return allocations;
    }

    /// <summary>
    /// يحوّل صفًا واحدًا من قارئ SQLite إلى كائن PaymentBond.
    /// </summary>
    private static PaymentBond MapBond(SqliteDataReader reader)
    {
        return new PaymentBond
        {
            Id = reader.GetString(0),
            BondNumber = reader.GetInt32(1),
            CustomerId = reader.GetString(2),
            Amount = Convert.ToDecimal(reader.GetInt64(3)),
            Notes = reader.IsDBNull(4) ? null : reader.GetString(4),
            IsDeleted = reader.GetBoolean(5),
            IssueDate = reader.GetString(6),
            AllocatedAmount = reader.IsDBNull(7) ? 0m : Convert.ToDecimal(reader.GetInt64(7))
        };
    }

    /// <summary>
    /// يحوّل صفًا واحدًا من قارئ SQLite إلى كائن PaymentAllocation.
    /// </summary>
    private static PaymentAllocation MapAllocation(SqliteDataReader reader)
    {
        return new PaymentAllocation
        {
            Id = reader.GetString(0),
            PaymentBondId = reader.GetString(1),
            InvoiceId = reader.GetString(2),
            AllocatedAmount = Convert.ToDecimal(reader.GetInt64(3)),
            IsDeleted = reader.GetBoolean(4)
        };
    }
}
