using System.Globalization;
using DebtAman.Data.Database;
using DebtAman.Data.Models;
using Microsoft.Data.Sqlite;

namespace DebtAman.Data.Repositories;

/// <summary>
/// كلاس ينفّذ استعلامات جدولي الفواتير (Invoices) وأصناف الفواتير (InvoiceItems) في SQLite.
/// يقتصر دوره على قراءة وحفظ البيانات فقط بدون أي قواعد عمل أو حسابات.
/// </summary>
public class InvoiceRepository
{
    // أداة فتح الاتصالات بقاعدة البيانات المحقونة عبر الـ Constructor.
    private readonly SqliteConnectionFactory _connectionFactory;

    // البذرة الابتدائية لترقيم الفواتير حتى تبدأ أول فاتورة بالرقم 100.
    private const int InitialInvoiceNumberSeed = 99;

    // استعلام جلب أعلى رقم فاتورة لحساب الرقم التسلسلي التالي.
    private const string SelectNextInvoiceNumberSql = """
        SELECT COALESCE(MAX("InvoiceNumber"), @seed) + 1
        FROM "Invoices";
        """;

    // الجزء المشترك لاستعلامات جلب الفواتير مع حساب المبلغ المسدّد لحظيًا بـ SUM من التوزيعات.
    private const string InvoiceSelectColumnsSql = """
        SELECT
            i."id",
            i."InvoiceNumber",
            i."CustomerId",
            i."Total",
            i."Notes",
            i."IsDetailed",
            i."IsDeleted",
            i."IssueDate",
            COALESCE((SELECT SUM(pa."AllocatedAmount") FROM "PaymentAllocations" pa WHERE pa."InvoiceId" = i."id" AND pa."IsDeleted" = 0), 0) AS "PaidAmount"
        FROM "Invoices" i
        """;

    // استعلام جلب فاتورة واحدة نشطة بمعرّفها مع المبلغ المسدّد المحسوب.
    private const string SelectInvoiceByIdSql = $"""
        {InvoiceSelectColumnsSql}
        WHERE i."IsDeleted" = 0 AND i."id" = @invoiceId;
        """;

    // استعلام جلب فواتير عميل محدد بمعرّفه (الأحدث أولًا) مع دعم الصفحات.
    private const string SelectInvoicesByCustomerIdSql = $"""
        {InvoiceSelectColumnsSql}
        WHERE i."IsDeleted" = 0 AND i."CustomerId" = @customerId
        ORDER BY i."IssueDate" DESC
        LIMIT @pageSize OFFSET @offset;
        """;

    // استعلام البحث عن الفواتير النشطة باسم العميل (الأحدث أولًا) مع دعم الصفحات.
    private const string SearchInvoicesByCustomerNameSql = $"""
        {InvoiceSelectColumnsSql}
        INNER JOIN "Customers" c ON c."id" = i."CustomerId"
        WHERE i."IsDeleted" = 0 AND c."IsDeleted" = 0 AND c."Name" LIKE @searchPattern
        ORDER BY i."IssueDate" DESC
        LIMIT @pageSize OFFSET @offset;
        """;

    // استعلام البحث عن الفواتير النشطة برقم هاتف العميل (الأحدث أولًا) مع دعم الصفحات.
    private const string SearchInvoicesByCustomerPhoneSql = $"""
        {InvoiceSelectColumnsSql}
        INNER JOIN "Customers" c ON c."id" = i."CustomerId"
        WHERE i."IsDeleted" = 0 AND c."IsDeleted" = 0 AND c."Phone" LIKE @searchPattern
        ORDER BY i."IssueDate" DESC
        LIMIT @pageSize OFFSET @offset;
        """;

    // استعلام جلب الفواتير غير المسدّدة بالكامل لعميل محدد (الأقدم أولًا لتوزيع سندات القبض).
    private const string SelectUnpaidInvoicesByCustomerIdSql = $"""
        {InvoiceSelectColumnsSql}
        WHERE i."IsDeleted" = 0
          AND i."CustomerId" = @customerId
          AND COALESCE((SELECT SUM(pa."AllocatedAmount") FROM "PaymentAllocations" pa WHERE pa."InvoiceId" = i."id" AND pa."IsDeleted" = 0), 0) < i."Total"
        ORDER BY i."IssueDate" ASC;
        """;

    // استعلام جلب معرّف العميل من الفاتورة النشطة قبل حذفها لإعادة توزيع السندات المحرّرة.
    private const string SelectInvoiceCustomerIdSql = """
        SELECT "CustomerId"
        FROM "Invoices"
        WHERE "id" = @invoiceId AND "IsDeleted" = 0;
        """;

