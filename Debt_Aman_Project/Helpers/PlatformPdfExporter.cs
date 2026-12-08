namespace Debt_Aman_Project.Helpers;

/// <summary>
/// أداة تصدير أصلية تحوّل مستند HTML العربي إلى ملف PDF حقيقي بصيغة A4 عالية الدقة
/// باستخدام محرك Android WebView + PdfDocument على أندرويد وWebView2 على ويندوز بدون أي مكتبات خارجية.
/// </summary>
public static class PlatformPdfExporter
{
    /// <summary>
    /// يحوّل نص HTML إلى ملف PDF بصيغة A4 ويحفظه مباشرة في المسار المطلوب.
    /// </summary>
    public static async Task ExportHtmlToPdfAsync(string htmlContent, string outputFilePath)
    {
        string? directory = Path.GetDirectoryName(outputFilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

#if ANDROID
        await ExportOnAndroidAsync(htmlContent, outputFilePath);
#elif WINDOWS
        await ExportOnWindowsAsync(htmlContent, outputFilePath);
#else
        throw new PlatformNotSupportedException("تصدير PDF مدعوم حاليًا على أندرويد وويندوز.");
#endif
    }

#if ANDROID
    // أبعاد صفحة A4 القياسية بالنقاط (72 DPI) وبوحدات CSS (96 DPI).
    private const int A4WidthPoints = 595;
    private const int A4HeightPoints = 842;
    private const int A4CssWidth = 794;
    private const int A4CssHeight = 1123;

    // معامل تكبير الرسم (3x ≈ 288-300 DPI) لإنتاج PDF حاد وواضح بجودة الطباعة (9 أضعاف عدد البكسلات).
    private const int RenderScale = 3;
    private const int RenderScalePercent = RenderScale * 100;
    private const int RenderPageWidthPx = A4CssWidth * RenderScale;
    private const int RenderPageHeightPx = A4CssHeight * RenderScale;

    // هامش تسامح بسيط بالبكسل لمنع إنتاج صفحة فارغة إضافية بسبب فروق التقريب الكسرية.
    private const int PageHeightRoundingTolerancePx = 12;

    // تثبيت تكبير الخط على 100% حتى لا يؤثر تكبير خط النظام في الجوال على تنسيق جداول الكشف.
    private const int StandardTextZoomPercent = 100;

    // مهلة قصيرة لضمان اكتمال تحميل خطوط Cairo المضمّنة ورسم المستند بدقة عالية قبل التصدير.
    private const int FontSettleDelayMs = 350;

    /// <summary>
    /// يحمّل مستند HTML داخل WebView مخفي بدقة طباعة عالية ثم يصدره إلى ملف PDF على أندرويد.
    /// </summary>
    private static async Task ExportOnAndroidAsync(string htmlContent, string outputFilePath)
    {
        var tcs = new TaskCompletionSource<bool>();

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            Android.Webkit.WebView webView = CreateHighDpiWebView();
            webView.SetWebViewClient(new PdfRenderWebViewClient(async loadedView =>
            {
                await RenderLoadedWebViewAsync(loadedView, outputFilePath, tcs);
            }));

            webView.LoadDataWithBaseURL(null, htmlContent, "text/html", "UTF-8", null);
        });

