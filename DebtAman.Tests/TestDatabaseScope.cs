using DebtAman.Data.Database;
using DebtAman.Data.Repositories;
using DebtAman.Logic.Services;
using Microsoft.Data.Sqlite;

namespace DebtAman.Tests;

/// <summary>
/// بيئة اختبار معزولة تنشئ قاعدة بيانات SQLite مؤقتة لكل اختبار وتحذفها تلقائيًا عند الانتهاء.
/// </summary>
public sealed class TestDatabaseScope : IAsyncDisposable
{
    public string TempDirectory { get; }
    public string DatabasePath { get; }
    public SqliteConnectionFactory ConnectionFactory { get; }
    public DatabaseInitializer DatabaseInitializer { get; }
    public CustomerRepository CustomerRepository { get; }
    public InvoiceRepository InvoiceRepository { get; }
    public PaymentBondRepository PaymentBondRepository { get; }
    public TransactionRepository TransactionRepository { get; }
    public StoreRepository StoreRepository { get; }
    public SubscriptionRepository SubscriptionRepository { get; }
    public CustomerService CustomerService { get; }
    public InvoiceService InvoiceService { get; }
    public PaymentBondService PaymentBondService { get; }
    public TransactionService TransactionService { get; }
    public StoreService StoreService { get; }

    private TestDatabaseScope()
    {
        TempDirectory = Path.Combine(Path.GetTempPath(), $"DebtAmanTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(TempDirectory);
        DatabasePath = Path.Combine(TempDirectory, "test_debt_aman.db");

        ConnectionFactory = new SqliteConnectionFactory(DatabasePath);
        DatabaseInitializer = new DatabaseInitializer(ConnectionFactory);
        CustomerRepository = new CustomerRepository(ConnectionFactory);
        InvoiceRepository = new InvoiceRepository(ConnectionFactory);
        PaymentBondRepository = new PaymentBondRepository(ConnectionFactory);
        TransactionRepository = new TransactionRepository(ConnectionFactory);
        StoreRepository = new StoreRepository(ConnectionFactory);
        SubscriptionRepository = new SubscriptionRepository(ConnectionFactory);

        CustomerService = new CustomerService(CustomerRepository);
        InvoiceService = new InvoiceService(InvoiceRepository);
        PaymentBondService = new PaymentBondService(PaymentBondRepository);
        TransactionService = new TransactionService(TransactionRepository);
        StoreService = new StoreService(StoreRepository, ConnectionFactory, DatabaseInitializer);
    }

    /// <summary>
    /// ينشئ بيئة اختبار جاهزة ومهيّأة بجميع جداول SQLite.
    /// </summary>
    public static async Task<TestDatabaseScope> CreateAsync()
    {
        var scope = new TestDatabaseScope();
        await scope.DatabaseInitializer.InitializeAsync();
        return scope;
    }

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(TempDirectory))
            {
                Directory.Delete(TempDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // نترك مجلد temp للنظام إذا كان ملف WAL ما زال يُحرَّر.
        }

        return ValueTask.CompletedTask;
    }
}
