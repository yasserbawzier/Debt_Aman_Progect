using System.Diagnostics;

namespace Debt_Aman_Project.Helpers;

/// <summary>
/// أداة مساعدة تضبط الارتفاع الأقصى لعنصر ScrollView داخل النوافذ المنبثقة ديناميكيًا،
/// وترفع البطاقة وتمرّر حقل الإدخال النشط فوق لوحة المفاتيح تلقائيًا على الجوال حتى يرى المستخدم ما يكتبه.
/// </summary>
public static class PopupLayoutHelper
{
    // المساحة المحجوزة للترويسة والهوامش وزر الحفظ السفلي (إن وجد).
    private const double ReservedWithFooter = 195;
    private const double ReservedWithoutFooter = 135;
    private const double MinScrollableHeight = 110;

    // مهلة قصيرة بالملي ثانية لانتظار استقرار التخطيط وحركة لوحة المفاتيح قبل التمرير للحقل النشط.
    private const int ScrollDelayMs = 120;

    // عتبة الفارق المقبول لتجنب إعادة التخطيط المتكررة بفوارق كسرية ضئيلة.
    private const double OverlapChangeTolerance = 1.0;

#if ANDROID
    // نسبة ارتفاع الشاشة التي يُعدّ عندها الجزء المخفي أسفلها لوحة مفاتيح في إصدارات أندرويد القديمة (أقل من 11).
    private const double LegacyKeyboardHeightRatio = 0.15;
#endif

    /// <summary>
    /// يربط النافذة المنبثقة بالتكيّف التلقائي للارتفاع مع الشاشة ولوحة المفاتيح، وتمرير الحقل النشط ليكون مرئيًا دائمًا.
    /// </summary>
    public static void AttachAdaptiveScrollHeight(ContentView popup, ScrollView bodyScrollView, bool hasFooterButton)
    {
        var controller = new PopupKeyboardLayoutController(popup, bodyScrollView, hasFooterButton);
        controller.Attach();
    }

    /// <summary>
    /// يدير حالة التخطيط والتمرير لنافذة منبثقة واحدة عند تغيّر الحجم أو فتح لوحة المفاتيح أو تركيز حقل إدخال.
    /// </summary>
    private sealed class PopupKeyboardLayoutController
    {
        private readonly ContentView _popup;
        private readonly ScrollView _bodyScrollView;
        private readonly bool _hasFooterButton;
        private readonly Layout? _cardContainer;
        private readonly Thickness _baseCardPadding;

        private InputView? _focusedInput;
        private double _keyboardOverlapDp;
        private int _scrollRequestVersion;

#if ANDROID
        private Android.Views.View? _observedNativeView;
#endif

        /// <summary>
        /// يهيئ مدير التخطيط للنافذة المنبثقة ويحفظ الهوامش الأصلية لحاوية البطاقة.
        /// </summary>
        public PopupKeyboardLayoutController(ContentView popup, ScrollView bodyScrollView, bool hasFooterButton)
        {
            _popup = popup;
            _bodyScrollView = bodyScrollView;
            _hasFooterButton = hasFooterButton;
            _cardContainer = FindCardContainer(popup);
            _baseCardPadding = _cardContainer?.Padding ?? popup.Padding;
        }

        /// <summary>
        /// يفعّل جميع مستمعات تغيّر الحجم والظهور والتركيز ولوحة المفاتيح على النافذة المنبثقة.
        /// </summary>
        public void Attach()
        {
            AttachInputFocusListeners(_bodyScrollView);
            _popup.SizeChanged += OnPopupSizeChanged;
            _popup.PropertyChanged += OnPopupPropertyChanged;

#if ANDROID
            _popup.HandlerChanged += OnPopupHandlerChanged;
            AttachAndroidKeyboardListener();
#endif

            UpdateMaxHeight();
        }

        /// <summary>
        /// يستخرج حاوية البطاقة الداخلية (الابن الثاني داخل الشبكة الجذرية) حتى تبقى الخلفية المظللة ممتدة لكامل الشاشة.
        /// </summary>
        private static Layout? FindCardContainer(ContentView popup)
        {
            if (popup.Content is Grid rootGrid && rootGrid.Children.Count >= 2 && rootGrid.Children[1] is Layout cardContainer)
            {
                return cardContainer;
            }

            return null;
        }

        /// <summary>
        /// يبحث عن جميع حقول الإدخال داخل ScrollView ويربطها بحدثي التركيز وإلغاء التركيز.
        /// </summary>
        private void AttachInputFocusListeners(IVisualTreeElement root)
        {
            foreach (IVisualTreeElement child in root.GetVisualChildren())
            {
                if (child is InputView inputView)
                {
                    inputView.Focused += OnInputFocused;
                    inputView.Unfocused += OnInputUnfocused;
                }

                AttachInputFocusListeners(child);
            }
        }