    // استعلام تحديث تاريخ آخر حركة للعميل حتى يصعد لأعلى قائمة العملاء.
    private const string TouchCustomerUpdatedAtSql = """
        UPDATE "Customers"
        SET "UpdatedAt" = @updatedAt
        WHERE "id" = @customerId AND "IsDeleted" = 0;
        """;

    // استعلام جلب الأصناف النشطة التابعة لفاتورة تفصيلية محددة.
    private const string SelectItemsByInvoiceIdSql = """
        SELECT "id", "InvoiceId", "ItemName", "Quantity", "UnitPrice", "IsDeleted"
        FROM "InvoiceItems"
        WHERE "InvoiceId" = @invoiceId AND "IsDeleted" = 0;
        """;

    // استعلام إضافة سجل فاتورة جديدة إلى جدول الفواتير.
    private const string InsertInvoiceSql = """
        INSERT INTO "Invoices" ("id", "InvoiceNumber", "CustomerId", "Total", "Notes", "IsDetailed", "IsDeleted", "IssueDate")
        VALUES (@id, @invoiceNumber, @customerId, @total, @notes, @isDetailed, @isDeleted, @issueDate);
        """;

    // استعلام إضافة صنف واحد إلى جدول أصناف الفاتورة التفصيلية.
    private const string InsertInvoiceItemSql = """
        INSERT INTO "InvoiceItems" ("id", "InvoiceId", "ItemName", "Quantity", "UnitPrice", "IsDeleted")
        VALUES (@id, @invoiceId, @itemName, @quantity, @unitPrice, @isDeleted);
        """;

    // استعلام الحذف الناعم لسجل الفاتورة نفسه.
    private const string SoftDeleteInvoiceSql = """
        UPDATE "Invoices"
        SET "IsDeleted" = 1
        WHERE "id" = @invoiceId AND "IsDeleted" = 0;
        """;

    // استعلام الحذف الناعم لأصناف الفاتورة التابعة لها.
    private const string SoftDeleteInvoiceItemsSql = """
        UPDATE "InvoiceItems"
        SET "IsDeleted" = 1
        WHERE "InvoiceId" = @invoiceId AND "IsDeleted" = 0;
        """;

    // استعلام جلب أصناف جميع الفواتير التفصيلية النشطة لعميل محدد في استعلام واحد (لكشف الحساب PDF).
    private const string SelectItemsByCustomerSql = """
        SELECT it."InvoiceId", it."ItemName", it."Quantity", it."UnitPrice"
        FROM "InvoiceItems" it
        INNER JOIN "Invoices" i ON i."id" = it."InvoiceId"
        WHERE i."CustomerId" = @customerId
          AND i."IsDeleted" = 0
          AND i."IsDetailed" = 1
          AND it."IsDeleted" = 0
        ORDER BY it.rowid ASC;
        """;

    // استعلام الإكمال التلقائي لأسماء المنتجات المطابقة لبداية النص مع جلب آخر سعر مسجل لكل منتج.
    private const string SearchItemSuggestionsSql = """
        SELECT
            it."ItemName",
            (SELECT latest."UnitPrice"
             FROM "InvoiceItems" latest
             WHERE latest."IsDeleted" = 0 AND latest."ItemName" = it."ItemName"
             ORDER BY latest.rowid DESC
             LIMIT 1) AS "LastUnitPrice"
        FROM "InvoiceItems" it
        WHERE it."IsDeleted" = 0
          AND it."ItemName" LIKE @prefixPattern
        GROUP BY it."ItemName"
        ORDER BY COUNT(*) DESC, MAX(it.rowid) DESC
        LIMIT @limit;
        """;

    // استعلام الحذف الناعم لتوزيعات السداد المرتبطة بهذه الفاتورة.
    private const string SoftDeleteInvoiceAllocationsSql = """
        UPDATE "PaymentAllocations"
        SET "IsDeleted" = 1
        WHERE "InvoiceId" = @invoiceId AND "IsDeleted" = 0;
        """;

    // استعلامات تعديل الفاتورة وأصنافها مع التحقق من تغيّر المبلغ أو التاريخ لإعادة توزيع FIFO.
    private const string SelectInvoiceHeaderForUpdateSql = """
        SELECT "CustomerId", "Total", "IssueDate"
        FROM "Invoices"
        WHERE "id" = @invoiceId AND "IsDeleted" = 0;
        """;

