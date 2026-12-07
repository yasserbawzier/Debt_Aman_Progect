namespace Debt_Aman_Project.Helpers;

/// <summary>
/// أداة مساعدة موحّدة لفتح لوحة المفاتيح مع التركيز على حقل محدد، وإخفائها فور الحفظ أو الإغلاق على أندرويد وويندوز.
/// </summary>
public static class KeyboardHelper
{
    // مهلة قصيرة بالملي ثانية حتى يكتمل ظهور النافذة المنبثقة قبل وضع المؤشر وفتح الكيبورد.
    private const int FocusDelayMs = 140;

    /// <summary>
    /// يضع المؤشر داخل حقل الإدخال ويفتح لوحة المفاتيح تلقائيًا بعد مهلة قصيرة.
    /// </summary>
    public static void FocusWithKeyboard(InputView input)
    {
        input.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(FocusDelayMs), () =>
        {
            input.Focus();

#if ANDROID
            if (input.Handler?.PlatformView is Android.Views.View nativeView &&
                Platform.CurrentActivity?.GetSystemService(Android.Content.Context.InputMethodService) is Android.Views.InputMethods.InputMethodManager imm)
            {
                nativeView.RequestFocus();
                imm.ShowSoftInput(nativeView, Android.Views.InputMethods.ShowFlags.Implicit);
            }
#endif
        });
    }

    /// <summary>
    /// يلغي التركيز من جميع الحقول الممررة ويُخفي لوحة المفاتيح فورًا على أندرويد وويندوز.
    /// </summary>
    public static void HideKeyboard(params InputView[] inputs)
    {
        foreach (InputView input in inputs)
        {
            input.Unfocus();
        }

#if ANDROID
        Android.App.Activity? activity = Platform.CurrentActivity;
        Android.OS.IBinder? token = activity?.CurrentFocus?.WindowToken ?? activity?.Window?.DecorView?.WindowToken;
        if (token is not null &&
            activity?.GetSystemService(Android.Content.Context.InputMethodService) is Android.Views.InputMethods.InputMethodManager imm)
        {
            imm.HideSoftInputFromWindow(token, Android.Views.InputMethods.HideSoftInputFlags.None);
        }
#endif
    }
}
