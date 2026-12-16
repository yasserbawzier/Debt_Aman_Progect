using System.Globalization;
using DebtAman.Data.Models;
using DebtAman.Logic.Models;
using DebtAman.Logic.Services;
using Xunit;

namespace DebtAman.Tests;

/// <summary>
/// اختبارات قواعد الاشتراك: تساوي تاريخ البدء والانتهاء، خطة مدى الحياة، إيقاف الاشتراك، والتقويم الهجري (ar-SA).
/// </summary>
public class SubscriptionTests
{
    [Fact]
    public async Task StartDateEqualsEndDate_BlocksOfflineLoginAndMarksSummaryExpired()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();
        await scope.StoreService.RegisterStoreAsync("متجر الاختبار", "736664065", "1111");

        string today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await scope.SubscriptionRepository.AddAsync(new Subscription
        {
            Id = Guid.NewGuid().ToString(),
            PlanType = "Trial",
            StartDate = today,
            EndDate = today,
            IsActive = true,
            LastCheckDate = today
        });

        using var httpClient = new HttpClient();
        var syncService = new CloudSyncService(
            new CloudSyncOptions { WebAppUrl = string.Empty },
            scope.StoreService,
            scope.SubscriptionRepository,
            httpClient);

        SubscriptionSummary? summary = await syncService.GetCurrentSubscriptionSummaryAsync();
        Assert.NotNull(summary);
        Assert.True(summary.IsExpired);
        Assert.Equal("منتهي", summary.StatusBadgeText);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            syncService.LoginWithSubscriptionCheckAsync("736664065", "1111", "device-1"));
    }

    [Fact]
    public async Task LifetimePlan_AllowsLoginEvenWithoutEndDate()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();
        await scope.StoreService.RegisterStoreAsync("متجر دائم", "736664065", "1111");

        string today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await scope.SubscriptionRepository.AddAsync(new Subscription
        {
            Id = Guid.NewGuid().ToString(),
            PlanType = "Lifetime",
            StartDate = today,
            EndDate = string.Empty,
            IsActive = true,
            LastCheckDate = today
        });

        using var httpClient = new HttpClient();
        var syncService = new CloudSyncService(
            new CloudSyncOptions { WebAppUrl = string.Empty },
            scope.StoreService,
            scope.SubscriptionRepository,
            httpClient);

        SubscriptionCheckResult result = await syncService.LoginWithSubscriptionCheckAsync("736664065", "1111", "device-1");
        Assert.True(result.IsAllowed);

        SubscriptionSummary? summary = await syncService.GetCurrentSubscriptionSummaryAsync();
        Assert.NotNull(summary);
        Assert.True(summary.IsLifetime);
    }

    [Fact]
    public async Task AddingSuspendedSubscription_DeactivatesPreviousActiveRow()
    {
        await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();
        string today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        await scope.SubscriptionRepository.AddAsync(new Subscription
        {
            Id = Guid.NewGuid().ToString(),
            PlanType = "Monthly",
            StartDate = today,
            EndDate = DateTime.Today.AddDays(30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            IsActive = true,
            LastCheckDate = today
        });

        await scope.SubscriptionRepository.AddAsync(new Subscription
        {
            Id = Guid.NewGuid().ToString(),
            PlanType = "Suspended",
            StartDate = today,
            EndDate = today,
            IsActive = false,
            LastCheckDate = today
        });

        // لا يجب أن يعود أي اشتراك نشط بعد حفظ اشتراك موقوف.
        Subscription? active = await scope.SubscriptionRepository.GetActiveAsync();
        Assert.Null(active);
    }

    [Fact]
    public async Task ArabicSaudiHijriCulture_DoesNotCorruptSubscriptionDates()
    {
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        CultureInfo previousUiCulture = CultureInfo.CurrentUICulture;

        try
        {
            var saudiCulture = new CultureInfo("ar-SA");
            CultureInfo.CurrentCulture = saudiCulture;
            CultureInfo.CurrentUICulture = saudiCulture;

            await using TestDatabaseScope scope = await TestDatabaseScope.CreateAsync();
            await scope.StoreService.RegisterStoreAsync("بقالة التقويم", "736664065", "1111");

            using var httpClient = new HttpClient();
            var syncService = new CloudSyncService(
                new CloudSyncOptions { WebAppUrl = string.Empty },
                scope.StoreService,
                scope.SubscriptionRepository,
                httpClient);

            SubscriptionCheckResult result = await syncService.LoginWithSubscriptionCheckAsync("736664065", "1111", "device-sa");
            Assert.True(result.IsAllowed);

            // يجب أن يبدأ التاريخ بالسنة الميلادية (20..) وليس بالهجري (14..).
            Assert.StartsWith("20", result.StartDate, StringComparison.Ordinal);
            Assert.StartsWith("20", result.EndDate, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }
}
