using Microsoft.Data.Sqlite;

namespace DebtAman.Data.Database;

/// <summary>
/// كلاس ينشئ جداول وفهارس قاعدة بيانات SQLite من المخطط المعتمد عند بدء تشغيل التطبيق.
/// جميع أوامر الإنشاء تستخدم IF NOT EXISTS، لذلك يمكن استدعاؤه بأمان عند كل تشغيل.
/// </summary>
public class DatabaseInitializer
{
    // مصنع فتح الاتصالات بقاعدة البيانات المحقون عبر الـ Constructor.
    private readonly SqliteConnectionFactory _connectionFactory;

    // مخطط إنشاء الجداول السبعة والفهارس مطابق تمامًا لملف schema_sqlite_final.sql.
    private const string SchemaSql = """
        CREATE TABLE IF NOT EXISTS "Stores" (
          "id" TEXT PRIMARY KEY,
          "StoreName" TEXT NOT NULL,
          "StorePhone" TEXT NOT NULL UNIQUE,
          "PasswordHash" TEXT NOT NULL,
          "IsActive" BOOLEAN NOT NULL DEFAULT 1,
          "PrivacyPolicyAccepted" BOOLEAN NOT NULL DEFAULT 0,
          "PrivacyPolicyAcceptedAt" TEXT NULL
        );

        CREATE TABLE IF NOT EXISTS "Subscriptions" (
          "id" TEXT PRIMARY KEY,
          "PlanType" TEXT NOT NULL,
          "StartDate" TEXT NOT NULL,
          "EndDate" TEXT NOT NULL,
          "IsActive" BOOLEAN NOT NULL DEFAULT 1,
          "LastCheckDate" TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS "Customers" (
          "id" TEXT PRIMARY KEY,
          "Name" TEXT NOT NULL,
          "Phone" TEXT,
          "CreditLimit" INTEGER DEFAULT 0,
          "AccountType" INTEGER NOT NULL DEFAULT 0,
          "IsDeleted" BOOLEAN NOT NULL DEFAULT 0,
          "CreatedAt" TEXT NOT NULL DEFAULT '',
          "UpdatedAt" TEXT NOT NULL DEFAULT ''
        );

        CREATE TABLE IF NOT EXISTS "Invoices" (
          "id" TEXT PRIMARY KEY,
          "InvoiceNumber" INTEGER NOT NULL,
          "CustomerId" TEXT NOT NULL,
          "Total" INTEGER NOT NULL,
          "Notes" TEXT,
          "IsDetailed" BOOLEAN NOT NULL DEFAULT 0,
          "IsDeleted" BOOLEAN NOT NULL DEFAULT 0,
          "IssueDate" TEXT NOT NULL,
          FOREIGN KEY ("CustomerId") REFERENCES "Customers"("id") ON DELETE RESTRICT ON UPDATE CASCADE
        );

        CREATE TABLE IF NOT EXISTS "InvoiceItems" (
          "id" TEXT PRIMARY KEY,
          "InvoiceId" TEXT NOT NULL,
          "ItemName" TEXT NOT NULL,
          "Quantity" REAL NOT NULL DEFAULT 1.0,
          "UnitPrice" INTEGER NOT NULL,
          "IsDeleted" BOOLEAN NOT NULL DEFAULT 0,
          FOREIGN KEY ("InvoiceId") REFERENCES "Invoices"("id") ON DELETE RESTRICT ON UPDATE CASCADE
        );

        CREATE TABLE IF NOT EXISTS "PaymentBonds" (
          "id" TEXT PRIMARY KEY,
          "BondNumber" INTEGER NOT NULL,
          "CustomerId" TEXT NOT NULL,
          "Amount" INTEGER NOT NULL,
          "Notes" TEXT,
          "IsDeleted" BOOLEAN NOT NULL DEFAULT 0,
          "IssueDate" TEXT NOT NULL,
          FOREIGN KEY ("CustomerId") REFERENCES "Customers"("id") ON DELETE RESTRICT ON UPDATE CASCADE
        );

        CREATE TABLE IF NOT EXISTS "PaymentAllocations" (
          "id" TEXT PRIMARY KEY,
          "PaymentBondId" TEXT NOT NULL,
          "InvoiceId" TEXT NOT NULL,
          "AllocatedAmount" INTEGER NOT NULL CHECK ("AllocatedAmount" > 0),
          "IsDeleted" BOOLEAN NOT NULL DEFAULT 0,
          FOREIGN KEY ("PaymentBondId") REFERENCES "PaymentBonds"("id") ON DELETE RESTRICT ON UPDATE CASCADE,
          FOREIGN KEY ("InvoiceId") REFERENCES "Invoices"("id") ON DELETE RESTRICT ON UPDATE CASCADE
        );

        CREATE INDEX IF NOT EXISTS "idx_customers_name"
          ON "Customers"("Name")
          WHERE "IsDeleted" = 0;

        CREATE INDEX IF NOT EXISTS "idx_customers_phone"
          ON "Customers"("Phone")
          WHERE "IsDeleted" = 0;

        CREATE INDEX IF NOT EXISTS "idx_customers_updated"
          ON "Customers"("UpdatedAt" DESC)
          WHERE "IsDeleted" = 0;

        CREATE INDEX IF NOT EXISTS "idx_invoices_customer_date"
          ON "Invoices"("CustomerId", "IssueDate" DESC)
          WHERE "IsDeleted" = 0;

        CREATE INDEX IF NOT EXISTS "idx_invoices_issue_date"
          ON "Invoices"("IssueDate" DESC)
          WHERE "IsDeleted" = 0;

        CREATE INDEX IF NOT EXISTS "idx_invoice_items_invoice"
          ON "InvoiceItems"("InvoiceId")
          WHERE "IsDeleted" = 0;

        CREATE INDEX IF NOT EXISTS "idx_invoice_items_name"
          ON "InvoiceItems"("ItemName")
          WHERE "IsDeleted" = 0;

        CREATE INDEX IF NOT EXISTS "idx_payment_bonds_customer_date"
          ON "PaymentBonds"("CustomerId", "IssueDate" DESC)
          WHERE "IsDeleted" = 0;

        CREATE INDEX IF NOT EXISTS "idx_payment_bonds_issue_date"
          ON "PaymentBonds"("IssueDate" DESC)
          WHERE "IsDeleted" = 0;

        CREATE UNIQUE INDEX IF NOT EXISTS "ux_payment_allocations_bond_invoice_active"
          ON "PaymentAllocations"("PaymentBondId", "InvoiceId")
          WHERE "IsDeleted" = 0;

        CREATE INDEX IF NOT EXISTS "idx_payment_allocations_invoice"
          ON "PaymentAllocations"("InvoiceId")
          WHERE "IsDeleted" = 0;
        """;

