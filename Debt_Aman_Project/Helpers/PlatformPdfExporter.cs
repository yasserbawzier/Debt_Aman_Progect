namespace Debt_Aman_Project.Helpers;

/// <summary>
/// أداة تصدير أصلية تحوّل مستند HTML العربي إلى ملف PDF حقيقي بصيغة A4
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
    // أبعاد صفحة A4 بالنقاط القياسية (72 DPI) وبالبكسل للرسم (96 DPI).
    private const int A4WidthPoints = 595;
    private const int A4HeightPoints = 842;
    private const int A4WidthPixels = 794;
    private const int A4HeightPixels = 1123;
    private const int FontSettleDelayMs = 220;

    private static async Task ExportOnAndroidAsync(string htmlContent, string outputFilePath)
    {
        var tcs = new TaskCompletionSource<bool>();

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            Android.Webkit.WebView.EnableSlowWholeDocumentDraw();
            Android.Content.Context context = Platform.CurrentActivity ?? Android.App.Application.Context;

            var webView = new Android.Webkit.WebView(context);
            webView.Settings.JavaScriptEnabled = false;
            webView.Settings.LoadWithOverviewMode = false;
            webView.Settings.UseWideViewPort = false;
            webView.SetInitialScale(100);

            // نضبط العرض الأولي على عرض صفحة A4 قبل تحميل المستند.
            int widthSpec = Android.Views.View.MeasureSpec.MakeMeasureSpec(A4WidthPixels, Android.Views.MeasureSpecMode.Exactly);
            int heightSpec = Android.Views.View.MeasureSpec.MakeMeasureSpec(A4HeightPixels, Android.Views.MeasureSpecMode.AtMost);
            webView.Measure(widthSpec, heightSpec);
            webView.Layout(0, 0, A4WidthPixels, A4HeightPixels);

            webView.SetWebViewClient(new PdfRenderWebViewClient(async loadedView =>
            {
                try
                {
                    await Task.Delay(FontSettleDelayMs);
                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        RenderWebViewToPdf(loadedView, outputFilePath);
                        loadedView.Destroy();
                    });
                    tcs.TrySetResult(true);
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            }));

            webView.LoadDataWithBaseURL(null, htmlContent, "text/html", "UTF-8", null);
        });

        await tcs.Task;
    }

    private static void RenderWebViewToPdf(Android.Webkit.WebView webView, string outputFilePath)
    {
        // نحسب الارتفاع الكامل للمستند بعد الرسم لتقسيمه تلقائيًا على صفحات A4.
        float density = webView.Resources?.DisplayMetrics?.Density ?? 1f;
        int measuredContentHeight = (int)Math.Ceiling(webView.ContentHeight * density);
        int totalHeightPx = Math.Max(A4HeightPixels, measuredContentHeight);

        int widthSpec = Android.Views.View.MeasureSpec.MakeMeasureSpec(A4WidthPixels, Android.Views.MeasureSpecMode.Exactly);
        int heightSpec = Android.Views.View.MeasureSpec.MakeMeasureSpec(totalHeightPx, Android.Views.MeasureSpecMode.Exactly);
        webView.Measure(widthSpec, heightSpec);
        webView.Layout(0, 0, A4WidthPixels, totalHeightPx);

        int pageCount = Math.Max(1, (int)Math.Ceiling((double)totalHeightPx / A4HeightPixels));
        float scale = (float)A4WidthPoints / A4WidthPixels;

        using var pdfDocument = new Android.Graphics.Pdf.PdfDocument();
        for (int pageIndex = 0; pageIndex < pageCount; pageIndex++)
        {
            var pageInfo = new Android.Graphics.Pdf.PdfDocument.PageInfo.Builder(
                A4WidthPoints, A4HeightPoints, pageIndex + 1).Create();

            Android.Graphics.Pdf.PdfDocument.Page? page = pdfDocument.StartPage(pageInfo);
            if (page?.Canvas is null)
            {
                continue;
            }

            page.Canvas.Save();
            page.Canvas.Scale(scale, scale);
            page.Canvas.Translate(0, -pageIndex * A4HeightPixels);
            webView.Draw(page.Canvas);
            page.Canvas.Restore();

            pdfDocument.FinishPage(page);
        }

        using FileStream outputStream = File.Create(outputFilePath);
        pdfDocument.WriteTo(outputStream);
    }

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

    private static async Task ExportOnWindowsAsync(string htmlContent, string outputFilePath)
    {
        await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var webView = new Microsoft.UI.Xaml.Controls.WebView2();
            try
            {
                await webView.EnsureCoreWebView2Async();

                var navTcs = new TaskCompletionSource<bool>();
                webView.CoreWebView2.NavigationCompleted += (_, _) => navTcs.TrySetResult(true);
                webView.CoreWebView2.NavigateToString(htmlContent);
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
#endif
}
