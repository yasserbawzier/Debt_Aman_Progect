using DebtAman.Data.Database;
using DebtAman.Data.Models;
using Microsoft.Data.Sqlite;

namespace DebtAman.Data.Repositories;

/// <summary>
/// كلاس ينفّذ استعلامات جدول العملاء (Customers) في قاعدة بيانات SQLite.
/// يقتصر دوره على قراءة وحفظ البيانات فقط بدون أي قواعد عمل أو حسابات.
/// </summary>
public class CustomerRepository
{
    // أداة فتح الاتصالات بقاعدة البيانات المحقونة عبر الـ Constructor.
    private readonly SqliteConnectionFactory _connectionFactory;

    // جزء مشترك لحساب رصيد العميل داخل SQLite بـ SUM (مجموع الفواتير النشطة - مجموع السندات النشطة).
    // نستخدم COALESCE لتحويل القيمة الفارغة NULL إلى 0 إذا لم يكن للعميل فواتير أو سندات بعد.
    private const string CustomerSelectColumnsSql = """
        SELECT
            c."id",
            c."Name",
            c."Phone",
            c."CreditLimit",
            c."IsDeleted",
            c."CreatedAt",
            c."UpdatedAt",
            COALESCE((SELECT SUM(i."Total") FROM "Invoices" i WHERE i."CustomerId" = c."id" AND i."IsDeleted" = 0), 0)
            - COALESCE((SELECT SUM(p."Amount") FROM "PaymentBonds" p WHERE p."CustomerId" = c."id" AND p."IsDeleted" = 0), 0) AS "Balance",
            (SELECT MAX(p."IssueDate") FROM "PaymentBonds" p WHERE p."CustomerId" = c."id" AND p."IsDeleted" = 0) AS "LastPaymentDate",
            c."AccountType"
        FROM "Customers" c
        """;

    // استعلام حساب العدد الإجمالي للعملاء أو الموردين النشطين لعرضه في ترويسة الشاشة.
    private const string CountActiveCustomersSql = """
        SELECT COUNT(*)
        FROM "Customers"
        WHERE "IsDeleted" = 0 AND "AccountType" = @accountType;
        """;

    // استعلام تجميعي سريع للأرصدة وتاريخ آخر دفعة بـ GROUP BY مرة واحدة (أسرع لفلتر الأعلى دينًا وله فلوس والتقارير).
    private const string CustomerAggregatedSelectSql = """
        SELECT
            c."id",
            c."Name",
            c."Phone",
            c."CreditLimit",
            c."IsDeleted",
            c."CreatedAt",
            c."UpdatedAt",
            COALESCE(inv."TotalInvoices", 0) - COALESCE(pb."TotalPayments", 0) AS "Balance",
            pb."LastPaymentDate",
            c."AccountType"
        FROM "Customers" c
        LEFT JOIN (
            SELECT "CustomerId", SUM("Total") AS "TotalInvoices"
            FROM "Invoices"
            WHERE "IsDeleted" = 0
            GROUP BY "CustomerId"
        ) inv ON inv."CustomerId" = c."id"
        LEFT JOIN (
            SELECT "CustomerId", SUM("Amount") AS "TotalPayments", MAX("IssueDate") AS "LastPaymentDate"
            FROM "PaymentBonds"
            WHERE "IsDeleted" = 0
            GROUP BY "CustomerId"
        ) pb ON pb."CustomerId" = c."id"
        """;

    // استعلام جلب جميع العملاء/الموردين ذوي الرصيد الموجب لتصدير تقرير أرصدة الحسابات مرتبين من الأعلى للأقل.
    private const string SelectAllDebtorsForReportSql = $"""
        SELECT *
        FROM ({CustomerAggregatedSelectSql} WHERE c."IsDeleted" = 0 AND c."AccountType" = @accountType) t
        WHERE t."Balance" > 0
        ORDER BY t."Balance" DESC, t."Name" ASC;
        """;

