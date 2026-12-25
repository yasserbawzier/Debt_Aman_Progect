using System.IO.Compression;
using DebtAman.Data.Models;
using DebtAman.Logic.Models;
using DebtAman.Logic.Services;
using Xunit;

namespace DebtAman.Tests;

/// <summary>
/// اختبارات سلامة النسخ الاحتياطي المحلي واستيراد قاعدة البيانات وحماية البيانات الحية من الملفات التالفة.
/// </summary>
public class BackupAndImportTests
{
    [Fact]
    public async Task CreateLocalBackup_ProducesValidRestorableDatabase_AndRejectsCorruptImport()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();

        await scope.StoreService.RegisterStoreAsync("بقالة الخير", "736664065", "1111");
        await scope.CustomerService.AddAsync(new Customer
        {
            Name = "ياسر صالح",
            Phone = "774567890",
            CreditLimit = 120000m
        });

        string backupPath = Path.Combine(scope.TempDirectory, "verified_backup.db");
        await scope.StoreService.CreateLocalBackupAsync(backupPath);
        Assert.True(File.Exists(backupPath));
        Assert.True(new FileInfo(backupPath).Length > 0);

        // محاولة استيراد ملف تالف يجب أن تُرفض دون المساس بقاعدة البيانات الحية.
        string corruptFile = Path.Combine(scope.TempDirectory, "corrupt.db");
        await File.WriteAllTextAsync(corruptFile, "NOT A VALID SQLITE FILE");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            scope.StoreService.ImportDatabaseAsync(corruptFile, scope.TempDirectory));

        // نتأكد أن المتجر والعميل الحقيقيين ما زالا سليمين 100%.
        Store? liveStore = await scope.StoreService.GetStoreAsync();
        Assert.NotNull(liveStore);
        Assert.Equal("بقالة الخير", liveStore.StoreName);
        Assert.Equal(1, await scope.CustomerService.GetActiveCountAsync());

        // نضغط النسخة السليمة كـ ZIP ونختبر استيرادها في قاعدة بيانات جديدة فارغة.
        string zipPath = Path.Combine(scope.TempDirectory, "backup.zip");
        using (ZipArchive archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            archive.CreateEntryFromFile(backupPath, "debt_aman.db");
        }

        await using TestDatabaseScope secondScope = await TestDatabaseScope.CreateAsync();
        Store importedStore = await secondScope.StoreService.ImportDatabaseAsync(zipPath, secondScope.TempDirectory);

        Assert.Equal("بقالة الخير", importedStore.StoreName);
        Assert.Equal(1, await secondScope.CustomerService.GetActiveCountAsync());
    }

    [Fact]
    public async Task BusinessDataFingerprint_IgnoresSubscriptionCheckDate_AndDetectsRealChanges()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();
        await scope.StoreService.RegisterStoreAsync("بقالة الخير", "736664065", "1111");

        string initialFingerprint = await scope.StoreService.GetBusinessDataFingerprintAsync();
        Assert.False(string.IsNullOrWhiteSpace(initialFingerprint));

        // تحديث سجل فحص الاشتراك وحده لا يجب أن يغيّر البصمة.
        await scope.SubscriptionRepository.AddAsync(new Subscription
        {
            Id = Guid.NewGuid().ToString(),
            PlanType = "Trial",
            StartDate = "2026-12-01",
            EndDate = "2026-12-31",
            IsActive = true,
            LastCheckDate = "2026-12-16"
        });
        string afterSubFingerprint = await scope.StoreService.GetBusinessDataFingerprintAsync();
        Assert.Equal(initialFingerprint, afterSubFingerprint);

        // إضافة عميل وفاتورة يجب أن تغيّر البصمة فورًا.
        Customer customer = await scope.CustomerService.AddAsync(new Customer
        {
            Name = "خالد علي",
            Phone = "771234567",
            CreditLimit = 50000m
        });
        string afterCustomerFingerprint = await scope.StoreService.GetBusinessDataFingerprintAsync();
        Assert.NotEqual(initialFingerprint, afterCustomerFingerprint);

        await scope.InvoiceService.AddQuickAsync(new Invoice
        {
            CustomerId = customer.Id,
            Total = 4500m
        });
        string afterInvoiceFingerprint = await scope.StoreService.GetBusinessDataFingerprintAsync();
        Assert.NotEqual(afterCustomerFingerprint, afterInvoiceFingerprint);

        // إذا تطابقت البصمة المحفوظة مع الحالية، يجب أن يتخطى TryAutoBackupIfDueAsync الرفع حتى في يوم جديد.
        using var httpClient = new HttpClient();
        var syncService = new CloudSyncService(
            new CloudSyncOptions { WebAppUrl = "https://invalid.local.test" },
            scope.StoreService,
            scope.SubscriptionRepository,
            httpClient);

        BackupUploadResult? skippedResult = await syncService.TryAutoBackupIfDueAsync(
            scope.TempDirectory,
            lastCloudBackupDay: "2020-01-01",
            lastCloudBackupFingerprint: afterInvoiceFingerprint);

        Assert.Null(skippedResult);
    }
}
