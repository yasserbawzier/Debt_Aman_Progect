using System.Diagnostics;

namespace Debt_Aman_Project.Helpers;

/// <summary>
/// يحرّك الحقل النشط إلى الوسط داخل صفحات الإدخال عند فتح لوحة المفاتيح،
/// حتى لا تغطي لوحة المفاتيح خانة الرمز أو بيانات التسجيل.
/// </summary>
public static class PageKeyboardScrollHelper
{
    private const int ScrollDelayMs = 140;
    private const int KeyboardSettledDelayMs = 320;
    private static readonly Dictionary<ScrollView, InputView> FocusedInputs = new();

    public static void Attach(Page page, ScrollView scrollView)
    {
        AttachInputFocusListeners(scrollView, scrollView);

        scrollView.SizeChanged += (_, _) =>
        {
            ScrollFocusedInput(scrollView);
        };

        page.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == VisualElement.IsVisibleProperty.PropertyName)
            {
                ScrollFocusedInput(scrollView);
            }
        };

#if ANDROID
        AndroidPageKeyboardController.Attach(page, scrollView);
#endif
    }

    private static void AttachInputFocusListeners(IVisualTreeElement root, ScrollView scrollView)
    {
        foreach (IVisualTreeElement child in root.GetVisualChildren())
        {
            if (child is InputView input)
            {
                input.Focused += (_, _) =>
                {
                    FocusedInputs[scrollView] = input;
                    scrollView.Dispatcher.DispatchDelayed(
                        TimeSpan.FromMilliseconds(ScrollDelayMs),
                        () => ScrollToInput(scrollView, input));
                    scrollView.Dispatcher.DispatchDelayed(
                        TimeSpan.FromMilliseconds(KeyboardSettledDelayMs),
                        () => ScrollToInput(scrollView, input));
                };

                input.Unfocused += (_, _) =>
                {
                    if (FocusedInputs.TryGetValue(scrollView, out InputView? focusedInput) &&
                        ReferenceEquals(focusedInput, input))
                    {
                        FocusedInputs.Remove(scrollView);
                    }
                };
            }

            AttachInputFocusListeners(child, scrollView);
        }
    }

    private static void ScrollFocusedInput(ScrollView scrollView)
    {
        if (FocusedInputs.TryGetValue(scrollView, out InputView? input))
        {
            scrollView.Dispatcher.DispatchDelayed(
                TimeSpan.FromMilliseconds(ScrollDelayMs),
                () => ScrollToInput(scrollView, input));
        }
    }

    private static async void ScrollToInput(ScrollView scrollView, InputView input)
    {
        if (!input.IsFocused)
        {
            return;
        }

        try
        {
            await scrollView.ScrollToAsync(input, ScrollToPosition.Center, animated: true);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"تعذّر تمرير الحقل النشط فوق لوحة المفاتيح: {ex.Message}");
        }
    }

