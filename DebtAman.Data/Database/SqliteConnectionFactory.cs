using Microsoft.Data.Sqlite;

namespace DebtAman.Data.Database;

/// <summary>
/// كلاس ينفّذ الربط بقاعدة بيانات SQLite المحلية.
/// يستقبل مسار ملف قاعدة البيانات عبر الـ Constructor ويفتح الاتصال مع تفعيل قيود العلاقات.
/// </summary>
public class SqliteConnectionFactory
{
    // نص الاتصال بقاعدة بيانات SQLite المبني من مسار الملف.
    private readonly string _connectionString;

    // أوامر SQLite لتجهيز كل اتصال للعمل بأمان وسرعة على الجوالات:
    // 1) foreign_keys: حماية علاقات الجداول.
    // 2) busy_timeout: الانتظار حتى 5 ثوانٍ بدل الانهيار لو كانت القاعدة مشغولة.
    // ملاحظة أداء: وضع WAL ثابت داخل ملف القاعدة، لذلك ننفّذه مرة واحدة فقط عند أول اتصال لتسريع التنقل بين الصفحات.
    private const string ConfigurePerConnectionSql = """
        PRAGMA foreign_keys = ON;
        PRAGMA busy_timeout = 5000;
        """;

    private const string ConfigureFirstConnectionSql = """
        PRAGMA foreign_keys = ON;
        PRAGMA busy_timeout = 5000;
        PRAGMA journal_mode = WAL;
        """;

    // علم يضمن تنفيذ PRAGMA journal_mode = WAL مرة واحدة فقط في الجلسة.
    private int _walConfigured;

    /// <summary>
    /// يهيئ كلاس الربط بمسار ملف قاعدة البيانات المحلية.
    /// </summary>
    /// <param name="databasePath">المسار الكامل لملف قاعدة البيانات على الجهاز.</param>
    public SqliteConnectionFactory(string databasePath)
    {
        // نتحقق أن مسار قاعدة البيانات غير فارغ قبل بناء نص الاتصال.
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            // نرفع استثناءً واضحًا إذا مرّر المستدعي مسارًا فارغًا.
            throw new ArgumentException("مسار قاعدة البيانات مطلوب.", nameof(databasePath));
        }

        // ننشئ كائنًا جاهزًا من مكتبة Microsoft.Data.Sqlite لبناء نص الاتصال بطريقة آمنة.
        var builder = new SqliteConnectionStringBuilder();

        // DataSource خاصية جاهزة داخل SqliteConnectionStringBuilder نضع فيها مسار ملف قاعدة البيانات.
        builder.DataSource = databasePath;

        // نحدد وضع الفتح ليقرأ ويكتب وينشئ ملف القاعدة تلقائيًا عند أول تشغيل للتطبيق على الجوال.
        builder.Mode = SqliteOpenMode.ReadWriteCreate;

        // نحول إعدادات الـ builder إلى نص اتصال SQLite جاهز (مثل: Data Source=path) ونحفظه.
        _connectionString = builder.ToString();
    }

    /// <summary>
    /// ينشئ اتصالًا جديدًا بقاعدة البيانات ويفتحه ثم يفعّل قيود المفاتيح الأجنبية.
    /// </summary>
    /// <returns>اتصال SQLite مفتوح وجاهز لتنفيذ الاستعلامات.</returns>
    public async Task<SqliteConnection> CreateOpenConnectionAsync()
    {
        // ننشئ كائن الاتصال باستخدام نص الاتصال المحفوظ.
        var connection = new SqliteConnection(_connectionString);

        // نفتح الاتصال بشكل غير متزامن حتى لا تتجمد واجهة التطبيق.
        await connection.OpenAsync();

        // نطبّق إعدادات الأمان والأداء المناسبة للجوالات على هذا الاتصال.
        await ConfigureConnectionAsync(connection);

        // نرجع الاتصال المفتوح للـ Repository ليستخدمه.
        return connection;
    }

    /// <summary>
    /// يطبّق إعدادات SQLite المناسبة لتطبيقات الجوال (العلاقات ومهلة الانتظار، ووضع WAL في أول اتصال فقط).
    /// </summary>
    /// <param name="connection">اتصال SQLite المفتوح حاليًا.</param>
    private async Task ConfigureConnectionAsync(SqliteConnection connection)
    {
        bool isFirstConnection = Interlocked.Exchange(ref _walConfigured, 1) == 0;

        // ننشئ أمرًا لتنفيذ جمل PRAGMA على الاتصال الحالي.
        await using var command = connection.CreateCommand();
        command.CommandText = isFirstConnection ? ConfigureFirstConnectionSql : ConfigurePerConnectionSql;

        // ننفّذ الأوامر بشكل غير متزامن.
        await command.ExecuteNonQueryAsync();
    }
}
