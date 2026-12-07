using DebtAman.Data.Database;
using DebtAman.Data.Models;
using Microsoft.Data.Sqlite;

namespace DebtAman.Data.Repositories;

/// <summary>
/// كلاس ينفّذ استعلامات جدول الاشتراكات والترخيص المحلي (Subscriptions) في SQLite.
/// </summary>
public class SubscriptionRepository
{
    // أداة فتح الاتصالات بقاعدة البيانات المحقونة عبر الـ Constructor.
    private readonly SqliteConnectionFactory _connectionFactory;

    // استعلام جلب الاشتراك النشط الحالي (الأحدث تاريخ انتهاء).
    private const string SelectActiveSubscriptionSql = """
        SELECT "id", "PlanType", "StartDate", "EndDate", "IsActive", "LastCheckDate"
        FROM "Subscriptions"
        WHERE "IsActive" = 1
        ORDER BY "EndDate" DESC
        LIMIT 1;
        """;

    // استعلام جلب أحدث سجل اشتراك بغض النظر عن حالته (لمعرفة هل تم إيقافه من الإدارة).
    private const string SelectLatestSubscriptionSql = """
        SELECT "id", "PlanType", "StartDate", "EndDate", "IsActive", "LastCheckDate"
        FROM "Subscriptions"
        ORDER BY rowid DESC
        LIMIT 1;
        """;

    // استعلام تعطيل أي اشتراك نشط سابق قبل تفعيل اشتراك جديد.
    private const string DeactivateAllSubscriptionsSql = """
        UPDATE "Subscriptions"
        SET "IsActive" = 0
        WHERE "IsActive" = 1;
        """;

    // استعلام إضافة اشتراك جديد إلى جدول Subscriptions.
    private const string InsertSubscriptionSql = """
        INSERT INTO "Subscriptions" ("id", "PlanType", "StartDate", "EndDate", "IsActive", "LastCheckDate")
        VALUES (@id, @planType, @startDate, @endDate, @isActive, @lastCheckDate);
        """;

    // استعلام تحديث آخر تاريخ فتح للتطبيق لمنع إرجاع ساعة الجوال للخلف.
    private const string UpdateLastCheckDateSql = """
        UPDATE "Subscriptions"
        SET "LastCheckDate" = @lastCheckDate
        WHERE "id" = @id;
        """;

    /// <summary>
    /// يهيئ مستودع الاشتراكات بمصنع فتح اتصالات SQLite.
    /// </summary>
    public SubscriptionRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>
    /// يجلب الاشتراك النشط الحالي أو null إذا لم يوجد اشتراك مفعّل.
    /// </summary>
    public async Task<Subscription?> GetActiveAsync()
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectActiveSubscriptionSql;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return MapSubscription(reader);
    }

    /// <summary>
    /// يجلب أحدث سجل اشتراك محفوظ (نشطًا كان أو موقوفًا) لتمييز الحساب الموقوف عن الحساب القديم.
    /// </summary>
    public async Task<Subscription?> GetLatestAsync()
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = SelectLatestSubscriptionSql;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return MapSubscription(reader);
    }

    /// <summary>
    /// يعطّل الاشتراكات السابقة ويحفظ الاشتراك الجديد كاشتراك معتمد داخل معاملة واحدة (Transaction).
    /// </summary>
    public async Task AddAsync(Subscription subscription)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync();

        // إذا كان الاشتراك الجديد نشطًا نعطّل الاشتراكات النشطة السابقة أولًا.
        if (subscription.IsActive)
        {
            await using var deactivateCommand = connection.CreateCommand();
            deactivateCommand.Transaction = transaction;
            deactivateCommand.CommandText = DeactivateAllSubscriptionsSql;
            await deactivateCommand.ExecuteNonQueryAsync();
        }

        // نحفظ سجل الاشتراك الجديد داخل نفس المعاملة.
        await using var insertCommand = connection.CreateCommand();
        insertCommand.Transaction = transaction;
        insertCommand.CommandText = InsertSubscriptionSql;
        insertCommand.Parameters.AddWithValue("@id", subscription.Id);
        insertCommand.Parameters.AddWithValue("@planType", subscription.PlanType);
        insertCommand.Parameters.AddWithValue("@startDate", subscription.StartDate);
        insertCommand.Parameters.AddWithValue("@endDate", subscription.EndDate);
        insertCommand.Parameters.AddWithValue("@isActive", subscription.IsActive ? 1 : 0);
        insertCommand.Parameters.AddWithValue("@lastCheckDate", subscription.LastCheckDate);
        await insertCommand.ExecuteNonQueryAsync();

        await transaction.CommitAsync();
    }

    /// <summary>
    /// يحدّث آخر تاريخ تم فيه فتح التطبيق لمنع التلاعب بساعة الجهاز.
    /// </summary>
    public async Task<bool> UpdateLastCheckDateAsync(string subscriptionId, string lastCheckDate)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = UpdateLastCheckDateSql;
        command.Parameters.AddWithValue("@id", subscriptionId);
        command.Parameters.AddWithValue("@lastCheckDate", lastCheckDate);

        int affectedRows = await command.ExecuteNonQueryAsync();
        return affectedRows > 0;
    }

    /// <summary>
    /// يحوّل صفًا واحدًا من قارئ SQLite إلى كائن Subscription.
    /// </summary>
    private static Subscription MapSubscription(SqliteDataReader reader)
    {
        return new Subscription
        {
            Id = reader.GetString(0),
            PlanType = reader.GetString(1),
            StartDate = reader.GetString(2),
            EndDate = reader.GetString(3),
            IsActive = reader.GetBoolean(4),
            LastCheckDate = reader.GetString(5)
        };
    }
}