    // استعلام جلب جميع العملاء/الموردين ذوي الرصيد السالب لتصدير تقرير أرصدة الحسابات.
    private const string SelectAllCreditorsForReportSql = $"""
        SELECT *
        FROM ({CustomerAggregatedSelectSql} WHERE c."IsDeleted" = 0 AND c."AccountType" = @accountType) t
        WHERE t."Balance" < 0
        ORDER BY t."Balance" ASC, t."Name" ASC;
        """;
    private const string SelectPagedCustomersSql = $"""
        {CustomerSelectColumnsSql}
        WHERE c."IsDeleted" = 0 AND c."AccountType" = @accountType
        ORDER BY c."UpdatedAt" DESC
        LIMIT @pageSize OFFSET @offset;
        """;

    // استعلام جلب عميل نشط واحد بمعرّفه.
    private const string SelectCustomerByIdSql = $"""
        {CustomerSelectColumnsSql}
        WHERE c."id" = @customerId AND c."IsDeleted" = 0
        LIMIT 1;
        """;

    // استعلام جلب العملاء المدينين فقط مرتبين من الأعلى دينًا إلى الأقل (20 بـ 20).
    private const string SelectHighestDebtCustomersSql = $"""
        SELECT *
        FROM ({CustomerAggregatedSelectSql} WHERE c."IsDeleted" = 0 AND c."AccountType" = @accountType) t
        WHERE t."Balance" > 0
        ORDER BY t."Balance" DESC, t."UpdatedAt" DESC
        LIMIT @pageSize OFFSET @offset;
        """;

    // استعلام جلب العملاء الذين لهم فلوس مرتبين من أكثر شخص له فلوس (الأكثر سالبية أولًا) (20 بـ 20).
    private const string SelectHighestCreditCustomersSql = $"""
        SELECT *
        FROM ({CustomerAggregatedSelectSql} WHERE c."IsDeleted" = 0 AND c."AccountType" = @accountType) t
        WHERE t."Balance" < 0
        ORDER BY t."Balance" ASC, t."UpdatedAt" DESC
        LIMIT @pageSize OFFSET @offset;
        """;

    // استعلام جلب العملاء المدينين المتأخرين عن السداد لأكثر من 30 يومًا مرتبين بالأعلى دينًا (20 بـ 20).
    private const string SelectOverdueCustomersSql = $"""
        SELECT *
        FROM ({CustomerAggregatedSelectSql} WHERE c."IsDeleted" = 0 AND c."AccountType" = @accountType) t
        WHERE t."Balance" > 0
          AND COALESCE(t."LastPaymentDate", t."CreatedAt") <= @overdueCutoff
        ORDER BY t."Balance" DESC, t."UpdatedAt" DESC
        LIMIT @pageSize OFFSET @offset;
        """;

    // استعلام البحث عن العملاء النشطين بالاسم مع رصيدهم المحسوب ودعم الصفحات.
    private const string SearchCustomersByNameSql = $"""
        {CustomerSelectColumnsSql}
        WHERE c."IsDeleted" = 0 AND c."AccountType" = @accountType AND c."Name" LIKE @searchPattern
        ORDER BY c."Name" ASC
        LIMIT @pageSize OFFSET @offset;
        """;

    // استعلام البحث عن العملاء النشطين برقم الهاتف مع رصيدهم المحسوب ودعم الصفحات.
    private const string SearchCustomersByPhoneSql = $"""
        {CustomerSelectColumnsSql}
        WHERE c."IsDeleted" = 0 AND c."AccountType" = @accountType AND c."Phone" LIKE @searchPattern
        ORDER BY c."Name" ASC
        LIMIT @pageSize OFFSET @offset;
        """;

    // استعلام التحقق من وجود عميل/مورد نشط مسجل بنفس الاسم ضمن نفس التصنيف (مع إمكانية استثناء سجل محدد عند التعديل).
    private const string ExistsCustomerByNameSql = """
        SELECT 1
        FROM "Customers"
        WHERE "IsDeleted" = 0
          AND "AccountType" = @accountType
          AND LOWER(TRIM("Name")) = LOWER(TRIM(@name))
          AND (@excludedId IS NULL OR "id" <> @excludedId)
        LIMIT 1;
        """;