        /// <summary>
        /// يسجّل الحقل النشط عند التركيز عليه ويجدول تمريره ليظهر بوضوح فوق لوحة المفاتيح.
        /// </summary>
        private void OnInputFocused(object? sender, FocusEventArgs e)
        {
            if (sender is not InputView inputView)
            {
                return;
            }

            _focusedInput = inputView;
            ScheduleScrollToFocusedInput();
        }

        /// <summary>
        /// يمسح مرجع الحقل النشط إذا غادره التركيز ولم يعد هو الحقل الحالي.
        /// </summary>
        private void OnInputUnfocused(object? sender, FocusEventArgs e)
        {
            if (ReferenceEquals(_focusedInput, sender))
            {
                _focusedInput = null;
            }
        }

        /// <summary>
        /// يحدّث الارتفاع الأقصى للتمرير ويعيد إظهار الحقل النشط عند تغيّر أبعاد النافذة (مثل فتح الكيبورد).
        /// </summary>
        private void OnPopupSizeChanged(object? sender, EventArgs e)
        {
            UpdateMaxHeight();

            if (_focusedInput is not null)
            {
                ScheduleScrollToFocusedInput();
            }
        }

        /// <summary>
        /// يعيد ضبط هوامش لوحة المفاتيح والتركيز عند إغلاق النافذة المنبثقة أو إعادة فتحها.
        /// </summary>
        private void OnPopupPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName != VisualElement.IsVisibleProperty.PropertyName)
            {
                return;
            }

            if (!_popup.IsVisible)
            {
                _focusedInput = null;
                ApplyKeyboardOverlap(0);
                return;
            }

            UpdateMaxHeight();
        }

        /// <summary>
        /// يحسب ويطبّق الارتفاع الأقصى المناسب لعنصر ScrollView بعد طرح المساحة المحجوزة وتداخل لوحة المفاتيح.
        /// </summary>
        private void UpdateMaxHeight()
        {
            if (_popup.Height <= 0)
            {
                return;
            }

            double reserved = _hasFooterButton ? ReservedWithFooter : ReservedWithoutFooter;
            double availableHeight = Math.Max(0, _popup.Height - _keyboardOverlapDp);
            _bodyScrollView.MaximumHeightRequest = Math.Max(MinScrollableHeight, availableHeight - reserved);
        }

        /// <summary>
        /// يطبّق هامشًا سفليًا يرفع بطاقة النافذة المنبثقة فوق لوحة المفاتيح إذا لم يقلّص النظام أبعاد النافذة تلقائيًا.
        /// </summary>
        private void ApplyKeyboardOverlap(double overlapDp)
        {
            double normalizedOverlap = Math.Max(0, overlapDp);
            if (Math.Abs(normalizedOverlap - _keyboardOverlapDp) < OverlapChangeTolerance)
            {
                return;
            }

            _keyboardOverlapDp = normalizedOverlap;
            var adjustedPadding = new Thickness(
                _baseCardPadding.Left,
                _baseCardPadding.Top,
                _baseCardPadding.Right,
                _baseCardPadding.Bottom + _keyboardOverlapDp);

            if (_cardContainer is not null)
            {
                _cardContainer.Padding = adjustedPadding;
            }
            else
            {
                _popup.Padding = adjustedPadding;
            }

            UpdateMaxHeight();

            if (_focusedInput is not null)
            {
                ScheduleScrollToFocusedInput();
            }
        }

        /// <summary>
        /// يجدول تمرير الحقل النشط إلى منتصف المساحة المرئية داخل ScrollView بعد استقرار تخطيط لوحة المفاتيح.
        /// </summary>
        private void ScheduleScrollToFocusedInput()
        {
            int requestVersion = ++_scrollRequestVersion;
            _popup.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(ScrollDelayMs), async () =>
            {
                if (requestVersion != _scrollRequestVersion || !_popup.IsVisible || _focusedInput is null || !_focusedInput.IsFocused)
                {
                    return;
                }

                await ScrollFocusedInputIntoViewAsync(_focusedInput);
            });
        }

        /// <summary>
        /// ينفّذ التمرير السلس للحقل المحدد داخل ScrollView مع معالجة أي استثناء متوقع دون تعطيل الواجهة.
        /// </summary>
        private async Task ScrollFocusedInputIntoViewAsync(InputView targetInput)
        {
            try
            {
                await _bodyScrollView.ScrollToAsync(targetInput, ScrollToPosition.Center, animated: true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"تعذّر تمرير الحقل النشط داخل النافذة المنبثقة: {ex.Message}");
            }
        }

