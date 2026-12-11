using System.Diagnostics;

namespace Debt_Aman_Project.Helpers;

/// <summary>
/// يحرّك الحقل النشط إلى الوسط داخل صفحات الإدخال عند فتح لوحة المفاتيح،
/// حتى لا تغطي لوحة المفاتيح خانة الرمز أو بيانات التسجيل.
/// </summary>
public static class PageKeyboardScrollHelper
{
    private const int ScrollDelayMs = 140;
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
}