    // استعلام إضافة عميل أو مورد جديد إلى جدول العملاء.
    private const string InsertCustomerSql = """
        INSERT INTO "Customers" ("id", "Name", "Phone", "CreditLimit", "AccountType", "IsDeleted", "CreatedAt", "UpdatedAt")
        VALUES (@id, @name, @phone, @creditLimit, @accountType, @isDeleted, @createdAt, @updatedAt);
        """;

    // استعلام تعديل بيانات عميل نشط موجود في جدول العملاء.
    private const string UpdateCustomerSql = """
        UPDATE "Customers"
        SET "Name" = @name,
            "Phone" = @phone,
            "CreditLimit" = @creditLimit,
            "UpdatedAt" = @updatedAt
        WHERE "id" = @id AND "IsDeleted" = 0;
        """;

    // استعلام الحذف الناعم لسجل العميل نفسه.
    private const string SoftDeleteCustomerSql = """
        UPDATE "Customers"
        SET "IsDeleted" = 1
        WHERE "id" = @customerId AND "IsDeleted" = 0;
        """;

    // استعلام الحذف الناعم لفواتير العميل التابعة له.
    private const string SoftDeleteCustomerInvoicesSql = """
        UPDATE "Invoices"
        SET "IsDeleted" = 1
        WHERE "CustomerId" = @customerId AND "IsDeleted" = 0;
        """;

    // استعلام الحذف الناعم لسندات قبض العميل التابعة له.
    private const string SoftDeleteCustomerPaymentBondsSql = """
        UPDATE "PaymentBonds"
        SET "IsDeleted" = 1
        WHERE "CustomerId" = @customerId AND "IsDeleted" = 0;
        """;

    // استعلام الحذف الناعم لأصناف الفواتير التفصيلية التابعة لفواتير هذا العميل.
    private const string SoftDeleteCustomerInvoiceItemsSql = """
        UPDATE "InvoiceItems"
        SET "IsDeleted" = 1
        WHERE "IsDeleted" = 0
          AND "InvoiceId" IN (SELECT "id" FROM "Invoices" WHERE "CustomerId" = @customerId);
        """;

    // استعلام الحذف الناعم لتوزيعات السندات المرتبطة بفواتير أو سندات هذا العميل.
    private const string SoftDeleteCustomerPaymentAllocationsSql = """
        UPDATE "PaymentAllocations"
        SET "IsDeleted" = 1
        WHERE "IsDeleted" = 0
          AND (
            "InvoiceId" IN (SELECT "id" FROM "Invoices" WHERE "CustomerId" = @customerId)
            OR "PaymentBondId" IN (SELECT "id" FROM "PaymentBonds" WHERE "CustomerId" = @customerId)
          );
        """;

    /// <summary>
    /// يهيئ مستودع العملاء بأداة فتح اتصال قاعدة البيانات.
    /// </summary>
    /// <param name="connectionFactory">مصنع فتح اتصالات SQLite.</param>
    public CustomerRepository(SqliteConnectionFactory connectionFactory)
    {
        // نحفظ مرجع مصنع الاتصالات لاستخدامه في كل استعلام.
        _connectionFactory = connectionFactory;
    }

    /// <summary>
    /// يرجع العدد الإجمالي للعملاء النشطين في قاعدة البيانات باستخدام COUNT.
    /// </summary>
    /// <returns>عدد العملاء النشطين.</returns>
    public async Task<int> GetActiveCountAsync(CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        // نفتح اتصالًا جديدًا بقاعدة البيانات.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();

        // نجهّز أمر العد وننفّذه لإرجاع رقم واحد فقط.
        await using var command = connection.CreateCommand();
        command.CommandText = CountActiveCustomersSql;
        command.Parameters.AddWithValue("@accountType", (int)accountType);

        // نحوّل النتيجة إلى عدد صحيح ونرجعها.
        object? result = await command.ExecuteScalarAsync();
        return Convert.ToInt32(result ?? 0);
    }