#if ANDROID
        /// <summary>
        /// يعيد ربط مستمع لوحة المفاتيح عند إنشاء أو فصل العنصر الأصلي للنافذة على أندرويد.
        /// </summary>
        private void OnPopupHandlerChanged(object? sender, EventArgs e)
        {
            DetachAndroidKeyboardListener();
            AttachAndroidKeyboardListener();
        }

        /// <summary>
        /// يربط مستمع تغيّر التخطيط العام على أندرويد لاكتشاف ظهور واختفاء لوحة المفاتيح فورًا.
        /// </summary>
        private void AttachAndroidKeyboardListener()
        {
            if (_popup.Handler?.PlatformView is not Android.Views.View nativeView)
            {
                return;
            }

            _observedNativeView = nativeView;
            if (_observedNativeView.ViewTreeObserver is not null && _observedNativeView.ViewTreeObserver.IsAlive)
            {
                _observedNativeView.ViewTreeObserver.GlobalLayout += OnAndroidGlobalLayout;
            }
        }

        /// <summary>
        /// يفصل مستمع التخطيط العام عند التخلص من العنصر الأصلي لمنع تسرب الذاكرة.
        /// </summary>
        private void DetachAndroidKeyboardListener()
        {
            if (_observedNativeView?.ViewTreeObserver is not null && _observedNativeView.ViewTreeObserver.IsAlive)
            {
                _observedNativeView.ViewTreeObserver.GlobalLayout -= OnAndroidGlobalLayout;
            }

            _observedNativeView = null;
        }

        /// <summary>
        /// يحسب مقدار تداخل لوحة المفاتيح مع النافذة المنبثقة الظاهرة حاليًا ويحدّث ارتفاعها وموضعها.
        /// </summary>
        private void OnAndroidGlobalLayout(object? sender, EventArgs e)
        {
            if (!_popup.IsVisible || _observedNativeView is null || _observedNativeView.Height <= 0)
            {
                return;
            }

            double overlapDp = CalculateAndroidKeyboardOverlapDp(_observedNativeView);
            ApplyKeyboardOverlap(overlapDp);
        }

        /// <summary>
        /// يحسب تداخل لوحة المفاتيح بوحدة الـ DIP بدقة على جميع إصدارات أندرويد (بما فيها Android 15/16 Edge-to-Edge) بدون احتساب مزدوج.
        /// </summary>
        private static double CalculateAndroidKeyboardOverlapDp(Android.Views.View nativeView)
        {
            Android.Views.View? decorView = Platform.CurrentActivity?.Window?.DecorView;
            if (decorView is null || decorView.Height <= 0)
            {
                return 0;
            }

            int overlapPx = OperatingSystem.IsAndroidVersionAtLeast(30)
                ? CalculateModernKeyboardOverlapPx(nativeView, decorView)
                : CalculateLegacyKeyboardOverlapPx(nativeView, decorView);

            float density = nativeView.Resources?.DisplayMetrics?.Density ?? 1f;
            return density > 0 ? overlapPx / density : overlapPx;
        }

        /// <summary>
        /// يحسب تداخل لوحة المفاتيح على أندرويد 11 فأحدث عبر WindowInsetsCompat.Type.Ime() الدقيق.
        /// </summary>
        private static int CalculateModernKeyboardOverlapPx(Android.Views.View nativeView, Android.Views.View decorView)
        {
            AndroidX.Core.View.WindowInsetsCompat? rootInsets = AndroidX.Core.View.ViewCompat.GetRootWindowInsets(nativeView);
            if (rootInsets is null || !rootInsets.IsVisible(AndroidX.Core.View.WindowInsetsCompat.Type.Ime()))
            {
                return 0;
            }

            int imeBottomPx = rootInsets.GetInsets(AndroidX.Core.View.WindowInsetsCompat.Type.Ime())?.Bottom ?? 0;
            if (imeBottomPx <= 0)
            {
                return 0;
            }

            int[] decorLocation = new int[2];
            decorView.GetLocationOnScreen(decorLocation);
            int keyboardTopOnScreen = decorLocation[1] + decorView.Height - imeBottomPx;

            int[] popupLocation = new int[2];
            nativeView.GetLocationOnScreen(popupLocation);
            int popupBottomOnScreen = popupLocation[1] + nativeView.Height;

            return Math.Max(0, popupBottomOnScreen - keyboardTopOnScreen);
        }

        /// <summary>
        /// يحسب تداخل لوحة المفاتيح على إصدارات أندرويد الأقدم من 11 عبر الإطار المرئي للنافذة.
        /// </summary>
        private static int CalculateLegacyKeyboardOverlapPx(Android.Views.View nativeView, Android.Views.View decorView)
        {
            var visibleFrame = new Android.Graphics.Rect();
            nativeView.GetWindowVisibleDisplayFrame(visibleFrame);

            int hiddenBottomPx = decorView.Height - visibleFrame.Bottom;
            if (hiddenBottomPx < decorView.Height * LegacyKeyboardHeightRatio)
            {
                return 0;
            }

            int[] popupLocation = new int[2];
            nativeView.GetLocationOnScreen(popupLocation);
            int popupBottomOnScreen = popupLocation[1] + nativeView.Height;

            return Math.Max(0, popupBottomOnScreen - visibleFrame.Bottom);
        }
#endif
    }
}