    /// <summary>
    /// يهيئ كلاس إنشاء قاعدة البيانات بمصنع فتح الاتصالات.
    /// </summary>
    /// <param name="connectionFactory">مصنع فتح اتصالات SQLite.</param>
    public DatabaseInitializer(SqliteConnectionFactory connectionFactory)
    {
        // نحفظ مرجع مصنع الاتصالات لاستخدامه عند تهيئة القاعدة.
        _connectionFactory = connectionFactory;
    }

    /// <summary>
    /// ينفّذ أوامر إنشاء جميع الجداول والفهارس داخل معاملة واحدة (Transaction).
    /// </summary>
    public async Task InitializeAsync()
    {
        // نفتح اتصالًا بقاعدة البيانات (يُنشئ ملف القاعدة تلقائيًا عند أول تشغيل).
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();

        // نبدأ معاملة واحدة حتى تُنشأ كل الجداول والفهارس معًا بدون نقص.
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync();

        // نجهّز أمر تنفيذ مخطط قاعدة البيانات ونربطه بالمعاملة.
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = SchemaSql;

        // ننفّذ إنشاء الجداول والفهارس بشكل غير متزامن.
        await command.ExecuteNonQueryAsync();

        // نضيف عمودي توثيق سياسة الخصوصية تلقائيًا لقواعد البيانات القديمة دون فقدان أي بيانات.
        await EnsureStorePrivacyColumnsAsync(connection, transaction);

        // نضيف عمود نوع الحساب (عميل / مورد) تلقائيًا لقواعد البيانات القديمة دون فقدان أي بيانات.
        await EnsureCustomerAccountTypeColumnAsync(connection, transaction);

        // نعتمد المعاملة لحفظ البنية في ملف قاعدة البيانات.
        await transaction.CommitAsync();
    }

