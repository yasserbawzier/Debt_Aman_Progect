using Debt_Aman_Project.Helpers;
using Debt_Aman_Project.Pages;
using DebtAman.Data.Database;
using DebtAman.Data.Repositories;
using DebtAman.Logic.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Handlers;

namespace Debt_Aman_Project;

/// <summary>
/// نقطة انطلاق تطبيق أمان الديون المسؤولة عن تهيئة التطبيق وربط الطبقات (Dependency Injection).
/// </summary>
public static class MauiProgram
{
    // اسم ملف قاعدة البيانات المحلية المحفوظ داخل مجلد بيانات التطبيق على الجوال.
    private const string DatabaseFileName = "debt_aman.db";

    /// <summary>
    /// يبني كائن تطبيق MAUI ويسجّل خدمات طبقتي البيانات والمنطق.
    /// </summary>
    /// <returns>كائن MauiApp الجاهز للتشغيل.</returns>
    public static MauiApp CreateMauiApp()
    {
        // ننشئ مُهيّئ تطبيق MAUI القياسي.
        var builder = MauiApp.CreateBuilder();

        // نربط التطبيق بكلاس App ونضبط الخطوط المعتمدة للتطبيق (العربية، الأرقام، والأيقونات).
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("Cairo-Regular.ttf", "CairoRegular");
                fonts.AddFont("Cairo-SemiBold.ttf", "CairoSemiBold");
                fonts.AddFont("Cairo-Bold.ttf", "CairoBold");
                fonts.AddFont("Cairo-ExtraBold.ttf", "CairoExtraBold");
                fonts.AddFont("IBMPlexMono-Medium.ttf", "IBMPlexMono");
                fonts.AddFont("MaterialSymbolsOutlined.ttf", "MaterialSymbolsOutlined");
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        // نسجّل خدمات طبقتي البيانات والمنطق ليتم حقنها تلقائيًا عند الحاجة.
        RegisterApplicationServices(builder.Services);

        // نزيل الخط السفلي والحدود الافتراضية من حقول الإدخال (Entry و DatePicker) لتظهر نظيفة داخل الإطارات.
        ConfigureBorderlessEntry();
        ConfigureAmountEntryKeyboard();
        ConfigureBorderlessDatePicker();

#if DEBUG
        // نفعّل سجلات التصحيح في وضع التطوير فقط.
        builder.Logging.AddDebug();
#endif

        // نبني التطبيق النهائي ونرجعه.
        return builder.Build();
    }

    /// <summary>
    /// يسجّل واجهات وكلاسات طبقتي البيانات والمنطق في حاوية الاعتماديات (DI).
    /// </summary>
    /// <param name="services">مجموعة الخدمات الخاصة بالتطبيق.</param>
    private static void RegisterApplicationServices(IServiceCollection services)
    {
        // نجهّز المسار الآمن لملف قاعدة البيانات داخل مجلد التطبيق الخاص على الجوال.
        string databasePath = Path.Combine(FileSystem.AppDataDirectory, DatabaseFileName);

        // نسجّل مصنع الاتصالات ومُهيّئ الجداول في طبقة البيانات.
        services.AddSingleton(_ => new SqliteConnectionFactory(databasePath));
        services.AddSingleton<DatabaseInitializer>();

        // نسجّل مستودعات البيانات (Repositories).
        services.AddSingleton<CustomerRepository>();
        services.AddSingleton<InvoiceRepository>();
        services.AddSingleton<PaymentBondRepository>();
        services.AddSingleton<TransactionRepository>();
        services.AddSingleton<StoreRepository>();
        services.AddSingleton<SubscriptionRepository>();

        // نسجّل إعدادات وعميل HTTP المشترك (باستخدام المعالج الأصلي لكل منصة لضمان استقرار الاتصال على أندرويد).
        services.AddSingleton(_ => CloudSyncConfig.CreateOptions());
        services.AddSingleton(_ => new HttpClient { Timeout = Timeout.InfiniteTimeSpan });

        // نسجّل خدمات المنطق (Services) التي تتعامل معها الواجهة فقط.
        services.AddSingleton<AppStartupService>();
        services.AddSingleton<CustomerService>();
        services.AddSingleton<InvoiceService>();
        services.AddSingleton<PaymentBondService>();
        services.AddSingleton<TransactionService>();
        services.AddSingleton<StoreService>();
        services.AddSingleton<CloudSyncService>();
        services.AddSingleton<MessageTemplateService>();
        services.AddSingleton<StatementPdfService>();
        services.AddSingleton<AllDebtsReportPdfService>();

        // نسجّل الصفحات ليتم حقن خدمات طبقة المنطق فيها تلقائيًا عبر الـ Constructor.
        services.AddTransient<LoginPage>();
        services.AddTransient<RegisterPage>();
        services.AddTransient<ClientsPage>();
        services.AddTransient<TransactionsPage>();
        services.AddTransient<CustomerStatementPage>();
        services.AddTransient<SettingsPage>();
    }

