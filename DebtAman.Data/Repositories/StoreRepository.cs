using DebtAman.Data.Database;
using DebtAman.Data.Models;
using Microsoft.Data.Sqlite;

namespace DebtAman.Data.Repositories;

/// <summary>
/// كلاس ينفّذ استعلامات جدول بيانات المتجر (Stores) في SQLite.
/// القاعدة مخصصة لمتجر واحد فقط، لذا يتعامل مع سجل المتجر الوحيد.
/// </summary>
public class StoreRepository
{
    // أداة فتح الاتصالات بقاعدة البيانات المحقونة عبر الـ Constructor.
    private readonly SqliteConnectionFactory _connectionFactory;

    // استعلام جلب بيانات المتجر المسجل مع توثيق الموافقة على سياسة الخصوصية.
    private const string SelectStoreSql = """
        SELECT "id", "StoreName", "StorePhone", "PasswordHash", "IsActive", "PrivacyPolicyAccepted", "PrivacyPolicyAcceptedAt"
        FROM "Stores"
        LIMIT 1;
        """;

    // استعلام إضافة بيانات المتجر لأول مرة مع حفظ تاريخ الموافقة على سياسة الخصوصية.
    private const string InsertStoreSql = """
        INSERT INTO "Stores" ("id", "StoreName", "StorePhone", "PasswordHash", "IsActive", "PrivacyPolicyAccepted", "PrivacyPolicyAcceptedAt")
        VALUES (@id, @storeName, @storePhone, @passwordHash, @isActive, @privacyAccepted, @privacyAcceptedAt);
        """;

    // استعلام تعديل اسم المتجر وهاتفه وحالته.
    private const string UpdateStoreSql = """
        UPDATE "Stores"
        SET "StoreName" = @storeName,
            "StorePhone" = @storePhone,
            "IsActive" = @isActive
        WHERE "id" = @id;
        """;

    // استعلام تحديث الرمز السري المشفر (SHA256) للمتجر.
    private const string UpdatePasswordHashSql = """
        UPDATE "Stores"
        SET "PasswordHash" = @passwordHash
        WHERE "id" = @id;
        """;

