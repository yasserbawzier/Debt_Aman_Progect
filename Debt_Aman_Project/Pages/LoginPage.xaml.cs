using System.Diagnostics;
using Debt_Aman_Project.Controls;
using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Services;

namespace Debt_Aman_Project.Pages;

/// <summary>
/// شاشة تسجيل الدخول إلى حساب متجر حالي؛ تعرض اسم ورقم المتجر تلقائيًا إذا كان محفوظًا في القاعدة وتكتفي بطلب الرمز.
/// </summary>
public partial class LoginPage : ContentPage
{
    /// <summary>
    /// يسمح ببقاء المستخدم في شاشة الدخول حتى لو كانت القاعدة فارغة عندما ينتقل إليها يدويًا من شاشة التسجيل.
    /// </summary>
    public static bool AllowEmptyStoreViewOnce { get; set; }

    // خدمة المتجر في طبقة المنطق لجلب بيانات المتجر المحفوظ محليًا.
    private readonly StoreService _storeService;

    // خدمة المزامنة السحابية للتحقق من كلمة المرور وفحص الاشتراك (أونلاين أو أوفلاين).
    private readonly CloudSyncService _cloudSyncService;

    // خدمة بدء التشغيل لضمان جاهزية جداول قاعدة البيانات عند فتح التطبيق.
    private readonly AppStartupService _appStartupService;

    // مهلة قصيرة بالملي ثانية لوضع المؤشر تلقائيًا في حقل كلمة المرور بعد رسم الصفحة.
    private const int PasswordFocusDelayMs = 150;

    // مهلة قصيرة بالملي ثانية قبل التحويل التلقائي لصفحة التسجيل حتى يكتمل تحميل إطار Shell على ويندوز.
    private const int InitialRedirectDelayMs = 80;

    // شفافية الزر أثناء التحقق لإعطاء إشعار بصري بالانتظار.
    private const double BusyButtonOpacity = 0.65;

    // علم يمنع تكرار استدعاء الدخول عند الضغط السريع المتتالي.
    private bool _isSubmitting;

    /// <summary>
    /// يهيئ شاشة تسجيل الدخول ويحمّل الأيقونات الرسومية.
    /// </summary>
    public LoginPage(
        StoreService storeService,
        CloudSyncService cloudSyncService,
        AppStartupService appStartupService)
    {
        // نبني عناصر XAML الخاصة بالشاشة.
        InitializeComponent();

        // نحفظ مراجع خدمات طبقة المنطق المحقونة.
        _storeService = storeService;
        _cloudSyncService = cloudSyncService;
        _appStartupService = appStartupService;

        // نربط الأيقونات المتجهة بعناصر الواجهة.
        InitializeIcons();
        PageKeyboardScrollHelper.Attach(this, PageScrollView);
    }

    /// <summary>
    /// يُستدعى عند فتح الشاشة لفحص وجود متجر مسجل وتحديث شكل البطاقة أو التوجيه للتسجيل الجديد.
    /// </summary>
    protected override async void OnAppearing()
    {
        // نستدعي السلوك الافتراضي لظهور الشاشة.
        base.OnAppearing();

        // نفرّغ حقل كلمة المرور دائمًا عند فتح شاشة الدخول أو بعد تسجيل الخروج.
        PasswordEntry.Text = string.Empty;

        await LoadStoreStateOrRedirectAsync();
    }

    /// <summary>
    /// يفحص جدول المتجر؛ إذا وجد متجرًا يعرض اسمه ورقمه ويخفي حقل الرقم، وإذا كانت القاعدة فارغة يوجّه للتسجيل الجديد.
    /// </summary>
    private async Task LoadStoreStateOrRedirectAsync()
    {
        try
        {
            // نضمن إنشاء جداول SQLite أولاً قبل قراءة جدول Stores.
            await _appStartupService.InitializeAppAsync();
            Store? registeredStore = await _storeService.GetStoreAsync();

            if (registeredStore is null)
            {
                await HandleEmptyStoreStateAsync();
                return;
            }

            // نعرض بطاقة اسم ورقم المتجر المسجل ونخفي خانة إدخال رقم المتجر.
            ApplyRegisteredStoreMode(registeredStore);
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر قراءة بيانات المتجر المحلية.", "حسناً");
        }
    }