    /// <summary>
    /// يزيل الخط السفلي والحدود الافتراضية لحقل Entry على أندرويد وiOS وويندوز.
    /// </summary>
    private static void ConfigureBorderlessEntry()
    {
        // نعدّل مظهر Entry الأصلي لكل منصة حتى يعتمد فقط على إطار Border المصمم في XAML.
        EntryHandler.Mapper.AppendToMapping("BorderlessEntry", (handler, view) =>
        {
#if ANDROID
            // على أندرويد: نزيل الخلفية التي ترسم الخط السفلي ونصفّر الهوامش الداخلية لمنع انزياح النص.
            handler.PlatformView.Background = null;
            handler.PlatformView.SetBackgroundColor(Android.Graphics.Color.Transparent);
            handler.PlatformView.SetPadding(0, 0, 0, 0);
#elif IOS || MACCATALYST
            // على iOS: نزيل الإطار الافتراضي لحقل النص.
            handler.PlatformView.BorderStyle = UIKit.UITextBorderStyle.None;
#elif WINDOWS
            // على ويندوز: نزيل الحدود والخط الأزرق السفلي في كل الحالات (العادي وعند الضغط والتمرير).
            var transparentBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            var zeroThickness = new Microsoft.UI.Xaml.Thickness(0);
            handler.PlatformView.BorderThickness = zeroThickness;
            handler.PlatformView.Background = transparentBrush;
            handler.PlatformView.FocusVisualPrimaryThickness = zeroThickness;
            handler.PlatformView.FocusVisualSecondaryThickness = zeroThickness;
            handler.PlatformView.Resources["TextControlBorderThemeThickness"] = zeroThickness;
            handler.PlatformView.Resources["TextControlBorderThemeThicknessFocused"] = zeroThickness;
            handler.PlatformView.Resources["TextControlBorderBrush"] = transparentBrush;
            handler.PlatformView.Resources["TextControlBorderBrushPointerOver"] = transparentBrush;
            handler.PlatformView.Resources["TextControlBorderBrushFocused"] = transparentBrush;
            handler.PlatformView.Resources["TextControlBackground"] = transparentBrush;
            handler.PlatformView.Resources["TextControlBackgroundPointerOver"] = transparentBrush;
            handler.PlatformView.Resources["TextControlBackgroundFocused"] = transparentBrush;
#endif
        });
    }

    /// <summary>
    /// يضبط لوحة المفاتيح الرقمية لحقول المبالغ فقط على أندرويد حتى تقبل فاصلة الآلاف (,) بدون إغلاق التطبيق.
    /// </summary>
    private static void ConfigureAmountEntryKeyboard()
    {
        EntryHandler.Mapper.AppendToMapping(nameof(IEntry.Keyboard), (handler, view) =>
        {
#if ANDROID
            if (view is Entry entry && EntryDigitFormattingHelper.IsAmountEntry(entry))
            {
                EntryDigitFormattingHelper.ApplyAndroidAmountKeyListener(handler.PlatformView);
            }
#endif
        });
    }

    /// <summary>
    /// يزيل الحدود والخط السفلي الافتراضي لعنصر DatePicker على أندرويد وiOS وويندوز
    /// حتى يظهر نظيفًا داخل بطاقات التاريخ المصممة في XAML.
    /// </summary>
    private static void ConfigureBorderlessDatePicker()
    {
        DatePickerHandler.Mapper.AppendToMapping("BorderlessDatePicker", (handler, view) =>
        {
#if ANDROID
            handler.PlatformView.Background = null;
            handler.PlatformView.SetBackgroundColor(Android.Graphics.Color.Transparent);
            handler.PlatformView.SetPadding(0, 0, 0, 0);
            handler.PlatformView.SetMinWidth(0);
            handler.PlatformView.SetMinimumWidth(0);
            handler.PlatformView.SetIncludeFontPadding(false);
            handler.PlatformView.Gravity = Android.Views.GravityFlags.Center;
#elif IOS || MACCATALYST
            handler.PlatformView.BackgroundColor = UIKit.UIColor.Clear;
#elif WINDOWS
            var transparentBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            var zeroThickness = new Microsoft.UI.Xaml.Thickness(0);
            handler.PlatformView.BorderThickness = zeroThickness;
            handler.PlatformView.Background = transparentBrush;
            handler.PlatformView.FocusVisualPrimaryThickness = zeroThickness;
            handler.PlatformView.FocusVisualSecondaryThickness = zeroThickness;
            handler.PlatformView.Resources["CalendarDatePickerBorderBrush"] = transparentBrush;
            handler.PlatformView.Resources["CalendarDatePickerBorderBrushPointerOver"] = transparentBrush;
            handler.PlatformView.Resources["CalendarDatePickerBorderBrushPressed"] = transparentBrush;
            handler.PlatformView.Resources["CalendarDatePickerBackground"] = transparentBrush;
            handler.PlatformView.Resources["CalendarDatePickerBackgroundPointerOver"] = transparentBrush;
            handler.PlatformView.Resources["CalendarDatePickerBackgroundPressed"] = transparentBrush;
#endif
        });
    }
}