        await tcs.Task;
    }

    /// <summary>
    /// ينشئ WebView مهيأً للرسم البرمجي بدقة 3x (حوالي 300 DPI) ومطابقًا لعرض صفحة A4.
    /// </summary>
    private static Android.Webkit.WebView CreateHighDpiWebView()
    {
        Android.Webkit.WebView.EnableSlowWholeDocumentDraw();
        Android.Content.Context context = Platform.CurrentActivity ?? Android.App.Application.Context;

        var webView = new Android.Webkit.WebView(context);
        webView.SetLayerType(Android.Views.LayerType.Software, null);
        webView.Settings.JavaScriptEnabled = false;
        webView.Settings.LoadWithOverviewMode = false;
        webView.Settings.UseWideViewPort = false;
        webView.Settings.TextZoom = StandardTextZoomPercent;
        webView.SetInitialScale(RenderScalePercent);

        // نضبط الأبعاد الأولية على مقاس صفحة A4 عالية الدقة قبل تحميل المستند.
        LayoutWebView(webView, RenderPageWidthPx, RenderPageHeightPx);
        return webView;
    }

    /// <summary>
    /// ينتظر استقرار الخطوط بعد اكتمال تحميل HTML ثم ينفّذ الرسم النهائي ويحرر موارد WebView.
    /// </summary>
    private static async Task RenderLoadedWebViewAsync(
        Android.Webkit.WebView loadedView,
        string outputFilePath,
        TaskCompletionSource<bool> tcs)
    {
        try
        {
            await Task.Delay(FontSettleDelayMs);
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                try
                {
                    RenderWebViewToPdf(loadedView, outputFilePath);
                }
                finally
                {
                    loadedView.Destroy();
                }
            });

            tcs.TrySetResult(true);
        }
        catch (Exception ex)
        {
            tcs.TrySetException(ex);
        }
    }

    /// <summary>
    /// يقيس الارتفاع الكامل للمستند عالي الدقة ويقسّمه إلى صفحات A4 قياسية داخل ملف PDF.
    /// </summary>
    private static void RenderWebViewToPdf(Android.Webkit.WebView webView, string outputFilePath)
    {
        // ContentHeight يعود بوحدة CSS، لذا نضربه في RenderScale للحصول على الارتفاع الحقيقي بالبكسل دون تأثر بكثافة شاشة الجوال.
        int measuredContentHeightPx = webView.ContentHeight * RenderScale;
        int totalHeightPx = Math.Max(RenderPageHeightPx, measuredContentHeightPx);

        LayoutWebView(webView, RenderPageWidthPx, totalHeightPx);

        int effectiveHeightPx = Math.Max(1, totalHeightPx - PageHeightRoundingTolerancePx);
        int pageCount = Math.Max(1, (int)Math.Ceiling((double)effectiveHeightPx / RenderPageHeightPx));
        float canvasScale = (float)A4WidthPoints / RenderPageWidthPx;

        using var pdfDocument = new Android.Graphics.Pdf.PdfDocument();
        for (int pageIndex = 0; pageIndex < pageCount; pageIndex++)
        {
            DrawPdfPage(pdfDocument, webView, pageIndex, canvasScale);
        }

        using FileStream outputStream = File.Create(outputFilePath);
        pdfDocument.WriteTo(outputStream);
    }

    /// <summary>
    /// يرسم صفحة A4 واحدة عالية الدقة داخل مستند PdfDocument بعد ضبط مقياس التحويل والإزاحة الرأسية.
    /// </summary>
    private static void DrawPdfPage(
        Android.Graphics.Pdf.PdfDocument pdfDocument,
        Android.Webkit.WebView webView,
        int pageIndex,
        float canvasScale)
    {
        var pageInfo = new Android.Graphics.Pdf.PdfDocument.PageInfo.Builder(
            A4WidthPoints, A4HeightPoints, pageIndex + 1).Create();

        Android.Graphics.Pdf.PdfDocument.Page? page = pdfDocument.StartPage(pageInfo);
        if (page?.Canvas is null)
        {
            return;
        }

        page.Canvas.Save();
        page.Canvas.Scale(canvasScale, canvasScale);
        page.Canvas.Translate(0, -pageIndex * RenderPageHeightPx);
        webView.Draw(page.Canvas);
        page.Canvas.Restore();

        pdfDocument.FinishPage(page);
    }

    /// <summary>
    /// يطبّق قياس وتخطيط WebView بالأبعاد المطلوبة بدقة قبل الرسم.
    /// </summary>
    private static void LayoutWebView(Android.Webkit.WebView webView, int widthPx, int heightPx)
    {
        int widthSpec = Android.Views.View.MeasureSpec.MakeMeasureSpec(widthPx, Android.Views.MeasureSpecMode.Exactly);
        int heightSpec = Android.Views.View.MeasureSpec.MakeMeasureSpec(heightPx, Android.Views.MeasureSpecMode.Exactly);
        webView.Measure(widthSpec, heightSpec);
        webView.Layout(0, 0, widthPx, heightPx);
    }

    /// <summary>
    /// مستمع انتهاء تحميل HTML داخل WebView لبدء عملية التحويل إلى PDF مرة واحدة فقط.
    /// </summary>
    private sealed class PdfRenderWebViewClient : Android.Webkit.WebViewClient
    {
        private readonly Func<Android.Webkit.WebView, Task> _onFinished;
        private bool _handled;

        public PdfRenderWebViewClient(Func<Android.Webkit.WebView, Task> onFinished)
        {
            _onFinished = onFinished;
        }

        public override void OnPageFinished(Android.Webkit.WebView? view, string? url)
        {
            base.OnPageFinished(view, url);
            if (_handled || view is null)
            {
                return;
            }

            _handled = true;
            _ = _onFinished(view);
        }
    }
#elif WINDOWS
    // أبعاد صفحة A4 بالبوصة بدون هوامش خارجية لأن كل .pdf-page تضبط هوامشها داخليًا بدقة.
    private const double A4WidthInches = 8.27;
    private const double A4HeightInches = 11.69;
    private const double PageMarginInches = 0.0;

    /// <summary>
    /// يصدر مستند HTML إلى ملف PDF متجهي عالي الجودة على ويندوز عبر WebView2.
    /// نكتب HTML في ملف مؤقت لتفادي حد 2 ميجابايت في NavigateToString عند تعدد صفحات الكشف.
    /// </summary>
    private static async Task ExportOnWindowsAsync(string htmlContent, string outputFilePath)
    {
        string tempHtmlPath = Path.Combine(Path.GetTempPath(), $"statement_{Guid.NewGuid():N}.html");
        await File.WriteAllTextAsync(tempHtmlPath, htmlContent, System.Text.Encoding.UTF8);

        try
        {
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                var webView = new Microsoft.UI.Xaml.Controls.WebView2();
                try
                {
                    await webView.EnsureCoreWebView2Async();

                    var navTcs = new TaskCompletionSource<bool>();
                    webView.CoreWebView2.NavigationCompleted += (_, _) => navTcs.TrySetResult(true);
                    webView.CoreWebView2.Navigate(new Uri(tempHtmlPath).AbsoluteUri);
                    await navTcs.Task;

                    Microsoft.Web.WebView2.Core.CoreWebView2PrintSettings printSettings =
                        webView.CoreWebView2.Environment.CreatePrintSettings();
                    printSettings.ShouldPrintBackgrounds = true;
                    printSettings.ShouldPrintHeaderAndFooter = false;
                    printSettings.PageWidth = A4WidthInches;
                    printSettings.PageHeight = A4HeightInches;
                    printSettings.MarginTop = PageMarginInches;
                    printSettings.MarginBottom = PageMarginInches;
                    printSettings.MarginLeft = PageMarginInches;
                    printSettings.MarginRight = PageMarginInches;

                    bool printed = await webView.CoreWebView2.PrintToPdfAsync(outputFilePath, printSettings);
                    if (!printed)
                    {
                        throw new InvalidOperationException("تعذّر توليد ملف PDF عبر محرك الطباعة.");
                    }
                }
                finally
                {
                    webView.Close();
                }
            });
        }
        finally
        {
            if (File.Exists(tempHtmlPath))
            {
                File.Delete(tempHtmlPath);
            }
        }
    }
#endif
}