    /// <summary>
    /// يتحقق من وجود عمودي الموافقة على سياسة الخصوصية في جدول Stores ويضيفهما بأمان لقواعد البيانات القديمة.
    /// </summary>
    private static async Task EnsureStorePrivacyColumnsAsync(SqliteConnection connection, SqliteTransaction transaction)
    {
        var existingColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var pragmaCmd = connection.CreateCommand())
        {
            pragmaCmd.Transaction = transaction;
            pragmaCmd.CommandText = "PRAGMA table_info(\"Stores\");";
            await using var reader = await pragmaCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                existingColumns.Add(reader.GetString(1));
            }
        }

        if (!existingColumns.Contains("PrivacyPolicyAccepted"))
        {
            await using var alterCmd = connection.CreateCommand();
            alterCmd.Transaction = transaction;
            alterCmd.CommandText = "ALTER TABLE \"Stores\" ADD COLUMN \"PrivacyPolicyAccepted\" BOOLEAN NOT NULL DEFAULT 0;";
            await alterCmd.ExecuteNonQueryAsync();
        }

        if (!existingColumns.Contains("PrivacyPolicyAcceptedAt"))
        {
            await using var alterCmd = connection.CreateCommand();
            alterCmd.Transaction = transaction;
            alterCmd.CommandText = "ALTER TABLE \"Stores\" ADD COLUMN \"PrivacyPolicyAcceptedAt\" TEXT NULL;";
            await alterCmd.ExecuteNonQueryAsync();
        }
    }

    /// <summary>
    /// يتحقق من وجود عمود نوع الحساب (AccountType) في جدول Customers ويضيفه بأمان لقواعد البيانات القديمة
    /// مع اعتبار جميع السجلات السابقة عملاء (0) تلقائيًا، ثم ينشئ الفهرس المساعد.
    /// </summary>
    private static async Task EnsureCustomerAccountTypeColumnAsync(SqliteConnection connection, SqliteTransaction transaction)
    {
        var existingColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var pragmaCmd = connection.CreateCommand())
        {
            pragmaCmd.Transaction = transaction;
            pragmaCmd.CommandText = "PRAGMA table_info(\"Customers\");";
            await using var reader = await pragmaCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                existingColumns.Add(reader.GetString(1));
            }
        }

        if (!existingColumns.Contains("AccountType"))
        {
            await using var alterCmd = connection.CreateCommand();
            alterCmd.Transaction = transaction;
            alterCmd.CommandText = "ALTER TABLE \"Customers\" ADD COLUMN \"AccountType\" INTEGER NOT NULL DEFAULT 0;";
            await alterCmd.ExecuteNonQueryAsync();
        }

        await using var indexCmd = connection.CreateCommand();
        indexCmd.Transaction = transaction;
        indexCmd.CommandText = """
            CREATE INDEX IF NOT EXISTS "idx_customers_account_type"
              ON "Customers"("AccountType", "UpdatedAt" DESC)
              WHERE "IsDeleted" = 0;
            """;
        await indexCmd.ExecuteNonQueryAsync();
    }
}