#if ANDROID
    private static class AndroidPageKeyboardController
    {
        private static readonly Dictionary<ScrollView, AndroidKeyboardObserver> Observers = new();

        public static void Attach(Page page, ScrollView scrollView)
        {
            ObserverFor(scrollView).AttachPage(page);
        }

        private static AndroidKeyboardObserver ObserverFor(ScrollView scrollView)
        {
            if (!Observers.TryGetValue(scrollView, out AndroidKeyboardObserver? observer))
            {
                observer = new AndroidKeyboardObserver(scrollView);
                Observers[scrollView] = observer;
            }

            return observer;
        }

        private sealed class AndroidKeyboardObserver
        {
            private readonly ScrollView _scrollView;
            private Android.Views.View? _observedNativeView;

            public AndroidKeyboardObserver(ScrollView scrollView)
            {
                _scrollView = scrollView;
            }

            public void AttachPage(Page page)
            {
                page.HandlerChanged += OnHandlerChanged;
                page.PropertyChanged += OnPagePropertyChanged;
                OnHandlerChanged(page, EventArgs.Empty);
            }

            private void OnPagePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (e.PropertyName == VisualElement.IsVisibleProperty.PropertyName &&
                    sender is Page page &&
                    !page.IsVisible)
                {
                    Detach();
                    ApplyKeyboardOverlap(0);
                }
            }

            private void OnHandlerChanged(object? sender, EventArgs e)
            {
                Detach();

                if (sender is not Page page)
                {
                    return;
                }

                Android.Views.View? nativeView = page.Handler?.PlatformView as Android.Views.View;
                if (nativeView is null)
                {
                    return;
                }

                _observedNativeView = nativeView;
                if (_observedNativeView.ViewTreeObserver is not null && _observedNativeView.ViewTreeObserver.IsAlive)
                {
                    _observedNativeView.ViewTreeObserver.GlobalLayout += OnAndroidGlobalLayout;
                }

                OnAndroidGlobalLayout(this, EventArgs.Empty);
            }

            private void OnAndroidGlobalLayout(object? sender, EventArgs e)
            {
                if (_observedNativeView is null)
                {
                    return;
                }

                double overlapDp = CalculateKeyboardOverlapDp(_observedNativeView);
                ApplyKeyboardOverlap(overlapDp);
            }

            private void ApplyKeyboardOverlap(double overlapDp)
            {
                double safeOverlap = overlapDp > 0 ? overlapDp : 0;
                _scrollView.Dispatcher.Dispatch(() =>
                {
                    Thickness currentMargin = _scrollView.Margin;
                    if (Math.Abs(currentMargin.Bottom - safeOverlap) > 0.5)
                    {
                        _scrollView.Margin = new Thickness(
                            currentMargin.Left,
                            currentMargin.Top,
                            currentMargin.Right,
                            safeOverlap);
                    }

                    ScrollFocusedInput(_scrollView);
                });
            }

            private void Detach()
            {
                if (_observedNativeView?.ViewTreeObserver is not null &&
                    _observedNativeView.ViewTreeObserver.IsAlive)
                {
                    _observedNativeView.ViewTreeObserver.GlobalLayout -= OnAndroidGlobalLayout;
                }

                _observedNativeView = null;
            }

            private static double CalculateKeyboardOverlapDp(Android.Views.View nativeView)
            {
                Android.Views.View? decorView = Platform.CurrentActivity?.Window?.DecorView;
                if (decorView is null || decorView.Height <= 0)
                {
                    return 0;
                }

                int overlapPx;
                if (OperatingSystem.IsAndroidVersionAtLeast(30))
                {
                    AndroidX.Core.View.WindowInsetsCompat? rootInsets =
                        AndroidX.Core.View.ViewCompat.GetRootWindowInsets(nativeView);
                    if (rootInsets is null ||
                        !rootInsets.IsVisible(AndroidX.Core.View.WindowInsetsCompat.Type.Ime()))
                    {
                        return 0;
                    }

                    int imeBottom = rootInsets.GetInsets(
                        AndroidX.Core.View.WindowInsetsCompat.Type.Ime())?.Bottom ?? 0;
                    if (imeBottom <= 0)
                    {
                        return 0;
                    }

                    int[] decorLocation = new int[2];
                    decorView.GetLocationOnScreen(decorLocation);
                    int keyboardTop = decorLocation[1] + decorView.Height - imeBottom;

                    int[] scrollLocation = new int[2];
                    nativeView.GetLocationOnScreen(scrollLocation);
                    int scrollBottom = scrollLocation[1] + nativeView.Height;
                    overlapPx = Math.Max(0, scrollBottom - keyboardTop);
                }
                else
                {
                    var visibleFrame = new Android.Graphics.Rect();
                    nativeView.GetWindowVisibleDisplayFrame(visibleFrame);
                    int hiddenBottom = decorView.Height - visibleFrame.Bottom;
                    if (hiddenBottom < decorView.Height * 0.15)
                    {
                        return 0;
                    }

                    int[] scrollLocation = new int[2];
                    nativeView.GetLocationOnScreen(scrollLocation);
                    int scrollBottom = scrollLocation[1] + nativeView.Height;
                    overlapPx = Math.Max(0, scrollBottom - visibleFrame.Bottom);
                }

                float density = nativeView.Resources?.DisplayMetrics?.Density ?? 1f;
                return density > 0 ? overlapPx / density : overlapPx;
            }
        }
    }
#endif
}
