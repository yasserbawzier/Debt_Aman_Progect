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
        EnsureOutputDirectory(outputFilePath);

#if ANDROID
        await ExportOnAndroidAsync(htmlContent, outputFilePath);
#elif WINDOWS
        await ExportOnWindowsAsync(htmlContent, outputFilePath);
#else
        throw new PlatformNotSupportedException("تصدير PDF مدعوم حاليًا على أندرويد وويندوز.");
#endif
    }

    /// <summary>
    /// يحوّل دفعات HTML صغيرة إلى ملف PDF واحد متصل الصفحات مع إشعار تقدّم حي ودعم الإلغاء الفوري.
    /// يمنع هذا الأسلوب ظهور صفحات فارغة على أندرويد عند تجاوز عدد العملاء 200+ (حد ارتفاع WebView).
    /// </summary>
    public static async Task ExportHtmlBatchesToPdfAsync(
        IReadOnlyList<string> htmlBatches,
        string fullHtmlFallback,
        string outputFilePath,
        Action<int, int>? onBatchProgress = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureOutputDirectory(outputFilePath);

#if ANDROID
        await ExportBatchesOnAndroidAsync(htmlBatches, outputFilePath, onBatchProgress, cancellationToken);
#elif WINDOWS
        onBatchProgress?.Invoke(1, 1);
        await ExportOnWindowsAsync(fullHtmlFallback, outputFilePath);
#else
        throw new PlatformNotSupportedException("تصدير PDF مدعوم حاليًا على أندرويد وويندوز.");
#endif
    }

    private static void EnsureOutputDirectory(string outputFilePath)
    {
        string? directory = Path.GetDirectoryName(outputFilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    /// <summary>
    /// يفتح نافذة اختيار مجلد على الجوال أو الكمبيوتر ثم يحفظ جميع ملفات PDF المختارة داخل المجلد الذي يحدده المستخدم.
    /// يرجع عدد الملفات المحفوظة، أو 0 إذا ألغى المستخدم اختيار المجلد.
    /// </summary>
    public static async Task<int> SavePdfsToChosenFolderAsync(
        IReadOnlyList<(string SourcePath, string FileName)> files)
    {
        if (files.Count == 0)
        {
            return 0;
        }

#if ANDROID
        return await SavePdfsToAndroidChosenFolderAsync(files);
#elif WINDOWS
        return await SavePdfsToWindowsChosenFolderAsync(files);
#else
        throw new PlatformNotSupportedException("اختيار مجلد الحفظ مدعوم حاليًا على أندرويد وويندوز.");
#endif
    }

    /// <summary>
    /// يحفظ ملف PDF من الذاكرة المؤقتة مباشرة إلى مجلد التنزيلات (Downloads/AmanAlDoyoon) في الجوال أو الكمبيوتر
    /// حتى يحتفظ به التاجر بسهولة ويستطيع فتحه أو طباعته في أي وقت.
    /// </summary>
    public static Task<string> SavePdfToDownloadsAsync(string sourcePdfPath, string displayFileName)
    {
        return SaveFileToDownloadsAsync(sourcePdfPath, displayFileName, "application/pdf", replaceExistingPrefix: null);
    }

    /// <summary>
    /// يحفظ نسخة قاعدة البيانات في مجلد التنزيلات (Downloads/AmanAlDoyoon) مع حذف النسخة السابقة إن وُجدت.
    /// </summary>
    public static Task<string> SaveDatabaseBackupToDownloadsAsync(
        string sourceDbPath,
        string fileName = "AmanAlDoyoon_Backup.db")
    {
        return SaveFileToDownloadsAsync(sourceDbPath, fileName, "application/octet-stream", replaceExistingPrefix: "AmanAlDoyoon_Backup");
    }

    private static async Task<string> SaveFileToDownloadsAsync(
        string sourceFilePath,
        string displayFileName,
        string mimeType,
        string? replaceExistingPrefix)
    {
        if (!File.Exists(sourceFilePath))
        {
            throw new FileNotFoundException("الملف المطلوب غير موجود.", sourceFilePath);
        }

        string safeFileName = string.IsNullOrWhiteSpace(displayFileName)
            ? Path.GetFileName(sourceFilePath)
            : displayFileName;

#if ANDROID
        return await SaveToAndroidDownloadsAsync(sourceFilePath, safeFileName, mimeType, replaceExistingPrefix);
#elif WINDOWS
        return await SaveToWindowsDownloadsAsync(sourceFilePath, safeFileName, replaceExistingPrefix);
#else
        throw new PlatformNotSupportedException("الحفظ في مجلد التنزيلات مدعوم حاليًا على أندرويد وويندوز.");
#endif
    }

#if ANDROID
    // أبعاد صفحة A4 القياسية بالنقاط (72 DPI) وبوحدات CSS (96 DPI).
    private const int A4WidthPoints = 595;
    private const int A4HeightPoints = 842;
    private const int A4CssWidth = 794;
    private const int A4CssHeight = 1123;

    // معامل تكبير الرسم للكشوف الفردية (3x ≈ 300 DPI) وللتقارير الضخمة متعددة الدفعات (2x ≈ 192 DPI لسرعة وحجم أمثل).
    private const int RenderScale = 3;
    private const int BatchRenderScale = 2;

    // هامش تسامح بسيط بالبكسل لمنع إنتاج صفحة فارغة إضافية بسبب فروق التقريب الكسرية.
    private const int PageHeightRoundingTolerancePx = 12;

    // تثبيت تكبير الخط على 100% حتى لا يؤثر تكبير خط النظام في الجوال على تنسيق جداول الكشف.
    private const int StandardTextZoomPercent = 100;

    // مهلة قصيرة لضمان اكتمال تحميل خطوط Cairo المضمّنة ورسم المستند قبل التصدير.
    private const int FontSettleDelayMs = 350;
    private const int BatchFontSettleDelayMs = 220;

    // رمز طلب اختيار مجلد عبر Storage Access Framework على أندرويد.
    private const int RequestCodePickFolder = 9412;
    private static TaskCompletionSource<Android.Net.Uri?>? _folderPickerTcs;

    /// <summary>
    /// يستقبل نتيجة شاشة اختيار المجلد من MainActivity.OnActivityResult على أندرويد.
    /// </summary>
    public static void HandleAndroidFolderPickerResult(int requestCode, Android.App.Result resultCode, Android.Content.Intent? data)
    {
        if (requestCode != RequestCodePickFolder)
        {
            return;
        }

        TaskCompletionSource<Android.Net.Uri?>? pending = _folderPickerTcs;
        _folderPickerTcs = null;

        if (resultCode == Android.App.Result.Ok && data?.Data is not null)
        {
            pending?.TrySetResult(data.Data);
        }
        else
        {
            pending?.TrySetResult(null);
        }
    }

    /// <summary>
    /// يحمّل مستند HTML داخل WebView مخفي بدقة طباعة عالية ثم يصدره إلى ملف PDF على أندرويد.
    /// </summary>
    private static async Task ExportOnAndroidAsync(string htmlContent, string outputFilePath)
    {
        using var pdfHandle = new SafePdfDocumentHandle();
        await LoadAndAppendHtmlBatchAsync(htmlContent, pdfHandle, RenderScale, FontSettleDelayMs, 1, CancellationToken.None);
        await WritePdfDocumentSafeAsync(pdfHandle, outputFilePath, CancellationToken.None);
    }

    /// <summary>
    /// غلاف تزامن يحمي PdfDocument من التخلص منه (Dispose) أثناء رسم صفحة جارية عند ضغط زر «إلغاء».
    /// </summary>
    private sealed class SafePdfDocumentHandle : IDisposable
    {
        private readonly object _syncLock = new();
        private readonly Android.Graphics.Pdf.PdfDocument _document = new();
        private bool _isDisposed;

        /// <summary>
        /// ينفّذ عملية رسم أو كتابة على PdfDocument بأمان تحت القفل إذا لم يُحرر ولم يُلغَ الطلب.
        /// </summary>
        public T RunUnderLock<T>(CancellationToken cancellationToken, Func<Android.Graphics.Pdf.PdfDocument, T> action)
        {
            lock (_syncLock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_isDisposed)
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                return action(_document);
            }
        }

        public void Dispose()
        {
            lock (_syncLock)
            {
                if (_isDisposed)
                {
                    return;
                }

                _isDisposed = true;
                _document.Dispose();
            }
        }
    }

    /// <summary>
    /// يرسم كل دفعة HTML (حتى 4 صفحات) في WebView مستقل ثم يدمجها في ملف PDF واحد بدون تخطي حد ارتفاع Skia.
    /// </summary>
    private static async Task ExportBatchesOnAndroidAsync(
        IReadOnlyList<string> htmlBatches,
        string outputFilePath,
        Action<int, int>? onBatchProgress,
        CancellationToken cancellationToken)
    {
        using var pdfHandle = new SafePdfDocumentHandle();
        int nextPageNumber = 1;
        int totalBatches = htmlBatches.Count;

        for (int batchIndex = 0; batchIndex < totalBatches; batchIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            onBatchProgress?.Invoke(batchIndex + 1, totalBatches);
            // نمنح أندرويد مهلة قصيرة لرسم إطار الواجهة وتحديث شاشة الانتظار قبل بدء رسم الدفعة.
            await Task.Delay(35, cancellationToken);

            nextPageNumber = await LoadAndAppendHtmlBatchAsync(
                htmlBatches[batchIndex],
                pdfHandle,
                BatchRenderScale,
                BatchFontSettleDelayMs,
                nextPageNumber,
                cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        await WritePdfDocumentSafeAsync(pdfHandle, outputFilePath, cancellationToken);
    }

    /// <summary>
    /// يحمّل دفعة HTML واحدة في WebView ويرسم صفحاتها داخل PdfDocument ثم يحرر الذاكرة فورًا حتى عند الإلغاء.
    /// </summary>
    private static async Task<int> LoadAndAppendHtmlBatchAsync(
        string htmlContent,
        SafePdfDocumentHandle pdfHandle,
        int renderScale,
        int settleDelayMs,
        int startPageNumber,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var tcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        Android.Webkit.WebView? activeWebView = null;

        await using CancellationTokenRegistration cancelRegistration = cancellationToken.Register(() =>
        {
            tcs.TrySetCanceled(cancellationToken);
            MainThread.BeginInvokeOnMainThread(() => DestroyWebViewSafely(ref activeWebView));
        });

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                tcs.TrySetCanceled(cancellationToken);
                return;
            }

            activeWebView = CreateHighDpiWebView(renderScale);
            activeWebView.SetWebViewClient(new PdfRenderWebViewClient(async loadedView =>
            {
                await RenderLoadedBatchAsync(loadedView, pdfHandle, renderScale, settleDelayMs, startPageNumber, tcs, cancellationToken);
            }));

            activeWebView.LoadDataWithBaseURL(null, htmlContent, "text/html", "UTF-8", null);
        });

        return await tcs.Task;
    }

    /// <summary>
    /// يوقف تحميل WebView ويحرره بأمان على خيط الواجهة لمنع تسريب الذاكرة عند الإلغاء أو الخطأ.
    /// </summary>
    private static void DestroyWebViewSafely(ref Android.Webkit.WebView? webView)
    {
        Android.Webkit.WebView? viewToDestroy = Interlocked.Exchange(ref webView, null);
        if (viewToDestroy is null)
        {
            return;
        }

        DestroyWebViewInstanceSafely(viewToDestroy);
    }

    private static void DestroyWebViewInstanceSafely(Android.Webkit.WebView webView)
    {
        try
        {
            webView.StopLoading();
            webView.SetWebViewClient(null!);
            webView.Destroy();
            webView.Dispose();
        }
        catch (ObjectDisposedException)
        {
            // تم تحرير WebView مسبقًا عند الإلغاء.
        }
    }

    /// <summary>
    /// ينشئ WebView مهيأً للرسم البرمجي بدقة محددة ومطابقًا لعرض صفحة A4.
    /// </summary>
    private static Android.Webkit.WebView CreateHighDpiWebView(int renderScale)
    {
        Android.Webkit.WebView.EnableSlowWholeDocumentDraw();
        Android.Content.Context context = Platform.CurrentActivity ?? Android.App.Application.Context;

        var webView = new Android.Webkit.WebView(context);
        webView.SetLayerType(Android.Views.LayerType.Software, null);
        webView.Settings.JavaScriptEnabled = false;
        webView.Settings.LoadWithOverviewMode = false;
        webView.Settings.UseWideViewPort = false;
        webView.Settings.TextZoom = StandardTextZoomPercent;
        webView.SetInitialScale(renderScale * 100);

        LayoutWebView(webView, A4CssWidth * renderScale, A4CssHeight * renderScale);
        return webView;
    }

    /// <summary>
    /// ينتظر استقرار الخطوط بعد اكتمال تحميل الدفعة ثم يرسم صفحاتها تحت قفل PdfDocument ويحرر موارد WebView.
    /// </summary>
    private static async Task RenderLoadedBatchAsync(
        Android.Webkit.WebView loadedView,
        SafePdfDocumentHandle pdfHandle,
        int renderScale,
        int settleDelayMs,
        int startPageNumber,
        TaskCompletionSource<int> tcs,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(settleDelayMs, cancellationToken);
            int nextPageNumber = startPageNumber;

            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                try
                {
                    nextPageNumber = pdfHandle.RunUnderLock(
                        cancellationToken,
                        doc => RenderWebViewPagesIntoDocument(loadedView, doc, renderScale, startPageNumber));
                }
                finally
                {
                    DestroyWebViewInstanceSafely(loadedView);
                }
            });

            tcs.TrySetResult(nextPageNumber);
        }
        catch (OperationCanceledException)
        {
            await MainThread.InvokeOnMainThreadAsync(() => DestroyWebViewInstanceSafely(loadedView));
            tcs.TrySetCanceled(cancellationToken);
        }
        catch (Exception ex)
        {
            await MainThread.InvokeOnMainThreadAsync(() => DestroyWebViewInstanceSafely(loadedView));
            tcs.TrySetException(ex);
        }
    }

    /// <summary>
    /// يكتب PdfDocument إلى القرص بأمان تحت قفل التزامن على خيط خلفي.
    /// </summary>
    private static Task WritePdfDocumentSafeAsync(
        SafePdfDocumentHandle pdfHandle,
        string outputFilePath,
        CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            pdfHandle.RunUnderLock(cancellationToken, doc =>
            {
                using FileStream outputStream = File.Create(outputFilePath);
                doc.WriteTo(outputStream);
                outputStream.Flush();
                return true;
            });
        }, cancellationToken);
    }

    /// <summary>
    /// يقيس ارتفاع الدفعة الحالية ويرسم صفحاتها داخل PdfDocument ويرجع رقم الصفحة التالية.
    /// </summary>
    private static int RenderWebViewPagesIntoDocument(
        Android.Webkit.WebView webView,
        Android.Graphics.Pdf.PdfDocument pdfDocument,
        int renderScale,
        int startPageNumber)
    {
        int pageWidthPx = A4CssWidth * renderScale;
        int pageHeightPx = A4CssHeight * renderScale;
        int measuredContentHeightPx = webView.ContentHeight * renderScale;
        int totalHeightPx = Math.Max(pageHeightPx, measuredContentHeightPx);

        LayoutWebView(webView, pageWidthPx, totalHeightPx);

        int effectiveHeightPx = Math.Max(1, totalHeightPx - PageHeightRoundingTolerancePx);
        int pageCount = Math.Max(1, (int)Math.Ceiling((double)effectiveHeightPx / pageHeightPx));
        float canvasScale = (float)A4WidthPoints / pageWidthPx;

        for (int pageIndex = 0; pageIndex < pageCount; pageIndex++)
        {
            DrawPdfPage(pdfDocument, webView, pageIndex, startPageNumber + pageIndex, pageHeightPx, canvasScale);
        }

        return startPageNumber + pageCount;
    }

    /// <summary>
    /// يكتب مستند PdfDocument النهائي إلى الملف على خيط خلفي لتجنب تجمّد الواجهة أثناء الحفظ.
    /// </summary>
    private static Task WritePdfDocumentAsync(
        Android.Graphics.Pdf.PdfDocument pdfDocument,
        string outputFilePath,
        CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using FileStream outputStream = File.Create(outputFilePath);
            pdfDocument.WriteTo(outputStream);
        }, cancellationToken);
    }

    /// <summary>
    /// يرسم صفحة A4 واحدة عالية الدقة داخل مستند PdfDocument بعد ضبط مقياس التحويل والإزاحة الرأسية.
    /// </summary>
    private static void DrawPdfPage(
        Android.Graphics.Pdf.PdfDocument pdfDocument,
        Android.Webkit.WebView webView,
        int localPageIndex,
        int documentPageNumber,
        int pageHeightPx,
        float canvasScale)
    {
        var pageInfo = new Android.Graphics.Pdf.PdfDocument.PageInfo.Builder(
            A4WidthPoints, A4HeightPoints, documentPageNumber).Create();

        Android.Graphics.Pdf.PdfDocument.Page? page = pdfDocument.StartPage(pageInfo);
        if (page?.Canvas is null)
        {
            return;
        }

        page.Canvas.Save();
        page.Canvas.Scale(canvasScale, canvasScale);
        page.Canvas.Translate(0, -localPageIndex * pageHeightPx);
        webView.Draw(page.Canvas);
        page.Canvas.Restore();

        pdfDocument.FinishPage(page);
    }

    /// <summary>
    /// يحفظ ملف PDF مباشرة في مجلد التنزيلات (Downloads) على أندرويد باستخدام MediaStore على Android 10+
    /// أو مجلد Downloads العام على الإصدارات الأقدم.
    /// </summary>
    private static Task<string> SaveToAndroidDownloadsAsync(
        string sourceFilePath,
        string fileName,
        string mimeType,
        string? replaceExistingPrefix)
    {
        return Task.Run(() =>
        {
            Android.Content.Context context = Platform.CurrentActivity ?? Android.App.Application.Context;

            if (OperatingSystem.IsAndroidVersionAtLeast(29))
            {
                Android.Content.ContentResolver? resolver = context.ContentResolver;
                if (resolver is null)
                {
                    throw new IOException("تعذّر الوصول إلى مخزن التنزيلات.");
                }

                if (!string.IsNullOrWhiteSpace(replaceExistingPrefix))
                {
                    DeleteExistingAndroidDownloadsByPrefix(resolver, replaceExistingPrefix);
                }

                var values = new Android.Content.ContentValues();
                values.Put(Android.Provider.MediaStore.IMediaColumns.DisplayName, fileName);
                values.Put(Android.Provider.MediaStore.IMediaColumns.MimeType, mimeType);
                values.Put(
                    Android.Provider.MediaStore.IMediaColumns.RelativePath,
                    Android.OS.Environment.DirectoryDownloads + "/AmanAlDoyoon");

                Android.Net.Uri? uri = resolver.Insert(Android.Provider.MediaStore.Downloads.ExternalContentUri, values);
                if (uri is null)
                {
                    throw new IOException("تعذّر إنشاء الملف في مجلد التنزيلات.");
                }

                using Stream? destStream = resolver.OpenOutputStream(uri);
                if (destStream is null)
                {
                    throw new IOException("تعذّر فتح مسار الحفظ في مجلد التنزيلات.");
                }

                using FileStream sourceStream = File.OpenRead(sourceFilePath);
                sourceStream.CopyTo(destStream);
                return $"Downloads/AmanAlDoyoon/{fileName}";
            }

            string? downloadsDir = Android.OS.Environment.GetExternalStoragePublicDirectory(
                Android.OS.Environment.DirectoryDownloads)?.AbsolutePath;
            string targetDir = Path.Combine(downloadsDir ?? FileSystem.AppDataDirectory, "AmanAlDoyoon");
            Directory.CreateDirectory(targetDir);

            if (!string.IsNullOrWhiteSpace(replaceExistingPrefix))
            {
                DeleteExistingFilesByPrefix(targetDir, replaceExistingPrefix);
            }

            string targetPath = Path.Combine(targetDir, fileName);
            File.Copy(sourceFilePath, targetPath, overwrite: true);
            return targetPath;
        });
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android29.0")]
    private static void DeleteExistingAndroidDownloadsByPrefix(
        Android.Content.ContentResolver resolver,
        string prefix)
    {
        try
        {
            string selection = $"{Android.Provider.MediaStore.IMediaColumns.DisplayName} LIKE ? AND {Android.Provider.MediaStore.IMediaColumns.RelativePath} LIKE ?";
            string[] selectionArgs = [$"{prefix}%", "%AmanAlDoyoon%"];
            string[] projection = [Android.Provider.IBaseColumns.Id];

            using Android.Database.ICursor? cursor = resolver.Query(
                Android.Provider.MediaStore.Downloads.ExternalContentUri,
                projection,
                selection,
                selectionArgs,
                null);

            if (cursor is null)
            {
                return;
            }

            int idColumn = cursor.GetColumnIndex(Android.Provider.IBaseColumns.Id);
            if (idColumn < 0)
            {
                return;
            }

            while (cursor.MoveToNext())
            {
                long id = cursor.GetLong(idColumn);
                Android.Net.Uri itemUri = Android.Content.ContentUris.WithAppendedId(
                    Android.Provider.MediaStore.Downloads.ExternalContentUri,
                    id);
                try
                {
                    resolver.Delete(itemUri, null, null);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"تعذّر حذف النسخة السابقة من MediaStore: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"تعذّر البحث عن النسخ السابقة في MediaStore: {ex.Message}");
        }
    }

    private static void DeleteExistingFilesByPrefix(string directory, string prefix)
    {
        try
        {
            foreach (string existing in Directory.GetFiles(directory, $"{prefix}*"))
            {
                File.Delete(existing);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"تعذّر حذف النسخة السابقة: {ex.Message}");
        }
    }

    /// <summary>
    /// يفتح منتقي المجلدات الرسمي في أندرويد (ACTION_OPEN_DOCUMENT_TREE) ثم ينسخ جميع ملفات PDF داخله.
    /// </summary>
    private static async Task<int> SavePdfsToAndroidChosenFolderAsync(
        IReadOnlyList<(string SourcePath, string FileName)> files)
    {
        Android.App.Activity? activity = Platform.CurrentActivity;
        if (activity is null)
        {
            throw new InvalidOperationException("تعذّر الوصول للنشاط الحالي لفتح منتقي المجلدات.");
        }

        _folderPickerTcs?.TrySetResult(null);
        var pickerTcs = new TaskCompletionSource<Android.Net.Uri?>();
        _folderPickerTcs = pickerTcs;

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            using var intent = new Android.Content.Intent(Android.Content.Intent.ActionOpenDocumentTree);
            intent.AddFlags(
                Android.Content.ActivityFlags.GrantReadUriPermission |
                Android.Content.ActivityFlags.GrantWriteUriPermission |
                Android.Content.ActivityFlags.GrantPersistableUriPermission);
            activity.StartActivityForResult(intent, RequestCodePickFolder);
        });

        Android.Net.Uri? treeUri = await pickerTcs.Task;
        if (treeUri is null)
        {
            return 0;
        }

        return await Task.Run(() => WriteFilesToAndroidDocumentTree(activity, treeUri, files));
    }

    private static int WriteFilesToAndroidDocumentTree(
        Android.Content.Context context,
        Android.Net.Uri treeUri,
        IReadOnlyList<(string SourcePath, string FileName)> files)
    {
        Android.Content.ContentResolver? resolver = context.ContentResolver;
        string? treeDocId = Android.Provider.DocumentsContract.GetTreeDocumentId(treeUri);
        if (resolver is null || string.IsNullOrEmpty(treeDocId))
        {
            throw new IOException("تعذّر الوصول إلى المجلد المختار.");
        }

        Android.Net.Uri? parentDocUri = Android.Provider.DocumentsContract.BuildDocumentUriUsingTree(treeUri, treeDocId);
        if (parentDocUri is null)
        {
            throw new IOException("تعذّر تجهيز مسار المجلد المختار.");
        }

        int savedCount = 0;
        foreach ((string sourcePath, string fileName) in files)
        {
            if (!File.Exists(sourcePath))
            {
                continue;
            }

            Android.Net.Uri? createdUri = Android.Provider.DocumentsContract.CreateDocument(
                resolver,
                parentDocUri,
                "application/pdf",
                fileName);

            if (createdUri is null)
            {
                continue;
            }

            using Stream? destStream = resolver.OpenOutputStream(createdUri);
            if (destStream is null)
            {
                continue;
            }

            using FileStream sourceStream = File.OpenRead(sourcePath);
            sourceStream.CopyTo(destStream);
            savedCount++;
        }

        return savedCount;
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

    private static Task<string> SaveToWindowsDownloadsAsync(
        string sourceFilePath,
        string fileName,
        string? replaceExistingPrefix)
    {
        return Task.Run(() =>
        {
            string downloadsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads",
                "AmanAlDoyoon");
            Directory.CreateDirectory(downloadsDir);

            if (!string.IsNullOrWhiteSpace(replaceExistingPrefix))
            {
                foreach (string existing in Directory.GetFiles(downloadsDir, $"{replaceExistingPrefix}*"))
                {
                    File.Delete(existing);
                }
            }

            string targetPath = Path.Combine(downloadsDir, fileName);
            File.Copy(sourceFilePath, targetPath, overwrite: true);
            return targetPath;
        });
    }

    private static async Task<int> SavePdfsToWindowsChosenFolderAsync(
        IReadOnlyList<(string SourcePath, string FileName)> files)
    {
        Windows.Storage.StorageFolder? folder = await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var picker = new Windows.Storage.Pickers.FolderPicker
            {
                SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.Downloads
            };
            picker.FileTypeFilter.Add("*");

            object? nativeWindow = Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView;
            if (nativeWindow is Microsoft.UI.Xaml.Window mauiWinUiWindow)
            {
                nint hwnd = WinRT.Interop.WindowNative.GetWindowHandle(mauiWinUiWindow);
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
            }

            return await picker.PickSingleFolderAsync();
        });

        if (folder is null || string.IsNullOrEmpty(folder.Path))
        {
            return 0;
        }

        return await Task.Run(() =>
        {
            int savedCount = 0;
            foreach ((string sourcePath, string fileName) in files)
            {
                if (!File.Exists(sourcePath))
                {
                    continue;
                }

                string targetPath = Path.Combine(folder.Path, fileName);
                File.Copy(sourcePath, targetPath, overwrite: true);
                savedCount++;
            }

            return savedCount;
        });
    }
#endif
}
