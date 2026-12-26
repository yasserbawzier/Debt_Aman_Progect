using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using AndroidX.AppCompat.App;
using AndroidX.Core.View;
using Debt_Aman_Project.Helpers;

namespace Debt_Aman_Project
{
    [Activity(
        Theme = "@style/Maui.SplashTheme",
        MainLauncher = true,
        LaunchMode = LaunchMode.SingleTop,
        ScreenOrientation = ScreenOrientation.Portrait,
        WindowSoftInputMode = SoftInput.AdjustResize,
        ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            // نعطّل الوضع الليلي التلقائي لنظام أندرويد لثبات ألوان البطاقات وحقول الإدخال.
            AppCompatDelegate.DefaultNightMode = AppCompatDelegate.ModeNightNo;

            base.OnCreate(savedInstanceState);

            // نضبط شريط الحالة العلوي (الشبكة والبطارية والساعة) بلون أبيض فاتح متناسق مع التطبيق وأيقونات داكنة واضحة.
            if (Window is not null)
            {
                // نسمح بتقليص ارتفاع النافذة عند فتح الكيبورد ليبقى التمرير داخل الكنترولات سلسًا.
                Window.SetSoftInputMode(Android.Views.SoftInput.AdjustResize);

#pragma warning disable CA1422
                Window.SetStatusBarColor(Android.Graphics.Color.ParseColor("#FAF9FC"));
#pragma warning restore CA1422

                WindowInsetsControllerCompat? controller = WindowCompat.GetInsetsController(Window, Window.DecorView);
                if (controller is not null)
                {
                    controller.AppearanceLightStatusBars = true;
                }
            }
        }

        /// <summary>
        /// يمرّر نتيجة اختيار المجلد من نظام أندرويد (ACTION_OPEN_DOCUMENT_TREE) إلى أداة حفظ ملفات PDF.
        /// </summary>
        protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
        {
            base.OnActivityResult(requestCode, resultCode, data);
            PlatformPdfExporter.HandleAndroidFolderPickerResult(requestCode, resultCode, data);
            PlatformContactPicker.HandleAndroidContactPickerResult(requestCode, resultCode, data);
        }
    }
}