    /// <summary>
    /// يهيئ مستودع المتجر بمصنع فتح اتصالات SQLite.
    /// </summary>
    public StoreRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>
    /// يجلب بيانات المتجر المسجل أو null إذا لم يُسجّل المتجر بعد.
    /// </summary>
    public async Task<Store?> GetAsync()
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectStoreSql;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return MapStore(reader);
    }

    /// <summary>
    /// يحفظ بيانات المتجر الجديد في جدول Stores.
    /// </summary>
    public async Task AddAsync(Store store)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = InsertStoreSql;
        command.Parameters.AddWithValue("@id", store.Id);
        command.Parameters.AddWithValue("@storeName", store.StoreName);
        command.Parameters.AddWithValue("@storePhone", store.StorePhone);
        command.Parameters.AddWithValue("@passwordHash", store.PasswordHash);
        command.Parameters.AddWithValue("@isActive", store.IsActive ? 1 : 0);
        command.Parameters.AddWithValue("@privacyAccepted", store.PrivacyPolicyAccepted ? 1 : 0);
        command.Parameters.AddWithValue("@privacyAcceptedAt", (object?)store.PrivacyPolicyAcceptedAt ?? DBNull.Value);

        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// يعدّل اسم المتجر ورقم هاتفه وحالة تفعيله.
    /// </summary>
    public async Task<bool> UpdateAsync(Store store)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = UpdateStoreSql;
        command.Parameters.AddWithValue("@id", store.Id);
        command.Parameters.AddWithValue("@storeName", store.StoreName);
        command.Parameters.AddWithValue("@storePhone", store.StorePhone);
        command.Parameters.AddWithValue("@isActive", store.IsActive ? 1 : 0);

        int affectedRows = await command.ExecuteNonQueryAsync();
        return affectedRows > 0;
    }

    /// <summary>
    /// يحدّث الرمز السري المشفر (SHA256) لحساب المتجر.
    /// </summary>
    public async Task<bool> UpdatePasswordHashAsync(string storeId, string passwordHash)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = UpdatePasswordHashSql;
        command.Parameters.AddWithValue("@id", storeId);
        command.Parameters.AddWithValue("@passwordHash", passwordHash);

        int affectedRows = await command.ExecuteNonQueryAsync();
        return affectedRows > 0;
    }

    /// <summary>
    /// يحسب بصمة مختصرة وسريعة لمحتوى بيانات المتجر والعملاء والفواتير والسندات والتوزيعات
    /// (باستثناء تاريخ آخر فحص اشتراك) لمعرفة هل تغيّرت قاعدة البيانات قبل الرفع السحابي التلقائي.
    /// </summary>
    public async Task<string> GetBusinessDataFingerprintAsync()
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT
                COALESCE((SELECT COUNT(1) || ':' || COALESCE(MAX("StoreName"), '') || ':' || COALESCE(MAX("StorePhone"), '') || ':' || COALESCE(MAX("PasswordHash"), '') FROM "Stores"), '') || '|' ||
                COALESCE((SELECT COUNT(1) || ':' || COALESCE(SUM(CASE WHEN "IsDeleted" = 0 THEN 1 ELSE 0 END), 0) || ':' || COALESCE(MAX("UpdatedAt"), '') FROM "Customers"), '') || '|' ||
                COALESCE((SELECT COUNT(1) || ':' || COALESCE(SUM(CASE WHEN "IsDeleted" = 0 THEN "Total" ELSE 0 END), 0) || ':' || COALESCE(SUM(CASE WHEN "IsDeleted" = 1 THEN 1 ELSE 0 END), 0) FROM "Invoices"), '') || '|' ||
                COALESCE((SELECT COUNT(1) FROM "InvoiceItems"), 0) || '|' ||
                COALESCE((SELECT COUNT(1) || ':' || COALESCE(SUM(CASE WHEN "IsDeleted" = 0 THEN "Amount" ELSE 0 END), 0) || ':' || COALESCE(SUM(CASE WHEN "IsDeleted" = 1 THEN 1 ELSE 0 END), 0) FROM "PaymentBonds"), '') || '|' ||
                COALESCE((SELECT COUNT(1) || ':' || COALESCE(SUM(CASE WHEN "IsDeleted" = 0 THEN "AllocatedAmount" ELSE 0 END), 0) FROM "PaymentAllocations"), '');
            """;

        object? result = await command.ExecuteScalarAsync();
        return Convert.ToString(result, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
    }

    /// <summary>
    /// يحذف جميع السجلات من كافة جداول قاعدة البيانات المحلية بالترتيب الصحيح للعلاقات (بعد أخذ النسخة السحابية).
    /// </summary>
    public async Task ClearAllDataAsync()
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync();

        // نحذف الجداول التابعة أولاً ثم الرئيسية احترامًا لقيد ON DELETE RESTRICT.
        await using var deleteCommand = connection.CreateCommand();
        deleteCommand.Transaction = transaction;
        deleteCommand.CommandText = """
            DELETE FROM "PaymentAllocations";
            DELETE FROM "InvoiceItems";
            DELETE FROM "PaymentBonds";
            DELETE FROM "Invoices";
            DELETE FROM "Customers";
            DELETE FROM "Subscriptions";
            DELETE FROM "Stores";
            """;

        await deleteCommand.ExecuteNonQueryAsync();
        await transaction.CommitAsync();

        // ننظّف المساحة الفارغة في ملف SQLite بعد إفراغ الجداول.
        await using var vacuumCommand = connection.CreateCommand();
        vacuumCommand.CommandText = "VACUUM;";
        await vacuumCommand.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// يحوّل صفًا واحدًا من قارئ SQLite إلى كائن Store.
    /// </summary>
    private static Store MapStore(SqliteDataReader reader)
    {
        return new Store
        {
            Id = reader.GetString(0),
            StoreName = reader.GetString(1),
            StorePhone = reader.GetString(2),
            PasswordHash = reader.GetString(3),
            IsActive = reader.GetBoolean(4),
            PrivacyPolicyAccepted = !reader.IsDBNull(5) && reader.GetBoolean(5),
            PrivacyPolicyAcceptedAt = reader.IsDBNull(6) ? null : reader.GetString(6)
        };
    }
}
