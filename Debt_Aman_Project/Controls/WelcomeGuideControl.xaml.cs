using Debt_Aman_Project.Helpers;

namespace Debt_Aman_Project.Controls;

/// <summary>
/// شاشة شرح ترحيبي سريعة (3 بطاقات مختصرة) تُعرض عند أول دخول للتاجر ويمكن إعادة فتحها من الإعدادات.
/// </summary>
public partial class WelcomeGuideControl : ContentView
{
    private sealed record GuideStep(
        string Title,
        string Description,
        string IconKey,
        string ContainerColorKey,
        string IconColorKey);

    private static readonly GuideStep[] Steps =
    [
        new GuideStep(
            "فواتير سريعة وتفصيلية بضغطة زر",
            "أضف عملاءك وسجّل لهم «فاتورة سريعة» بالمبلغ مباشرة، أو «فاتورة تفصيلية» بالأصناف والكميات، مع تسجيل سندات القبض في ثوانٍ.",
            "Icon_ReceiptLong",
            "SuccessGreenContainer",
            "SuccessGreenOnContainer"),
        new GuideStep(
            "كشف حساب جاهز وتوزيع تلقائي",
            "يُحسب الرصيد تلقائياً ويُوزَّع السداد على أقدم الفواتير بدون تعقيد، ويمكنك إرسال «كشف الحساب» كملف PDF أو ملخص واتساب بضغطة زر.",
            "Icon_Summarize",
            "LightSurfaceContainer",
            "BrandNavy"),
        new GuideStep(
            "حماية لبياناتك وخيار الموردين",
            "بياناتك محفوظة بنسخ احتياطي محلي وسحابي تلقائي. وإذا كنت تتعامل مع موردين، يمكنك تفعيل «قسم الموردين» في أي وقت من الإعدادات.",
            "Icon_CloudSync",
            "SuccessGreenContainer",
            "SuccessGreenOnContainer")
    ];

    private int _currentIndex;

    /// <summary>يُطلق عند إنهاء الشرح أو ضغط «تخطي».</summary>
    public event EventHandler? Completed;

    public WelcomeGuideControl()
    {
        InitializeComponent();
        RenderStep(0);
    }

    /// <summary>
    /// يعيد فتح الشرح من البطاقة الأولى.
    /// </summary>
    public void ResetToFirstStep()
    {
        RenderStep(0);
    }

    private void RenderStep(int index)
    {
        _currentIndex = Math.Clamp(index, 0, Steps.Length - 1);
        GuideStep step = Steps[_currentIndex];

        StepCounterLabel.Text = $"{_currentIndex + 1} من {Steps.Length}";
        StepTitleLabel.Text = step.Title;
        StepDescriptionLabel.Text = step.Description;
        StepIconPath.Data = IconGeometryHelper.GetGeometry(step.IconKey);
        StepIconContainer.BackgroundColor = GetColorResource(step.ContainerColorKey);
        StepIconPath.Fill = GetColorResource(step.IconColorKey);

        PreviousButton.IsVisible = _currentIndex > 0;
        bool isLast = _currentIndex == Steps.Length - 1;
        NextButtonLabel.Text = isLast ? "ابدأ الآن" : "التالي";
        NextButton.BackgroundColor = GetColorResource(isLast ? "BrandTeal" : "BrandNavy");

        UpdateDot(Dot0, _currentIndex == 0);
        UpdateDot(Dot1, _currentIndex == 1);
        UpdateDot(Dot2, _currentIndex == 2);
    }

    private void UpdateDot(Border dot, bool isActive)
    {
        dot.WidthRequest = isActive ? 24 : 8;
        dot.BackgroundColor = GetColorResource(isActive ? "BrandNavy" : "LightOutlineVariant");
    }

    private void OnNextTapped(object? sender, TappedEventArgs e)
    {
        if (_currentIndex < Steps.Length - 1)
        {
            RenderStep(_currentIndex + 1);
            return;
        }

        Completed?.Invoke(this, EventArgs.Empty);
    }

    private void OnPreviousTapped(object? sender, TappedEventArgs e)
    {
        if (_currentIndex > 0)
        {
            RenderStep(_currentIndex - 1);
        }
    }

    private void OnSkipTapped(object? sender, TappedEventArgs e)
    {
        Completed?.Invoke(this, EventArgs.Empty);
    }

    private static Color GetColorResource(string key)
    {
        if (Application.Current?.Resources.TryGetValue(key, out object? value) == true && value is Color color)
        {
            return color;
        }

        return Colors.Black;
    }
}