    private const string UpdateInvoiceSql = """
        UPDATE "Invoices"
        SET "Total" = @total, "Notes" = @notes, "IsDetailed" = @isDetailed, "IssueDate" = @issueDate
        WHERE "id" = @invoiceId AND "IsDeleted" = 0;
        """;

    private const string DeleteActiveInvoiceItemsSql = """
        DELETE FROM "InvoiceItems"
        WHERE "InvoiceId" = @invoiceId AND "IsDeleted" = 0;
        """;

    /// <summary>
    /// يهيئ مستودع الفواتير بأداة فتح اتصال قاعدة البيانات.
    /// </summary>
    /// <param name="connectionFactory">مصنع فتح اتصالات SQLite.</param>
    public InvoiceRepository(SqliteConnectionFactory connectionFactory)
    {
        // نحفظ مرجع مصنع الاتصالات لاستخدامه في كل استعلام.
        _connectionFactory = connectionFactory;
    }

    /// <summary>
    /// يجلب رقم الفاتورة التسلسلي التالي (يبدأ من 100 إذا لم توجد فواتير مسبقًا).
    /// </summary>
    /// <returns>الرقم التسلسلي للفاتورة القادمة.</returns>
    public async Task<int> GetNextInvoiceNumberAsync()
    {
        // نفتح اتصالًا جديدًا بقاعدة البيانات.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();

        // نجهّز أمر جلب الرقم التسلسلي التالي مع تمرير البذرة الابتدائية.
        await using var command = connection.CreateCommand();
        command.CommandText = SelectNextInvoiceNumberSql;
        command.Parameters.AddWithValue("@seed", InitialInvoiceNumberSeed);

        // نقرأ القيمة الرقمية ونرجعها كعدد صحيح.
        object? result = await command.ExecuteScalarAsync();
        return Convert.ToInt32(result ?? (InitialInvoiceNumberSeed + 1));
    }

    /// <summary>
    /// يجلب أسماء وكميات وأسعار أصناف الفواتير التفصيلية لعميل محدد مجمّعة حسب معرّف الفاتورة في استعلام واحد.
    /// </summary>
    public async Task<Dictionary<string, List<(string ItemName, decimal Quantity, decimal UnitPrice)>>> GetItemsByCustomerIdAsync(string customerId)
    {
        var result = new Dictionary<string, List<(string ItemName, decimal Quantity, decimal UnitPrice)>>(StringComparer.Ordinal);
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectItemsByCustomerSql;
        command.Parameters.AddWithValue("@customerId", customerId);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            string invoiceId = reader.GetString(0);
            string itemName = reader.GetString(1);
            decimal quantity = Convert.ToDecimal(reader.GetDouble(2));
            decimal unitPrice = Convert.ToDecimal(reader.GetInt64(3));

            if (!result.TryGetValue(invoiceId, out var list))
            {
                list = new List<(string, decimal, decimal)>();
                result[invoiceId] = list;
            }

            list.Add((itemName, quantity, unitPrice));
        }

