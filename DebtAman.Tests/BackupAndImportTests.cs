using System.IO.Compression;
using DebtAman.Data.Models;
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
}