    /// <summary>
    /// يعالج حالة عدم وجود متجر مسجل في القاعدة (تحويل تلقائي للتسجيل في أول تشغيل، أو إظهار خانة الرقم عند الطلب اليدوي).
    /// </summary>
    private Task HandleEmptyStoreStateAsync()
    {
        // إذا فتح التطبيق لأول مرة والقاعدة فارغة نؤجّل التحويل بضع ملي ثانية حتى يكتمل رسم Shell على ويندوز.
        if (!AllowEmptyStoreViewOnce)
        {
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(InitialRedirectDelayMs), async () =>
            {
                try
                {
                    if (Shell.Current is not null)
                    {
                        await Shell.Current.GoToAsync("//RegisterPage");
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"فشل التحويل التلقائي لصفحة التسجيل: {ex.Message}");
                }
            });

            return Task.CompletedTask;
        }

        // إذا جاء المستخدم يدويًا بالضغط على «تسجيل الدخول بحساب موجود» نظهر خانة رقم المتجر ونستهلك العلم.
        AllowEmptyStoreViewOnce = false;
        RegisteredStoreCard.IsVisible = false;
        StorePhoneSection.IsVisible = true;
        return Task.CompletedTask;
    }

    /// <summary>
    /// يفعّل وضع المتجر المحفوظ محليًا: يعرض اسم المتجر فقط (دون كشف رقمه)، يخفي خانة رقم المتجر، ويضع المؤشر على الرمز.
    /// </summary>
    private void ApplyRegisteredStoreMode(Store store)
    {
        // نعرض اسم المتجر فقط في البطاقة العلوية ونخفي خانة إدخال الرقم لحماية رقم الاستعادة.
        RegisteredStoreNameLabel.Text = store.StoreName;
        RegisteredStoreCard.IsVisible = true;
        StorePhoneSection.IsVisible = false;

        // نضع المؤشر مباشرة في حقل كلمة المرور لتسريع فتح التطبيق.
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(PasswordFocusDelayMs), () => PasswordEntry.Focus());
    }

    /// <summary>
    /// يحمّل مسارات الأيقونات المتجهة من قاموس Icons.xaml.
    /// </summary>
    private void InitializeIcons()
    {
        // نربط كل عنصر Path بالأيقونة المناسبة له.
        RegisteredStoreIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Storefront");
        PhoneIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Call");
        LockIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Lock");
        EyeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Visibility");
        LoginButtonIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Login");
        ImportDbIconPath.Data = IconGeometryHelper.GetGeometry("Icon_NoteAdd");
    }

    /// <summary>
    /// ينقّي حقل رقم المتجر ليقبل الأرقام فقط مع تحويل الأرقام العربية إلى إنجليزية.
    /// </summary>
    private void OnStorePhoneTextChanged(object? sender, TextChangedEventArgs e)
    {
        // نتجاوز المعالجة إذا أُفرغ الحقل.
        if (string.IsNullOrEmpty(e.NewTextValue))
        {
            return;
        }

        string normalized = DigitNormalizer.NormalizeToEnglishDigits(e.NewTextValue);
        string digitsOnly = new string(normalized.Where(char.IsDigit).ToArray());

        if (StorePhoneEntry.Text != digitsOnly)
        {
            EntryDigitFormattingHelper.DeferSanitizedTextUpdate(StorePhoneEntry, digitsOnly);
        }
    }

    /// <summary>
    /// ينقل المؤشر إلى كلمة المرور عند ضغط Enter في خانة رقم المتجر.
    /// </summary>
    private void OnStorePhoneCompleted(object? sender, EventArgs e)
    {
        // ننقل التركيز لحقل كلمة المرور.
        PasswordEntry.Focus();
    }

    /// <summary>
    /// ينفّذ تسجيل الدخول فور ضغط Enter في خانة كلمة المرور.
    /// </summary>
    private async void OnPasswordCompleted(object? sender, EventArgs e)
    {
        // نستدعي دالة التحقق والدخول.
        await SubmitLoginAsync();
    }

    /// <summary>
    /// يبدّل إظهار أو إخفاء كلمة المرور ويحدّث أيقونة العين.
    /// </summary>
    private void OnTogglePasswordVisibilityTapped(object? sender, TappedEventArgs e)
    {
        // نعكس حالة الإخفاء ونحدّث الأيقونة.
        PasswordEntry.IsPassword = !PasswordEntry.IsPassword;
        string iconKey = PasswordEntry.IsPassword ? "Icon_Visibility" : "Icon_VisibilityOff";
        EyeIconPath.Data = IconGeometryHelper.GetGeometry(iconKey);

        // نعيد حقل الرمز للتركيز بعد ضغط العين حتى يبقى المؤشر والكيبورد فوقها ظاهرين.
        Dispatcher.Dispatch(() => PasswordEntry.Focus());
    }

    /// <summary>
    /// يُستدعى عند الضغط على زر تسجيل الدخول.
    /// </summary>
    private async void OnLoginTapped(object? sender, TappedEventArgs e)
    {
        // نستدعي دالة التحقق والدخول.
        await SubmitLoginAsync();
    }

    /// <summary>
    /// يتحقق من بيانات الدخول عبر طبقة المنطق وينقل التاجر لشاشة العملاء عند النجاح.
    /// </summary>
    private async Task SubmitLoginAsync()
    {
        // نمنع تكرار الطلب أثناء المعالجة.
        if (_isSubmitting)
        {
            return;
        }

        _isSubmitting = true;
        LoginButton.Opacity = BusyButtonOpacity;
        try
        {
            // نمرّر رقم المتجر فقط إذا كانت خانته ظاهرة، ونتحقق من الرمز والاشتراك (أونلاين أو أوفلاين).
            string? enteredPhone = StorePhoneSection.IsVisible ? StorePhoneEntry.Text : null;
            await _cloudSyncService.LoginWithSubscriptionCheckAsync(
                enteredPhone,
                PasswordEntry.Text ?? string.Empty,
                DeviceIdHelper.GetOrCreateDeviceId());

            // نفتح الشاشة الرئيسية للتطبيق بعد نجاح التحقق.
            await Shell.Current.GoToAsync("//ClientsPage");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            // نعرض رسالة الخطأ العربية الواضحة للمستخدم.
            await DisplayAlertAsync("تنبيه", ex.Message, "حسناً");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("تنبيه", "تعذّر تسجيل الدخول حاليًا. يرجى المحاولة مرة أخرى.", "حسناً");
        }
        finally
        {
            LoginButton.Opacity = 1;
            _isSubmitting = false;
        }
    }

    /// <summary>
    /// يفتح كنترول استعادة كلمة المرور المنبثق للتحقق من رقم المتجر وتعيين رمز جديد.
    /// </summary>
    private void OnForgotPasswordTapped(object? sender, TappedEventArgs e)
    {
        // نظهر كنترول استعادة كلمة المرور ونمرّر له خدمة المتجر عبر دالة Load.
        ForgotPasswordOverlay.IsVisible = true;
        ForgotPasswordOverlay.Load(_storeService);
    }

    /// <summary>
    /// يُستدعى بعد نجاح اعتماد كلمة المرور الجديدة لإغلاق الكنترول وتنبيه المستخدم.
    /// </summary>
    private async void OnForgotPasswordSucceeded(object? sender, EventArgs e)
    {
        ForgotPasswordOverlay.IsVisible = false;
        PasswordEntry.Text = string.Empty;
        await DisplayAlertAsync("تم بنجاح", "تم اعتماد كلمة المرور الجديدة بنجاح. يمكنك الآن تسجيل الدخول بها.", "حسناً");
        PasswordEntry.Focus();
    }

    /// <summary>
    /// يعترض زر الرجوع في الجوال ليغلق كنترول استعادة كلمة المرور إذا كان مفتوحًا بدل الخروج من التطبيق.
    /// </summary>
    protected override bool OnBackButtonPressed()
    {
        if (ForgotPasswordOverlay.IsVisible)
        {
            ForgotPasswordOverlay.IsVisible = false;
            KeyboardHelper.HideKeyboard();
            return true;
        }

        return base.OnBackButtonPressed();
    }

    /// <summary>
    /// يُستدعى عند إغلاق كنترول استعادة كلمة المرور دون حفظ.
    /// </summary>
    private void OnForgotPasswordCancelled(object? sender, EventArgs e)
    {
        ForgotPasswordOverlay.IsVisible = false;
    }

    /// <summary>
    /// ينقل المستخدم إلى شاشة تسجيل حساب متجر جديد بعد التأكد من عدم وجود عملية جارية.
    /// </summary>
    private async void OnGoToRegisterTapped(object? sender, TappedEventArgs e)
    {
        if (_isSubmitting)
        {
            return;
        }

        // ننتقل إلى مسار شاشة الحساب الجديد بأمان.
        await SafeUiHelper.GoToRouteSafeAsync("//RegisterPage");
    }

    /// <summary>
    /// يتيح للتاجر اختيار ملف نسخة احتياطية (.zip من Drive أو .db محلية) واستيراده بأمان.
    /// </summary>
    private async void OnImportDatabaseTapped(object? sender, TappedEventArgs e)
    {
        if (_isSubmitting)
        {
            return;
        }

        // نقفل الحارس فورًا قبل نافذة التأكيد لمنع فتح نافذتين أو منتقيين للملفات بالضغط المزدوج.
        _isSubmitting = true;
        try
        {
            // إذا كان هناك متجر محفوظ حاليًا نطلب تأكيد الاستبدال قبل فتح اختيار الملفات.
            if (RegisteredStoreCard.IsVisible)
            {
                bool confirmed = await DisplayAlertAsync(
                    "تأكيد الاستيراد",
                    "يوجد حساب متجر محفوظ حاليًا على هذا الجهاز. استيراد قاعدة بيانات جديدة سيستبدل جميع البيانات الحالية. هل تريد المتابعة؟",
                    "نعم، استورد",
                    "إلغاء");

                if (!confirmed)
                {
                    return;
                }
            }

            await PickAndImportDatabaseAsync();
        }
        finally
        {
            _isSubmitting = false;
        }
    }

    /// <summary>
    /// يفتح منتقي الملفات وينسخ الملف المختار لمجلد مؤقت ثم يمرّره لطبقة المنطق للتحقق والاستيراد.
    /// </summary>
    private async Task PickAndImportDatabaseAsync()
    {
        string? tempPickedPath = null;
        try
        {
            FileResult? fileResult = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "اختر ملف قاعدة البيانات (.zip أو .db)"
            });

            if (fileResult is null)
            {
                return;
            }

            // ننسخ محتوى الملف المختار عبر Stream باسم مؤقت آمن (وطبقة المنطق تفحص نوع الملف من محتواه الفعلي لا من اسمه).
            tempPickedPath = Path.Combine(FileSystem.CacheDirectory, $"picked_{Guid.NewGuid():N}.tmp");

            await using (Stream sourceStream = await fileResult.OpenReadAsync())
            await using (FileStream destinationStream = File.Create(tempPickedPath))
            {
                await sourceStream.CopyToAsync(destinationStream);
            }

            // نستدعي طبقة المنطق لفك الضغط والتحقق واستبدال القاعدة الحية بأمان.
            Store importedStore = await _storeService.ImportDatabaseAsync(tempPickedPath, FileSystem.CacheDirectory);

            // نحدّث واجهة شاشة الدخول فورًا ببيانات المتجر المستورد.
            PasswordEntry.Text = string.Empty;
            ApplyRegisteredStoreMode(importedStore);
            await DisplayAlertAsync("تم الاستيراد بنجاح", $"تم استيراد قاعدة بيانات متجر «{importedStore.StoreName}» بنجاح. أدخل كلمة المرور لتسجيل الدخول.", "حسناً");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            await DisplayAlertAsync("تنبيه", ex.Message, "حسناً");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"فشل استيراد قاعدة البيانات: {ex}");
            await DisplayAlertAsync("تنبيه", "تعذّر استيراد ملف قاعدة البيانات. تأكد من اختيار ملف .zip أو .db صالح.", "حسناً");
        }
        finally
        {
            if (!string.IsNullOrEmpty(tempPickedPath) && File.Exists(tempPickedPath))
            {
                try
                {
                    File.Delete(tempPickedPath);
                }
                catch (IOException ex)
                {
                    Debug.WriteLine($"تعذّر حذف الملف المؤقت بعد الاستيراد: {ex.Message}");
                }
            }

            _isSubmitting = false;
        }
    }
}