        return result;
    }

    /// <summary>
    /// يبحث عن أشهر وأحدث أسماء الأصناف المطابقة لبداية النص مع آخر سعر مسجل لكل صنف (للسرعة أثناء كتابة الفاتورة التفصيلية).
    /// </summary>
    public async Task<List<(string ItemName, decimal LastUnitPrice)>> SearchItemSuggestionsAsync(string prefix, int limit = 6)
    {
        var suggestions = new List<(string, decimal)>();
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SearchItemSuggestionsSql;
        command.Parameters.AddWithValue("@prefixPattern", $"{prefix}%");
        command.Parameters.AddWithValue("@limit", limit);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            string itemName = reader.GetString(0);
            decimal lastUnitPrice = reader.IsDBNull(1) ? 0m : Convert.ToDecimal(reader.GetInt64(1));
            suggestions.Add((itemName, lastUnitPrice));
        }

        return suggestions;
    }

    /// <summary>
    /// يحفظ فاتورة سريعة بدون أصناف ويولّد رقمها التسلسلي ويحدّث آخر حركة للعميل داخل معاملة فورية واحدة (BEGIN IMMEDIATE).
    /// </summary>
    /// <param name="invoice">بيانات الفاتورة السريعة.</param>
    public async Task AddQuickAsync(Invoice invoice)
    {
        // نضمن أن علامة الفاتورة التفصيلية تكون false في الفاتورة السريعة.
        invoice.IsDetailed = false;

        // نفتح اتصالًا ونبدأ معاملة كتابة فورية لمنع تداخل الأرقام التسلسلية والتوزيعات عند أي حفظ متزامن.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using SqliteTransaction transaction = connection.BeginTransaction(deferred: false);

        if (invoice.InvoiceNumber <= 0)
        {
            invoice.InvoiceNumber = await GetNextInvoiceNumberInTransactionAsync(transaction);
        }

        await InsertInvoiceRowAsync(connection, transaction, invoice);
        // إذا كان للعميل رصيد دائن غير موزّع من سندات سابقة، نوزّعه تلقائيًا على الفاتورة الجديدة.
        await PaymentAllocationReallocator.ReallocateAsync(transaction, invoice.CustomerId);
        await TouchCustomerUpdatedAtAsync(transaction, invoice.CustomerId, invoice.IssueDate);

        // نعتمد المعاملة لحفظ التغييرات معًا.
        await transaction.CommitAsync();
    }

    /// <summary>
    /// يحفظ فاتورة تفصيلية مع أصنافها ويولّد رقمها التسلسلي ويحدّث آخر حركة للعميل داخل معاملة فورية واحدة (BEGIN IMMEDIATE).
    /// </summary>
    /// <param name="invoice">بيانات الفاتورة التفصيلية وبداخلها قائمة الأصناف.</param>
    public async Task AddDetailedAsync(Invoice invoice)
    {
        // نضمن أن علامة الفاتورة التفصيلية تكون true.
        invoice.IsDetailed = true;

        // نفتح اتصالًا ونبدأ معاملة كتابة فورية حتى تُحفظ الفاتورة وأصنافها ورقمها وتحديث العميل ككتلة واحدة.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using SqliteTransaction transaction = connection.BeginTransaction(deferred: false);

        if (invoice.InvoiceNumber <= 0)
        {
            invoice.InvoiceNumber = await GetNextInvoiceNumberInTransactionAsync(transaction);
        }

        // نضيف سجل رأس الفاتورة أولًا.
        await InsertInvoiceRowAsync(connection, transaction, invoice);

        // نضيف كل صنف من أصناف الفاتورة إذا كانت القائمة غير فارغة.
        if (invoice.Items is not null)
        {
            foreach (InvoiceItem item in invoice.Items)
            {
                await InsertInvoiceItemAsync(transaction, item);
            }
        }

        // إذا كان للعميل رصيد دائن غير موزّع من سندات سابقة، نوزّعه تلقائيًا على الفاتورة الجديدة.
        await PaymentAllocationReallocator.ReallocateAsync(transaction, invoice.CustomerId);

        // نحدّث تاريخ آخر حركة للعميل حتى يظهر في أعلى القائمة.
        await TouchCustomerUpdatedAtAsync(transaction, invoice.CustomerId, invoice.IssueDate);

        // نعتمد المعاملة لحفظ الفاتورة وجميع أصنافها نهائيًا.
        await transaction.CommitAsync();
    }

    /// <summary>
    /// يجلب الرقم التسلسلي التالي للفاتورة داخل المعاملة الفورية المفتوحة لمنع أي تكرار في الأرقام.
    /// </summary>
    private static async Task<int> GetNextInvoiceNumberInTransactionAsync(SqliteTransaction transaction)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = SelectNextInvoiceNumberSql;
        command.Parameters.AddWithValue("@seed", InitialInvoiceNumberSeed);

        object? result = await command.ExecuteScalarAsync();
        return Convert.ToInt32(result ?? (InitialInvoiceNumberSeed + 1));
    }

    /// <summary>
    /// يجلب فاتورة نشطة واحدة بمعرّفها، ويعبّئ أصنافها داخل invoice.Items إذا كانت تفصيلية.
    /// </summary>
    /// <param name="invoiceId">معرّف الفاتورة المطلوبة.</param>
    /// <returns>الفاتورة مع أصنافها أو null إذا لم تكن موجودة.</returns>
    public async Task<Invoice?> GetByIdWithItemsAsync(string invoiceId)
    {
        // نفتح اتصالًا ونبحث عن الفاتورة النشطة بمعرّفها.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectInvoiceByIdSql;
        command.Parameters.AddWithValue("@invoiceId", invoiceId);

        // نقرأ الفاتورة؛ وإذا لم توجد نرجع null فورًا.
        List<Invoice> invoices = await ReadInvoicesAsync(command);
        if (invoices.Count == 0)
        {
            return null;
        }

        // نأخذ الفاتورة، وإذا كانت تفصيلية نجلب أصنافها ونضعها في Items (وإلا تبقى null).
        Invoice invoice = invoices[0];
        if (invoice.IsDetailed)
        {
            invoice.Items = await GetItemsByInvoiceIdAsync(invoice.Id);
        }

        // نرجع الفاتورة الجاهزة للعرض أو الطباعة.
        return invoice;
    }

    /// <summary>
    /// يجلب الفواتير النشطة غير المسدّدة بالكامل لعميل محدد (الأقدم أولًا لتوزيع سندات القبض).
    /// </summary>
    /// <param name="customerId">معرّف العميل.</param>
    /// <returns>قائمة الفواتير المفتوحة للعميل.</returns>
    public async Task<List<Invoice>> GetUnpaidByCustomerIdAsync(string customerId)
    {
        // نفتح اتصالًا ونجهّز أمر جلب الفواتير المفتوحة للعميل.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectUnpaidInvoicesByCustomerIdSql;
        command.Parameters.AddWithValue("@customerId", customerId);

        // نقرأ الفواتير المفتوحة ونرجعها.
        return await ReadInvoicesAsync(command);
    }

    /// <summary>
    /// يجلب الفواتير النشطة لعميل محدد بمعرّفه (الأحدث أولًا) مع دعم الصفحات.
    /// </summary>
    /// <param name="customerId">معرّف العميل.</param>
    /// <param name="pageNumber">رقم الصفحة المطلوبة (يبدأ من 1).</param>
    /// <param name="pageSize">عدد الفواتير في الصفحة الواحدة.</param>
    /// <returns>قائمة فواتير العميل.</returns>
    public async Task<List<Invoice>> GetByCustomerIdAsync(string customerId, int pageNumber, int pageSize)
    {
        // نحسب عدد السجلات التي سنتجاوزها حسب رقم الصفحة وحجمها.
        int offset = (pageNumber - 1) * pageSize;

        // نفتح اتصالًا ونجهّز أمر جلب فواتير العميل.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectInvoicesByCustomerIdSql;
        command.Parameters.AddWithValue("@customerId", customerId);
        command.Parameters.AddWithValue("@pageSize", pageSize);
        command.Parameters.AddWithValue("@offset", offset);

        // نقرأ الفواتير ونرجعها كقائمة.
        return await ReadInvoicesAsync(command);
    }

    /// <summary>
    /// يجلب الفواتير النشطة بالبحث باسم العميل (الأحدث أولًا) مع دعم الصفحات.
    /// </summary>
    /// <param name="customerName">اسم العميل أو جزء منه.</param>
    /// <param name="pageNumber">رقم الصفحة المطلوبة.</param>
    /// <param name="pageSize">عدد النتائج في الصفحة الواحدة.</param>
    /// <returns>قائمة الفواتير المطابقة لاسم العميل.</returns>
    public async Task<List<Invoice>> SearchByCustomerNameAsync(string customerName, int pageNumber, int pageSize)
    {
        // نحسب الإزاحة ونجهّز نمط البحث باسم العميل.
        int offset = (pageNumber - 1) * pageSize;
        string searchPattern = $"%{customerName.Trim()}%";

        // نفتح اتصالًا ونجهّز أمر البحث بالاسم.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SearchInvoicesByCustomerNameSql;
        command.Parameters.AddWithValue("@searchPattern", searchPattern);
        command.Parameters.AddWithValue("@pageSize", pageSize);
        command.Parameters.AddWithValue("@offset", offset);

        // نقرأ الفواتير المطابقة ونرجعها.
        return await ReadInvoicesAsync(command);
    }

    /// <summary>
    /// يجلب الفواتير النشطة بالبحث برقم هاتف العميل (الأحدث أولًا) مع دعم الصفحات.
    /// </summary>
    /// <param name="customerPhone">رقم هاتف العميل أو جزء منه.</param>
    /// <param name="pageNumber">رقم الصفحة المطلوبة.</param>
    /// <param name="pageSize">عدد النتائج في الصفحة الواحدة.</param>
    /// <returns>قائمة الفواتير المطابقة لرقم هاتف العميل.</returns>
    public async Task<List<Invoice>> SearchByCustomerPhoneAsync(string customerPhone, int pageNumber, int pageSize)
    {
        // نحسب الإزاحة ونجهّز نمط البحث برقم الهاتف.
        int offset = (pageNumber - 1) * pageSize;
        string searchPattern = $"%{customerPhone.Trim()}%";

        // نفتح اتصالًا ونجهّز أمر البحث بالهاتف.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SearchInvoicesByCustomerPhoneSql;
        command.Parameters.AddWithValue("@searchPattern", searchPattern);
        command.Parameters.AddWithValue("@pageSize", pageSize);
        command.Parameters.AddWithValue("@offset", offset);

        // نقرأ الفواتير المطابقة ونرجعها.
        return await ReadInvoicesAsync(command);
    }

    /// <summary>
    /// يجلب جميع الأصناف النشطة التابعة لفاتورة تفصيلية محددة.
    /// </summary>
    /// <param name="invoiceId">معرّف الفاتورة التفصيلية.</param>
    /// <returns>قائمة أصناف الفاتورة.</returns>
    public async Task<List<InvoiceItem>> GetItemsByInvoiceIdAsync(string invoiceId)
    {
        // نجهّز القائمة التي ستجمع أصناف الفاتورة.
        var items = new List<InvoiceItem>();

        // نفتح اتصالًا ونجهّز أمر جلب الأصناف بمعرّف الفاتورة.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectItemsByInvoiceIdSql;
        command.Parameters.AddWithValue("@invoiceId", invoiceId);

        // نقرأ كل صف ونحوّله إلى كائن InvoiceItem.
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(MapInvoiceItem(reader));
        }

        // نرجع قائمة الأصناف.
        return items;
    }

    /// <summary>
    /// يعدّل الفاتورة (سريعة أو تفصيلية) وأصنافها داخل معاملة فورية واحدة، ويعيد توزيع FIFO
    /// للعميل فقط إذا تغيّر إجمالي الفاتورة أو تاريخها.
    /// </summary>
    public async Task<bool> UpdateAsync(Invoice invoice)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using SqliteTransaction transaction = connection.BeginTransaction(deferred: false);

        (string CustomerId, long OldTotal, string OldIssueDate)? header =
            await GetInvoiceHeaderForUpdateAsync(transaction, invoice.Id);
        if (header is null)
        {
            return false;
        }

        string customerId = header.Value.CustomerId;
        long oldTotal = header.Value.OldTotal;
        string oldIssueDate = header.Value.OldIssueDate;
        long newTotal = Convert.ToInt64(invoice.Total);
        string effectiveIssueDate = string.IsNullOrWhiteSpace(invoice.IssueDate) ? oldIssueDate : invoice.IssueDate;

        await using (var updateCmd = connection.CreateCommand())
        {
            updateCmd.Transaction = transaction;
            updateCmd.CommandText = UpdateInvoiceSql;
            updateCmd.Parameters.AddWithValue("@total", newTotal);
            updateCmd.Parameters.AddWithValue("@notes", (object?)invoice.Notes ?? DBNull.Value);
            updateCmd.Parameters.AddWithValue("@isDetailed", invoice.IsDetailed ? 1 : 0);
            updateCmd.Parameters.AddWithValue("@issueDate", effectiveIssueDate);
            updateCmd.Parameters.AddWithValue("@invoiceId", invoice.Id);
            await updateCmd.ExecuteNonQueryAsync();
        }

        await using (var deleteItemsCmd = connection.CreateCommand())
        {
            deleteItemsCmd.Transaction = transaction;
            deleteItemsCmd.CommandText = DeleteActiveInvoiceItemsSql;
            deleteItemsCmd.Parameters.AddWithValue("@invoiceId", invoice.Id);
            await deleteItemsCmd.ExecuteNonQueryAsync();
        }

        if (invoice.IsDetailed && invoice.Items is not null)
        {
            foreach (InvoiceItem item in invoice.Items)
            {
                await InsertInvoiceItemAsync(transaction, item);
            }
        }

        bool needsReallocation = newTotal != oldTotal ||
            !string.Equals(effectiveIssueDate, oldIssueDate, StringComparison.Ordinal);
        if (needsReallocation)
        {
            await PaymentAllocationReallocator.ResetAndReallocateCustomerAsync(transaction, customerId);
        }

        await TouchCustomerUpdatedAtAsync(
            transaction,
            customerId,
            DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture));

        await transaction.CommitAsync();
        return true;
    }

    private static async Task<(string CustomerId, long OldTotal, string OldIssueDate)?> GetInvoiceHeaderForUpdateAsync(
        SqliteTransaction transaction,
        string invoiceId)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = SelectInvoiceHeaderForUpdateSql;
        command.Parameters.AddWithValue("@invoiceId", invoiceId);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return (reader.GetString(0), reader.GetInt64(1), reader.GetString(2));
    }

    /// <summary>
    /// يحذف الفاتورة وأصنافها وتوزيعات السداد المرتبطة بها حذفًا ناعمًا، ثم يعيد توزيع المبالغ
    /// المحرّرة من سندات القبض على فواتير العميل الأخرى المفتوحة داخل معاملة واحدة (Transaction).
    /// </summary>
    /// <param name="invoiceId">معرّف الفاتورة المراد حذفها منطقيًا.</param>
    /// <returns>true إذا تم حذف الفاتورة وتوابعها وإعادة التوزيع، وfalse إذا لم تكن موجودة.</returns>
    public async Task<bool> SoftDeleteAsync(string invoiceId)
    {
        // نفتح اتصالًا ونبدأ معاملة واحدة لحماية اتساق الحذف وإعادة التوزيع معًا.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync();

        // نجلب معرّف العميل من الفاتورة النشطة قبل حذفها، وإذا لم توجد نخرج فورًا.
        string? customerId = await GetInvoiceCustomerIdAsync(transaction, invoiceId);
        if (string.IsNullOrEmpty(customerId))
        {
            return false;
        }

        // نحذف ناعمًا الفاتورة وأصنافها وتوزيعات السداد المرتبطة بها.
        await ExecuteSoftDeleteAsync(transaction, SoftDeleteInvoiceSql, invoiceId);
        await ExecuteSoftDeleteAsync(transaction, SoftDeleteInvoiceItemsSql, invoiceId);
        await ExecuteSoftDeleteAsync(transaction, SoftDeleteInvoiceAllocationsSql, invoiceId);

        // نعيد توزيع أي مبلغ تحرّر في سندات القبض على فواتير العميل الأخرى المفتوحة (الأقدم أولًا).
        await PaymentAllocationReallocator.ReallocateAsync(transaction, customerId);

        // نعتمد المعاملة لحفظ الحذف وإعادة التوزيع كوحدة واحدة.
        await transaction.CommitAsync();
        return true;
    }

    /// <summary>
    /// ينفّذ إضافة صف فاتورة واحدة داخل جدول Invoices (سواء بمعاملة أو بدونها).
    /// </summary>
    private static async Task InsertInvoiceRowAsync(SqliteConnection connection, SqliteTransaction? transaction, Invoice invoice)
    {
        // نجهّز أمر الإضافة ونربطه بالمعاملة إن وُجدت.
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = InsertInvoiceSql;
        command.Parameters.AddWithValue("@id", invoice.Id);
        command.Parameters.AddWithValue("@invoiceNumber", invoice.InvoiceNumber);
        command.Parameters.AddWithValue("@customerId", invoice.CustomerId);
        command.Parameters.AddWithValue("@total", Convert.ToInt64(invoice.Total));
        command.Parameters.AddWithValue("@notes", (object?)invoice.Notes ?? DBNull.Value);
        command.Parameters.AddWithValue("@isDetailed", invoice.IsDetailed ? 1 : 0);
        command.Parameters.AddWithValue("@isDeleted", invoice.IsDeleted ? 1 : 0);
        command.Parameters.AddWithValue("@issueDate", invoice.IssueDate);

        // ننفّذ الإضافة بشكل غير متزامن.
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// ينفّذ إضافة صنف واحد إلى جدول InvoiceItems داخل المعاملة الحالية.
    /// </summary>
    private static async Task InsertInvoiceItemAsync(SqliteTransaction transaction, InvoiceItem item)
    {
        // ننشئ أمر الإضافة مربوطًا بالاتصال والمعاملة الحالية.
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = InsertInvoiceItemSql;
        command.Parameters.AddWithValue("@id", item.Id);
        command.Parameters.AddWithValue("@invoiceId", item.InvoiceId);
        command.Parameters.AddWithValue("@itemName", item.ItemName);
        // نحوّل الكمية إلى REAL لتوافق نوع العمود الداعم للكسور في SQLite.
        command.Parameters.AddWithValue("@quantity", Convert.ToDouble(item.Quantity));
        command.Parameters.AddWithValue("@unitPrice", Convert.ToInt64(item.UnitPrice));
        command.Parameters.AddWithValue("@isDeleted", item.IsDeleted ? 1 : 0);

        // ننفّذ إضافة الصنف.
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// يجلب معرّف العميل من الفاتورة النشطة داخل المعاملة الحالية.
    /// </summary>
    private static async Task<string?> GetInvoiceCustomerIdAsync(SqliteTransaction transaction, string invoiceId)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = SelectInvoiceCustomerIdSql;
        command.Parameters.AddWithValue("@invoiceId", invoiceId);

        object? result = await command.ExecuteScalarAsync();
        return result as string;
    }

    /// <summary>
    /// يحدّث تاريخ آخر حركة للعميل داخل المعاملة الحالية ليظهر في أعلى قائمة العملاء.
    /// </summary>
    private static async Task TouchCustomerUpdatedAtAsync(SqliteTransaction transaction, string customerId, string updatedAt)
    {
        // ننشئ أمر تحديث UpdatedAt مربوطًا بالمعاملة الحالية.
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = TouchCustomerUpdatedAtSql;
        command.Parameters.AddWithValue("@customerId", customerId);
        command.Parameters.AddWithValue("@updatedAt", updatedAt);

        // ننفّذ التحديث بشكل غير متزامن.
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// ينفّذ أمر حذف ناعم واحد داخل المعاملة الحالية باستخدام معرّف الفاتورة.
    /// </summary>
    private static async Task<int> ExecuteSoftDeleteAsync(SqliteTransaction transaction, string sql, string invoiceId)
    {
        // ننشئ أمر التحديث ونربطه بالمعاملة الحالية.
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("@invoiceId", invoiceId);

        // ننفّذ التحديث ونرجع عدد الصفوف المتأثرة.
        return await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// يقرأ جميع صفوف الفواتير الناتجة عن أمر استعلام ويحوّلها إلى قائمة.
    /// </summary>
    private static async Task<List<Invoice>> ReadInvoicesAsync(SqliteCommand command)
    {
        // نجهّز القائمة التي ستجمع الفواتير المقروءة.
        var invoices = new List<Invoice>();

        // ننفّذ الاستعلام ونقرأ الصفوف صفًا تلو الآخر.
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            invoices.Add(MapInvoice(reader));
        }

        // نرجع قائمة الفواتير النهائية.
        return invoices;
    }

    /// <summary>
    /// يحوّل صفًا واحدًا من قارئ SQLite إلى كائن Invoice.
    /// </summary>
    private static Invoice MapInvoice(SqliteDataReader reader)
    {
        // نعبّئ خصائص الفاتورة حسب ترتيب الأعمدة في جملة SELECT.
        return new Invoice
        {
            // العمود 0: معرّف الفاتورة.
            Id = reader.GetString(0),
            // العمود 1: رقم الفاتورة التسلسلي.
            InvoiceNumber = reader.GetInt32(1),
            // العمود 2: معرّف العميل.
            CustomerId = reader.GetString(2),
            // العمود 3: إجمالي الفاتورة كقيمة decimal دقيقة.
            Total = Convert.ToDecimal(reader.GetInt64(3)),
            // العمود 4: ملاحظات الفاتورة (اختيارية).
            Notes = reader.IsDBNull(4) ? null : reader.GetString(4),
            // العمود 5: نوع الفاتورة (سريعة أم تفصيلية).
            IsDetailed = reader.GetBoolean(5),
            // العمود 6: حالة الحذف الناعم.
            IsDeleted = reader.GetBoolean(6),
            // العمود 7: تاريخ إصدار الفاتورة.
            IssueDate = reader.GetString(7),
            // العمود 8: إجمالي المبلغ المسدّد المحسوب بـ SUM من PaymentAllocations.
            PaidAmount = reader.IsDBNull(8) ? 0m : Convert.ToDecimal(reader.GetInt64(8))
        };
    }

    /// <summary>
    /// يحوّل صفًا واحدًا من قارئ SQLite إلى كائن InvoiceItem.
    /// </summary>
    private static InvoiceItem MapInvoiceItem(SqliteDataReader reader)
    {
        // نعبّئ خصائص الصنف حسب ترتيب الأعمدة في جملة SELECT.
        return new InvoiceItem
        {
            // العمود 0: معرّف الصنف.
            Id = reader.GetString(0),
            // العمود 1: معرّف الفاتورة.
            InvoiceId = reader.GetString(1),
            // العمود 2: اسم الصنف.
            ItemName = reader.GetString(2),
            // العمود 3: الكمية كقيمة decimal دقيقة.
            Quantity = Convert.ToDecimal(reader.GetDouble(3)),
            // العمود 4: سعر الوحدة كقيمة decimal دقيقة.
            UnitPrice = Convert.ToDecimal(reader.GetInt64(4)),
            // العمود 5: حالة الحذف الناعم.
            IsDeleted = reader.GetBoolean(5)
        };
    }
}