    public async Task<List<Customer>> GetPagedAsync(
        int pageNumber,
        int pageSize,
        CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        // نحسب عدد السجلات التي سنتجاوزها للوصول لبداية الصفحة المطلوبة.
        int offset = (pageNumber - 1) * pageSize;

        // نفتح اتصالًا جديدًا بقاعدة البيانات ويُغلق تلقائيًا عند انتهاء الدالة.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();

        // نجهّز أمر الاستعلام ونمرّر معاملات التصفح بشكل آمن.
        await using var command = connection.CreateCommand();
        command.CommandText = SelectPagedCustomersSql;
        command.Parameters.AddWithValue("@accountType", (int)accountType);
        command.Parameters.AddWithValue("@pageSize", pageSize);
        command.Parameters.AddWithValue("@offset", offset);

        // نقرأ النتائج ونحوّلها إلى قائمة عملاء.
        return await ReadCustomersAsync(command);
    }

    /// <summary>
    /// يجلب عميلًا نشطًا واحدًا بمعرّفه مع رصيده وآخر دفعة محسوبة لحظيًا.
    /// </summary>
    public async Task<Customer?> GetByIdAsync(string customerId)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectCustomerByIdSql;
        command.Parameters.AddWithValue("@customerId", customerId);

        List<Customer> customers = await ReadCustomersAsync(command);
        return customers.Count > 0 ? customers[0] : null;
    }

    /// <summary>
    /// يجلب صفحة (20 سجلًا) من العملاء النشطين وفق الفلتر والترتيب المختار مباشرة من SQLite.
    /// </summary>
    public async Task<List<Customer>> GetFilteredPagedAsync(
        CustomerListFilter filter,
        int pageNumber,
        int pageSize,
        string? overdueCutoffIso = null,
        CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        if (filter == CustomerListFilter.All)
        {
            return await GetPagedAsync(pageNumber, pageSize, accountType);
        }

        int offset = (pageNumber - 1) * pageSize;
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = GetFilterSql(filter);
        command.Parameters.AddWithValue("@accountType", (int)accountType);
        command.Parameters.AddWithValue("@pageSize", pageSize);
        command.Parameters.AddWithValue("@offset", offset);

        if (filter == CustomerListFilter.Overdue30Days)
        {
            command.Parameters.AddWithValue("@overdueCutoff", overdueCutoffIso ?? string.Empty);
        }

        return await ReadCustomersAsync(command);
    }

    /// <summary>
    /// يجلب جميع الحسابات ذات الرصيد الموجب (Balance أكبر من 0) حسب التصنيف (عميل / مورد).
    /// </summary>
    public async Task<List<Customer>> GetAllDebtorsForReportAsync(CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectAllDebtorsForReportSql;
        command.Parameters.AddWithValue("@accountType", (int)accountType);
        return await ReadCustomersAsync(command);
    }

    /// <summary>
    /// يجلب جميع الحسابات ذات الرصيد السالب (Balance أصغر من 0) حسب التصنيف (عميل / مورد).
    /// </summary>
    public async Task<List<Customer>> GetAllCreditorsForReportAsync(CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectAllCreditorsForReportSql;
        command.Parameters.AddWithValue("@accountType", (int)accountType);
        return await ReadCustomersAsync(command);
    }

    /// <summary>
    /// يختار استعلام SQLite المناسب لكل نوع فلتر عملاء.
    /// </summary>
    private static string GetFilterSql(CustomerListFilter filter)
    {
        return filter switch
        {
            CustomerListFilter.HighestDebt => SelectHighestDebtCustomersSql,
            CustomerListFilter.HighestCredit => SelectHighestCreditCustomersSql,
            CustomerListFilter.Overdue30Days => SelectOverdueCustomersSql,
            _ => SelectPagedCustomersSql
        };
    }

    /// <summary>
    /// يبحث عن العملاء النشطين بالاسم داخل قاعدة البيانات مع دعم التصفح بالصفحات.
    /// </summary>
    /// <param name="searchText">النص المراد البحث عنه داخل اسم العميل.</param>
    /// <param name="pageNumber">رقم الصفحة المطلوبة (يبدأ من 1).</param>
    /// <param name="pageSize">عدد النتائج في الصفحة الواحدة.</param>
    /// <returns>قائمة العملاء المطابقين للبحث.</returns>
    public async Task<List<Customer>> SearchByNameAsync(
        string searchText,
        int pageNumber,
        int pageSize,
        CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        // نحسب عدد السجلات التي سنتجاوزها حسب رقم الصفحة وحجمها.
        int offset = (pageNumber - 1) * pageSize;

        // نجهّز نمط البحث ليطابق النص في أي موضع داخل اسم العميل.
        string searchPattern = $"%{searchText.Trim()}%";

        // نفتح اتصالًا جديدًا بقاعدة البيانات.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();

        // نجهّز أمر البحث ونمرّر المعاملات لحماية الاستعلام من حقن SQL.
        await using var command = connection.CreateCommand();
        command.CommandText = SearchCustomersByNameSql;
        command.Parameters.AddWithValue("@accountType", (int)accountType);
        command.Parameters.AddWithValue("@searchPattern", searchPattern);
        command.Parameters.AddWithValue("@pageSize", pageSize);
        command.Parameters.AddWithValue("@offset", offset);

        // نقرأ السجلات المطابقة ونرجعها كقائمة عملاء.
        return await ReadCustomersAsync(command);
    }

    public async Task<List<Customer>> SearchByPhoneAsync(
        string phoneNumber,
        int pageNumber,
        int pageSize,
        CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        // نحسب عدد السجلات التي سنتجاوزها حسب رقم الصفحة وحجمها.
        int offset = (pageNumber - 1) * pageSize;

        // نجهّز نمط البحث ليطابق الرقم أو جزءًا منه داخل عمود الهاتف.
        string searchPattern = $"%{phoneNumber.Trim()}%";

        // نفتح اتصالًا جديدًا بقاعدة البيانات.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();

        // نجهّز أمر البحث ونمرّر المعاملات بشكل آمن.
        await using var command = connection.CreateCommand();
        command.CommandText = SearchCustomersByPhoneSql;
        command.Parameters.AddWithValue("@accountType", (int)accountType);
        command.Parameters.AddWithValue("@searchPattern", searchPattern);
        command.Parameters.AddWithValue("@pageSize", pageSize);
        command.Parameters.AddWithValue("@offset", offset);

        // نقرأ السجلات المطابقة ونرجعها كقائمة عملاء.
        return await ReadCustomersAsync(command);
    }

    public async Task<bool> ExistsByNameAsync(
        string name,
        string? excludedCustomerId = null,
        CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        // نفتح اتصالًا جديدًا بقاعدة البيانات.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();

        // نجهّز أمر الفحص ونمرّر الاسم والمعرّف المستثنى إن وُجد.
        await using var command = connection.CreateCommand();
        command.CommandText = ExistsCustomerByNameSql;
        command.Parameters.AddWithValue("@accountType", (int)accountType);
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@excludedId", (object?)excludedCustomerId ?? DBNull.Value);

        // إذا رجعت أي قيمة فهذا يعني أن الاسم مسجّل مسبقًا.
        object? result = await command.ExecuteScalarAsync();
        return result is not null;
    }

    /// <summary>
    /// يحفظ عميلًا جديدًا في جدول العملاء بقاعدة البيانات بشكل غير متزامن.
    /// </summary>
    /// <param name="customer">بيانات العميل المراد إضافته.</param>
    public async Task AddAsync(Customer customer)
    {
        // نفتح اتصالًا جديدًا بقاعدة البيانات ويُغلق تلقائيًا عند انتهاء الدالة.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();

        // نجهّز أمر الإضافة ونمرّر جميع الحقول كمعاملات آمنة.
        await using var command = connection.CreateCommand();
        command.CommandText = InsertCustomerSql;
        command.Parameters.AddWithValue("@id", customer.Id);
        command.Parameters.AddWithValue("@name", customer.Name);
        // إذا كان رقم الهاتف غير مُدخل نخزّنه كقيمة NULL في قاعدة البيانات.
        command.Parameters.AddWithValue("@phone", (object?)customer.Phone ?? DBNull.Value);
        // نخزّن الحد الائتماني كعدد صحيح مطابق لنوع INTEGER في جدول Customers.
        command.Parameters.AddWithValue("@creditLimit", Convert.ToInt64(customer.CreditLimit));
        command.Parameters.AddWithValue("@accountType", (int)customer.AccountType);
        command.Parameters.AddWithValue("@isDeleted", customer.IsDeleted ? 1 : 0);
        command.Parameters.AddWithValue("@createdAt", customer.CreatedAt);
        command.Parameters.AddWithValue("@updatedAt", customer.UpdatedAt);

        // ننفّذ أمر الإضافة بشكل غير متزامن.
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// يعدّل بيانات عميل نشط موجود في قاعدة البيانات بشكل غير متزامن.
    /// </summary>
    /// <param name="customer">بيانات العميل المحدّثة مع معرّفه.</param>
    /// <returns>true إذا تم تحديث سجل العميل، وfalse إذا لم يكن موجودًا أو كان محذوفًا.</returns>
    public async Task<bool> UpdateAsync(Customer customer)
    {
        // نفتح اتصالًا جديدًا بقاعدة البيانات.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();

        // نجهّز أمر التعديل ونمرّر الحقول المحدّثة كمعاملات آمنة.
        await using var command = connection.CreateCommand();
        command.CommandText = UpdateCustomerSql;
        command.Parameters.AddWithValue("@id", customer.Id);
        command.Parameters.AddWithValue("@name", customer.Name);
        // إذا كان رقم الهاتف غير مُدخل نخزّنه كقيمة NULL.
        command.Parameters.AddWithValue("@phone", (object?)customer.Phone ?? DBNull.Value);
        // نخزّن الحد الائتماني كعدد صحيح مطابق لنوع INTEGER في SQLite.
        command.Parameters.AddWithValue("@creditLimit", Convert.ToInt64(customer.CreditLimit));
        command.Parameters.AddWithValue("@updatedAt", customer.UpdatedAt);

        // ننفّذ التعديل ونرجع true إذا تأثر صف واحد على الأقل.
        int affectedRows = await command.ExecuteNonQueryAsync();
        return affectedRows > 0;
    }

    /// <summary>
    /// ينفّذ الحذف الناعم للعميل مع فواتيره وأصنافها وسنداته وتوزيعاتها داخل معاملة واحدة (Transaction).
    /// </summary>
    /// <param name="customerId">معرّف العميل المراد حذفه منطقيًا.</param>
    /// <returns>true إذا تم حذف العميل وتوابعه بنجاح، وfalse إذا لم يكن موجودًا أو كان محذوفًا مسبقًا.</returns>
    public async Task<bool> SoftDeleteAsync(string customerId)
    {
        // نفتح اتصالًا بقاعدة البيانات لتنفيذ عملية الحذف الناعم.
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();

        // نبدأ معاملة (Transaction) حتى تُحفظ كل خطوات الحذف معًا كوحدة واحدة.
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync();

        // ننفّذ الحذف الناعم لسجل العميل نفسه ونحفظ عدد الصفوف المتأثرة.
        int affectedRows = await ExecuteSoftDeleteAsync(transaction, SoftDeleteCustomerSql, customerId);

        // إذا لم نجد العميل أو كان محذوفًا مسبقًا نخرج فورًا دون تنفيذ بقية الأوامر.
        if (affectedRows == 0)
        {
            return false;
        }

        // ننفّذ الحذف الناعم لجميع توابع العميل (التوزيعات، الأصناف، الفواتير، السندات).
        await ExecuteSoftDeleteAsync(transaction, SoftDeleteCustomerPaymentAllocationsSql, customerId);
        await ExecuteSoftDeleteAsync(transaction, SoftDeleteCustomerInvoiceItemsSql, customerId);
        await ExecuteSoftDeleteAsync(transaction, SoftDeleteCustomerInvoicesSql, customerId);
        await ExecuteSoftDeleteAsync(transaction, SoftDeleteCustomerPaymentBondsSql, customerId);

        // نعتمد المعاملة لحفظ جميع التغييرات نهائيًا في قاعدة البيانات.
        await transaction.CommitAsync();

        // نرجع true لتأكيد نجاح الحذف الناعم للعميل وكافة توابعه.
        return true;
    }

    /// <summary>
    /// ينفّذ أمر حذف ناعم واحد داخل المعاملة الحالية باستخدام معرّف العميل.
    /// </summary>
    /// <param name="transaction">المعاملة المفتوحة حاليًا.</param>
    /// <param name="sql">جملة التحديث الخاصة بالحذف الناعم.</param>
    /// <param name="customerId">معرّف العميل المستهدف.</param>
    /// <returns>عدد الصفوف التي تم تحديثها.</returns>
    private static async Task<int> ExecuteSoftDeleteAsync(SqliteTransaction transaction, string sql, string customerId)
    {
        // ننشئ أمر SQL مربوطًا بالاتصال والمعاملة الحالية.
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;

        // نمرّر معرّف العميل كمعامل آمن للاستعلام.
        command.Parameters.AddWithValue("@customerId", customerId);

        // ننفّذ التحديث ونرجع عدد الصفوف المتأثرة.
        return await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// يقرأ جميع صفوف العملاء الناتجة عن أمر استعلام ويحوّلها إلى قائمة.
    /// </summary>
    /// <param name="command">أمر SQL الجاهز للتنفيذ.</param>
    /// <returns>قائمة كائنات العملاء المقروءة من قاعدة البيانات.</returns>
    private static async Task<List<Customer>> ReadCustomersAsync(SqliteCommand command)
    {
        // نجهّز القائمة التي ستجمع العملاء المقروءين.
        var customers = new List<Customer>();

        // ننفّذ الاستعلام ونفتح قارئ البيانات بشكل غير متزامن.
        await using var reader = await command.ExecuteReaderAsync();

        // نمر على كل صف يعيده الاستعلام ونضيفه إلى القائمة.
        while (await reader.ReadAsync())
        {
            // نحوّل الصف الحالي إلى كائن Customer ونضيفه للقائمة.
            customers.Add(MapCustomer(reader));
        }

        // نرجع القائمة النهائية بعد قراءة جميع الصفوف.
        return customers;
    }

    /// <summary>
    /// يحوّل صفًا واحدًا من قارئ SQLite إلى كائن Customer.
    /// </summary>
    /// <param name="reader">قارئ البيانات الواقف على الصف الحالي.</param>
    /// <returns>كائن Customer مملوء ببيانات الصف.</returns>
    private static Customer MapCustomer(SqliteDataReader reader)
    {
        // ننشئ كائن عميل جديد ونقرأ كل عمود حسب ترتيبه في جملة SELECT.
        return new Customer
        {
            // العمود 0: معرّف العميل.
            Id = reader.GetString(0),
            // العمود 1: اسم العميل.
            Name = reader.GetString(1),
            // العمود 2: رقم الهاتف (قد يكون فارغًا NULL في قاعدة البيانات).
            Phone = reader.IsDBNull(2) ? null : reader.GetString(2),
            // العمود 3: الحد الائتماني كقيمة عشرية دقيقة decimal.
            CreditLimit = reader.IsDBNull(3) ? 0m : Convert.ToDecimal(reader.GetInt64(3)),
            // العمود 4: حالة الحذف الناعم.
            IsDeleted = reader.GetBoolean(4),
            // العمود 5: تاريخ الإنشاء.
            CreatedAt = reader.GetString(5),
            // العمود 6: تاريخ آخر تحديث.
            UpdatedAt = reader.GetString(6),
            // العمود 7: الرصيد المحسوب لحظيًا من قاعدة البيانات كقيمة decimal دقيقة.
            Balance = reader.IsDBNull(7) ? 0m : Convert.ToDecimal(reader.GetInt64(7)),
            // العمود 8: تاريخ آخر دفعة سداد نشطة للعميل (أو null إذا لم يسدّد بعد).
            LastPaymentDate = reader.IsDBNull(8) ? null : reader.GetString(8),
            // العمود 9: نوع الحساب (0 = عميل، 1 = مورد).
            AccountType = reader.IsDBNull(9) ? CustomerAccountType.Customer : (CustomerAccountType)reader.GetInt32(9)
        };
    }
}
