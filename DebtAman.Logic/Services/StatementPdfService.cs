using System.Globalization;
using System.Net;
using System.Text;
using DebtAman.Data.Models;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Models;

namespace DebtAman.Logic.Services;

/// <summary>
/// خدمة طبقة المنطق المسؤولة عن بناء مستند HTML/CSS عربي (RTL) مقسّم إلى صفحات A4 دقيقة
/// بحيث تحتوي كل صفحة على الرأس (الشعار واسم المتجر) ورأس جدول الحركات والتذييل مع ترقيم الصفحات،
/// وتحتوي الصفحة الأولى فقط على بيانات العميل وفترة الكشف، والصفحة الأخيرة على ملخص الإجماليات.
/// </summary>
public class StatementPdfService
{
    private static string CurrencySuffix => CurrencyHelper.Symbol;

    // بيانات الترويج والتواصل الخاصة بالتطبيق في رأس كشف الحساب (الرابط، رقم التواصل، ومسار باركود QR متجهي).
    private const string AppWebsiteUrl = "https://debtaman.com/";
    private const string AppContactPhone = "736664065";
    private const string AppWebsiteQrPath = "M0,0 h7 v1 h-7 zM10,0 h2 v1 h-2 zM14,0 h2 v1 h-2 zM18,0 h7 v1 h-7 zM0,1 h1 v1 h-1 zM6,1 h1 v1 h-1 zM8,1 h1 v1 h-1 zM12,1 h1 v1 h-1 zM15,1 h1 v1 h-1 zM18,1 h1 v1 h-1 zM24,1 h1 v1 h-1 zM0,2 h1 v1 h-1 zM2,2 h3 v1 h-3 zM6,2 h1 v1 h-1 zM9,2 h1 v1 h-1 zM11,2 h1 v1 h-1 zM15,2 h1 v1 h-1 zM18,2 h1 v1 h-1 zM20,2 h3 v1 h-3 zM24,2 h1 v1 h-1 zM0,3 h1 v1 h-1 zM2,3 h3 v1 h-3 zM6,3 h1 v1 h-1 zM9,3 h3 v1 h-3 zM14,3 h1 v1 h-1 zM18,3 h1 v1 h-1 zM20,3 h3 v1 h-3 zM24,3 h1 v1 h-1 zM0,4 h1 v1 h-1 zM2,4 h3 v1 h-3 zM6,4 h1 v1 h-1 zM8,4 h1 v1 h-1 zM11,4 h1 v1 h-1 zM13,4 h4 v1 h-4 zM18,4 h1 v1 h-1 zM20,4 h3 v1 h-3 zM24,4 h1 v1 h-1 zM0,5 h1 v1 h-1 zM6,5 h1 v1 h-1 zM9,5 h2 v1 h-2 zM12,5 h1 v1 h-1 zM14,5 h2 v1 h-2 zM18,5 h1 v1 h-1 zM24,5 h1 v1 h-1 zM0,6 h7 v1 h-7 zM8,6 h1 v1 h-1 zM10,6 h1 v1 h-1 zM12,6 h1 v1 h-1 zM14,6 h1 v1 h-1 zM16,6 h1 v1 h-1 zM18,6 h7 v1 h-7 zM9,7 h2 v1 h-2 zM13,7 h2 v1 h-2 zM16,7 h1 v1 h-1 zM0,8 h1 v1 h-1 zM2,8 h1 v1 h-1 zM4,8 h1 v1 h-1 zM6,8 h1 v1 h-1 zM12,8 h2 v1 h-2 zM15,8 h2 v1 h-2 zM20,8 h1 v1 h-1 zM23,8 h1 v1 h-1 zM0,9 h1 v1 h-1 zM3,9 h1 v1 h-1 zM5,9 h1 v1 h-1 zM9,9 h1 v1 h-1 zM11,9 h2 v1 h-2 zM16,9 h3 v1 h-3 zM24,9 h1 v1 h-1 zM5,10 h2 v1 h-2 zM9,10 h4 v1 h-4 zM17,10 h2 v1 h-2 zM20,10 h1 v1 h-1 zM22,10 h3 v1 h-3 zM0,11 h1 v1 h-1 zM4,11 h2 v1 h-2 zM7,11 h2 v1 h-2 zM12,11 h4 v1 h-4 zM23,11 h1 v1 h-1 zM0,12 h2 v1 h-2 zM3,12 h1 v1 h-1 zM5,12 h2 v1 h-2 zM8,12 h1 v1 h-1 zM12,12 h3 v1 h-3 zM16,12 h3 v1 h-3 zM21,12 h1 v1 h-1 zM23,12 h2 v1 h-2 zM2,13 h1 v1 h-1 zM8,13 h1 v1 h-1 zM10,13 h3 v1 h-3 zM16,13 h3 v1 h-3 zM21,13 h1 v1 h-1 zM24,13 h1 v1 h-1 zM0,14 h1 v1 h-1 zM2,14 h1 v1 h-1 zM5,14 h3 v1 h-3 zM9,14 h5 v1 h-5 zM18,14 h2 v1 h-2 zM22,14 h3 v1 h-3 zM1,15 h1 v1 h-1 zM4,15 h2 v1 h-2 zM7,15 h3 v1 h-3 zM12,15 h7 v1 h-7 zM20,15 h1 v1 h-1 zM23,15 h1 v1 h-1 zM0,16 h1 v1 h-1 zM2,16 h3 v1 h-3 zM6,16 h3 v1 h-3 zM10,16 h2 v1 h-2 zM14,16 h8 v1 h-8 zM8,17 h2 v1 h-2 zM11,17 h1 v1 h-1 zM15,17 h2 v1 h-2 zM20,17 h2 v1 h-2 zM23,17 h2 v1 h-2 zM0,18 h7 v1 h-7 zM13,18 h1 v1 h-1 zM15,18 h2 v1 h-2 zM18,18 h1 v1 h-1 zM20,18 h2 v1 h-2 zM23,18 h2 v1 h-2 zM0,19 h1 v1 h-1 zM6,19 h1 v1 h-1 zM10,19 h2 v1 h-2 zM16,19 h1 v1 h-1 zM20,19 h2 v1 h-2 zM0,20 h1 v1 h-1 zM2,20 h3 v1 h-3 zM6,20 h1 v1 h-1 zM8,20 h1 v1 h-1 zM10,20 h1 v1 h-1 zM12,20 h1 v1 h-1 zM16,20 h6 v1 h-6 zM23,20 h2 v1 h-2 zM0,21 h1 v1 h-1 zM2,21 h3 v1 h-3 zM6,21 h1 v1 h-1 zM11,21 h3 v1 h-3 zM19,21 h4 v1 h-4 zM0,22 h1 v1 h-1 zM2,22 h3 v1 h-3 zM6,22 h1 v1 h-1 zM8,22 h1 v1 h-1 zM10,22 h3 v1 h-3 zM14,22 h1 v1 h-1 zM16,22 h2 v1 h-2 zM20,22 h1 v1 h-1 zM24,22 h1 v1 h-1 zM0,23 h1 v1 h-1 zM6,23 h1 v1 h-1 zM9,23 h1 v1 h-1 zM12,23 h5 v1 h-5 zM20,23 h2 v1 h-2 zM23,23 h1 v1 h-1 zM0,24 h7 v1 h-7 zM8,24 h2 v1 h-2 zM11,24 h1 v1 h-1 zM14,24 h3 v1 h-3 zM18,24 h2 v1 h-2 zM23,24 h2 v1 h-2 z";

    // عدد الصفوف المحسوب بدقة لكل صفحة A4 لضمان عدم قص أي صف أو خروج الملخص عن الصفحة.
    private const int MaxRowsSinglePageWithSummary = 11;
    private const int MaxRowsFirstPageNoSummary = 12;
    private const int MaxRowsMiddlePageNoSummary = 16;
    private const int MaxRowsLastPageWithSummary = 13;

    // الحد الأقصى لعدد الحركات في ملف PDF واحد (12 + 5×16 + 13 = 105 حركة = 7 صفحات كحد أقصى)
    // لضمان البقاء دائمًا تحت حد 10 صفحات في PdfDocument على أندرويد بدون أي صفحات فارغة.
    private const int MaxTransactionsPerPdfFile = 105;

    // عدد الصفحات في كل دفعة WebView واحدة على أندرويد (لتفادي حد ارتفاع Skia 32,767px).
    private const int PagesPerHtmlBatch = 4;

    /// <summary>
    /// يبني نص HTML الكامل لكشف حساب العميل مقسمًا إلى صفحات A4 جاهزة للتحويل إلى PDF على أندرويد وويندوز.
    /// </summary>
    public string BuildStatementHtml(StatementPdfData data, string? cairoRegularBase64 = null, string? cairoBoldBase64 = null)
    {
        List<StatementRowEntry> allRows = BuildRowsWithRunningBalance(data.Transactions, data.IsUnpaidOnly);
        List<List<StatementRowEntry>> pages = PaginateRows(allRows);
        string logoDataUri = BuildLogoDataUri(data.LogoBytes);

        return BuildHtmlDocumentForPages(data, logoDataUri, pages, cairoRegularBase64, cairoBoldBase64, partTitleSuffix: null);
    }

    /// <summary>
    /// يقسّم كشف حساب العميل تلقائيًا إلى ملفات PDF مستقلة بحد أقصى 7 صفحات (105 حركة) لكل ملف،
    /// مع الحفاظ على استمرارية الرصيد التراكمي وتقسيم كل ملف إلى دفعات WebView (حتى 4 صفحات للدفعة).
    /// </summary>
    public List<StatementPdfPart> BuildStatementParts(
        StatementPdfData data,
        string safeCustomerName,
        string? cairoRegularBase64 = null,
        string? cairoBoldBase64 = null)
    {
        List<StatementRowEntry> allRows = BuildRowsWithRunningBalance(data.Transactions, data.IsUnpaidOnly);
        string logoDataUri = BuildLogoDataUri(data.LogoBytes);
        string timestamp = data.GeneratedAt.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);

        // نقسّم الصفوف إلى شرائح لا تتجاوز 105 حركة لكل ملف (حتى 7 صفحات كحد أقصى).
        List<(int StartIndex, List<StatementRowEntry> Rows)> chunks = SplitRowsIntoFileChunks(allRows);
        int totalParts = chunks.Count;
        var parts = new List<StatementPdfPart>(totalParts);

        for (int i = 0; i < totalParts; i++)
        {
            int partNumber = i + 1;
            (int startIndex, List<StatementRowEntry> partRows) = chunks[i];
            parts.Add(BuildSingleStatementPart(
                data,
                safeCustomerName,
                timestamp,
                logoDataUri,
                cairoRegularBase64,
                cairoBoldBase64,
                partNumber,
                totalParts,
                startIndex,
                partRows));
        }

        return parts;
    }

    private static List<(int StartIndex, List<StatementRowEntry> Rows)> SplitRowsIntoFileChunks(List<StatementRowEntry> allRows)
    {
        if (allRows.Count == 0)
        {
            return [(0, new List<StatementRowEntry>())];
        }

        var chunks = new List<(int, List<StatementRowEntry>)>();
        for (int index = 0; index < allRows.Count; index += MaxTransactionsPerPdfFile)
        {
            int take = Math.Min(MaxTransactionsPerPdfFile, allRows.Count - index);
            chunks.Add((index, allRows.GetRange(index, take)));
        }

        return chunks;
    }

    private static StatementPdfPart BuildSingleStatementPart(
        StatementPdfData data,
        string safeCustomerName,
        string timestamp,
        string logoDataUri,
        string? cairoRegularBase64,
        string? cairoBoldBase64,
        int partNumber,
        int totalParts,
        int startIndex,
        List<StatementRowEntry> partRows)
    {
        List<List<StatementRowEntry>> pages = PaginateRows(partRows);
        StatementPdfData partData = BuildPartSummaryData(data, partRows, totalParts);
        string? titleSuffix = totalParts > 1 ? $" — الجزء {partNumber} من {totalParts}" : null;

        // نبني دفعات WebView (كل دفعة حتى 4 صفحات) للرسم الآمن على أندرويد.
        List<string> htmlBatches = BuildHtmlBatchesForPages(
            partData, logoDataUri, pages, cairoRegularBase64, cairoBoldBase64, titleSuffix);
        string fullHtml = BuildHtmlDocumentForPages(
            partData, logoDataUri, pages, cairoRegularBase64, cairoBoldBase64, titleSuffix);

        int fromNumber = partRows.Count > 0 ? startIndex + 1 : 0;
        int toNumber = startIndex + partRows.Count;
        string displayTitle = totalParts > 1 ? $"كشف الحساب — الجزء {partNumber}" : AccountTypeLabels.StatementTitle(data.AccountType);
        string subtitle = partRows.Count > 0
            ? $"{partRows.Count} حركة ({fromNumber} – {toNumber}) • {pages.Count} صفحات"
            : "لا توجد حركات في هذه الفترة";
        string fileName = totalParts > 1
            ? $"كشف_حساب_{safeCustomerName}_الجزء_{partNumber}_{timestamp}.pdf"
            : $"كشف_حساب_{safeCustomerName}_{timestamp}.pdf";

        return new StatementPdfPart
        {
            PartNumber = partNumber,
            TotalParts = totalParts,
            PageCount = pages.Count,
            DisplayTitle = displayTitle,
            Subtitle = subtitle,
            SuggestedFileName = fileName,
            HtmlBatches = htmlBatches,
            FullHtml = fullHtml
        };
    }

    private static StatementPdfData BuildPartSummaryData(
        StatementPdfData source,
        List<StatementRowEntry> partRows,
        int totalParts)
    {
        if (totalParts <= 1)
        {
            return source;
        }

        decimal partInvoices = partRows.Where(r => r.IsInvoice).Sum(r => r.Item.Amount);
        decimal partPayments = source.IsUnpaidOnly
            ? partRows.Where(r => r.IsInvoice).Sum(r => r.Item.SettledAmount)
            : partRows.Where(r => !r.IsInvoice).Sum(r => r.Item.Amount);
        decimal endingBalance = partRows.Count > 0 ? partRows[^1].RunningBalance : source.NetBalance;

        return new StatementPdfData
        {
            StoreName = source.StoreName,
            StorePhone = source.StorePhone,
            CustomerName = source.CustomerName,
            CustomerPhone = source.CustomerPhone,
            AccountType = source.AccountType,
            PeriodFromText = source.PeriodFromText,
            PeriodToText = source.PeriodToText,
            IsUnpaidOnly = source.IsUnpaidOnly,
            GeneratedAt = source.GeneratedAt,
            Transactions = source.Transactions,
            TotalInvoices = partInvoices,
            TotalPayments = partPayments,
            NetBalance = endingBalance,
            LogoBytes = source.LogoBytes,
            DetailedInvoiceSummaries = source.DetailedInvoiceSummaries
        };
    }

    private static List<string> BuildHtmlBatchesForPages(
        StatementPdfData data,
        string logoDataUri,
        List<List<StatementRowEntry>> pages,
        string? cairoRegularBase64,
        string? cairoBoldBase64,
        string? partTitleSuffix)
    {
        int totalPages = pages.Count;
        var batches = new List<string>();

        for (int start = 0; start < totalPages; start += PagesPerHtmlBatch)
        {
            int count = Math.Min(PagesPerHtmlBatch, totalPages - start);
            var sb = CreateDocumentHeaderBuilder(cairoRegularBase64, cairoBoldBase64);

            for (int offset = 0; offset < count; offset++)
            {
                int pageIndex = start + offset;
                bool isFirstPage = pageIndex == 0;
                bool isLastPage = pageIndex == totalPages - 1;
                AppendPageHtml(sb, data, logoDataUri, pages[pageIndex], pageIndex + 1, totalPages, isFirstPage, isLastPage, partTitleSuffix);
            }

            sb.AppendLine("</body></html>");
            batches.Add(sb.ToString());
        }

        return batches;
    }

    private static string BuildHtmlDocumentForPages(
        StatementPdfData data,
        string logoDataUri,
        List<List<StatementRowEntry>> pages,
        string? cairoRegularBase64,
        string? cairoBoldBase64,
        string? partTitleSuffix)
    {
        int totalPages = pages.Count;
        var sb = CreateDocumentHeaderBuilder(cairoRegularBase64, cairoBoldBase64);

        for (int pageIndex = 0; pageIndex < totalPages; pageIndex++)
        {
            bool isFirstPage = pageIndex == 0;
            bool isLastPage = pageIndex == totalPages - 1;
            AppendPageHtml(sb, data, logoDataUri, pages[pageIndex], pageIndex + 1, totalPages, isFirstPage, isLastPage, partTitleSuffix);
        }

        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    private static StringBuilder CreateDocumentHeaderBuilder(string? cairoRegularBase64, string? cairoBoldBase64)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"ar\" dir=\"rtl\">");
        sb.AppendLine("<head>");
        sb.AppendLine("<meta charset=\"utf-8\" />");
        sb.AppendLine("<style>");
        AppendFontFaces(sb, cairoRegularBase64, cairoBoldBase64);
        AppendStyles(sb);
        sb.AppendLine("</style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");
        return sb;
    }

    private static string BuildLogoDataUri(byte[]? logoBytes)
    {
        return logoBytes is { Length: > 0 }
            ? $"data:image/png;base64,{Convert.ToBase64String(logoBytes)}"
            : string.Empty;
    }

    /// <summary>
    /// يحسب الرصيد التراكمي لكل حركة بالترتيب من الأقدم للأحدث قبل تقسيم الصفحات.
    /// في وضع «الفواتير غير المسددة فقط» يضيف المتبقي الفعلي من كل فاتورة (القيمة − المسدّد جزئيًا).
    /// </summary>
    private static List<StatementRowEntry> BuildRowsWithRunningBalance(List<TransactionItem> transactions, bool isUnpaidOnly)
    {
        var rows = new List<StatementRowEntry>(transactions.Count);
        decimal runningBalance = 0m;

        foreach (TransactionItem item in transactions)
        {
            bool isInvoice = item.Type == TransactionType.Invoice;
            if (isUnpaidOnly && isInvoice)
            {
                runningBalance += Math.Max(0m, item.Amount - item.SettledAmount);
            }
            else
            {
                runningBalance += isInvoice ? item.Amount : -item.Amount;
            }

            rows.Add(new StatementRowEntry(item, isInvoice, runningBalance));
        }

        return rows;
    }

    /// <summary>
    /// يقسّم صفوف الحركات على صفحات A4 بدقة بحيث لا يفيض أي صف ولا ينفصل الملخص عن آخر صفحة.
    /// </summary>
    private static List<List<StatementRowEntry>> PaginateRows(List<StatementRowEntry> allRows)
    {
        if (allRows.Count <= MaxRowsSinglePageWithSummary)
        {
            return new List<List<StatementRowEntry>> { allRows };
        }

        var pages = new List<List<StatementRowEntry>>();

        // الصفحة الأولى: نأخذ حتى 12 صفًا (ونترك صفًا واحدًا على الأقل للصفحة التالية).
        int firstPageTake = Math.Min(MaxRowsFirstPageNoSummary, allRows.Count - 1);
        pages.Add(allRows.GetRange(0, firstPageTake));

        int index = firstPageTake;
        while (index < allRows.Count)
        {
            int remaining = allRows.Count - index;
            if (remaining <= MaxRowsLastPageWithSummary)
            {
                pages.Add(allRows.GetRange(index, remaining));
                break;
            }

            // إذا بقي أكثر من 13 صفًا، نأخذ صفحة وسطى كاملة (حتى 16 صفًا) ونترك صفًا على الأقل للأخيرة.
            int take = Math.Min(MaxRowsMiddlePageNoSummary, remaining - 1);
            pages.Add(allRows.GetRange(index, take));
            index += take;
        }

        return pages;
    }

    /// <summary>
    /// يبني صفحة A4 واحدة كاملة (الرأس + المحتوى المخصص لرقم الصفحة + التذييل المثبّت بالأسفل).
    /// </summary>
    private static void AppendPageHtml(
        StringBuilder sb,
        StatementPdfData data,
        string logoDataUri,
        List<StatementRowEntry> pageRows,
        int pageNumber,
        int totalPages,
        bool isFirstPage,
        bool isLastPage,
        string? partTitleSuffix = null)
    {
        string pageClass = isLastPage ? "pdf-page last-page" : "pdf-page";
        sb.AppendLine($"<div class=\"{pageClass}\">");
        sb.AppendLine("  <div class=\"page-body\">");

        // 1. الرأس الثابت في كل صفحة (اسم المتجر ورقمه + شعار أمان الديون).
        AppendTopHeader(sb, data, logoDataUri);

        // 2. في الصفحة الأولى فقط: شريط «كشف حساب» + بطاقتي بيانات العميل وفترة الكشف + عنوان الحركات.
        if (isFirstPage)
        {
            AppendFirstPageIntro(sb, data, partTitleSuffix);
        }

        // 3. جدول الحركات (مع تكرار أسماء الأعمدة في بداية كل صفحة).
        AppendTransactionsTable(sb, pageRows, data.DetailedInvoiceSummaries, isFirstPage, data.AccountType, data.IsUnpaidOnly);

        // 4. في الصفحة الأخيرة فقط: بطاقة الملخص الختامي (إجمالي الفواتير والسداد والرصيد المستحق).
        if (isLastPage)
        {
            AppendSummaryCard(sb, data);
        }

        sb.AppendLine("  </div>");

        // 5. التذييل الثابت أسفل كل صفحة مع رقم الصفحة الحالي وإجمالي الصفحات.
        AppendFooter(sb, pageNumber, totalPages);
        sb.AppendLine("</div>");
    }

    private static void AppendTopHeader(StringBuilder sb, StatementPdfData data, string logoDataUri)
    {
        sb.AppendLine("    <div class=\"top-header\">");
        sb.AppendLine("      <div class=\"store-info\">");
        sb.AppendLine("        <div class=\"store-caption\">بيانات المنشأة</div>");
        sb.AppendLine($"        <div class=\"store-name\">{Escape(data.StoreName)}</div>");
        if (!string.IsNullOrWhiteSpace(data.StorePhone))
        {
            sb.AppendLine($"        <div class=\"store-phone\">رقم التواصل: {Escape(data.StorePhone)}</div>");
        }
        sb.AppendLine("      </div>");

        sb.AppendLine("      <div class=\"app-promo-box\">");
        sb.AppendLine($"        <svg class=\"app-qr-svg\" viewBox=\"-2 -2 29 29\" shape-rendering=\"crispEdges\" xmlns=\"http://www.w3.org/2000/svg\"><rect x=\"-2\" y=\"-2\" width=\"29\" height=\"29\" fill=\"#FFFFFF\"/><path d=\"{AppWebsiteQrPath}\" fill=\"#001D37\"/></svg>");
        sb.AppendLine("        <div class=\"app-promo-text\">");
        sb.AppendLine("          <div class=\"app-promo-title\">حمّل التطبيق</div>");
        sb.AppendLine($"          <div class=\"app-promo-meta\">للتواصل: <span class=\"ltr-inline\">{AppContactPhone}</span></div>");
        sb.AppendLine($"          <div class=\"app-promo-link\">{AppWebsiteUrl}</div>");
        sb.AppendLine("        </div>");
        sb.AppendLine("      </div>");

        sb.AppendLine("      <div class=\"brand-box\">");
        sb.AppendLine("        <div>");
        sb.AppendLine("          <div class=\"brand-title\">أمان الديون</div>");
        sb.AppendLine("          <div class=\"brand-sub\">أهلاً بكم — دقة وأمان في متابعة حساباتكم</div>");
        sb.AppendLine("        </div>");
        if (!string.IsNullOrEmpty(logoDataUri))
        {
            sb.AppendLine($"        <img class=\"brand-logo\" src=\"{logoDataUri}\" alt=\"logo\" />");
        }
        sb.AppendLine("      </div>");
        sb.AppendLine("    </div>");
    }

    private static void AppendFirstPageIntro(StringBuilder sb, StatementPdfData data, string? partTitleSuffix = null)
    {
        string bannerTitle = string.IsNullOrEmpty(partTitleSuffix)
            ? "كشف حساب"
            : $"كشف حساب{Escape(partTitleSuffix)}";

        // الشريط الكحلي الرئيسي.
        sb.AppendLine("    <div class=\"banner\">");
        sb.AppendLine($"      <div class=\"banner-title\">{bannerTitle}</div>");
        sb.AppendLine($"      <div class=\"banner-date\">تاريخ الإصدار: {data.GeneratedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} &bull; {data.GeneratedAt.ToString("HH:mm", CultureInfo.InvariantCulture)}</div>");
        sb.AppendLine("    </div>");

        // بطاقتا بيانات العميل/المورد وفترة الكشف.
        bool isSupplier = data.AccountType == CustomerAccountType.Supplier;
        string cardTitle = isSupplier ? "بيانات المورد" : "بيانات العميل";
        string nameLabel = isSupplier ? "اسم المورد" : "اسم العميل";
        string phoneLabel = isSupplier ? "رقم المورد" : "رقم العميل";

        sb.AppendLine("    <div class=\"cards-row\">");
        sb.AppendLine("      <div class=\"info-card\">");
        sb.AppendLine($"        <div class=\"card-title\">{cardTitle}</div>");
        sb.AppendLine("        <div class=\"customer-grid\">");
        sb.AppendLine($"          <div><div class=\"field-label\">{nameLabel}</div><div class=\"field-value\">{Escape(data.CustomerName)}</div></div>");
        sb.AppendLine($"          <div><div class=\"field-label\">{phoneLabel}</div><div class=\"field-value\" style=\"direction:ltr;\">{Escape(string.IsNullOrWhiteSpace(data.CustomerPhone) ? "—" : data.CustomerPhone)}</div></div>");
        sb.AppendLine("        </div>");
        sb.AppendLine("      </div>");

        sb.AppendLine("      <div class=\"info-card\">");
        sb.AppendLine("        <div class=\"card-title\">فترة كشف الحساب</div>");
        if (data.IsUnpaidOnly)
        {
            sb.AppendLine("        <div class=\"kv-row\"><span class=\"kv-label\">نطاق الكشف</span><span class=\"kv-val\" style=\"direction:rtl;\">جميع الفواتير غير المسددة</span></div>");
        }
        else
        {
            sb.AppendLine($"        <div class=\"kv-row\"><span class=\"kv-label\">من تاريخ</span><span class=\"kv-val\">{Escape(data.PeriodFromText)}</span></div>");
            sb.AppendLine($"        <div class=\"kv-row\"><span class=\"kv-label\">إلى تاريخ</span><span class=\"kv-val\">{Escape(data.PeriodToText)}</span></div>");
        }
        sb.AppendLine($"        <div class=\"kv-row\"><span class=\"kv-label\">تاريخ إصدار الكشف</span><span class=\"kv-val\">{data.GeneratedAt:yyyy-MM-dd}</span></div>");
        sb.AppendLine("      </div>");
        sb.AppendLine("    </div>");

        // عنوان قسم الحركات.
        sb.AppendLine("    <div class=\"section-head\">");
        sb.AppendLine("      <div class=\"section-title\">الحركات</div>");
        sb.AppendLine($"      <div class=\"currency-note\">جميع المبالغ بالريال اليمني ({CurrencySuffix})</div>");
        sb.AppendLine("    </div>");
    }

    private static void AppendTransactionsTable(
        StringBuilder sb,
        List<StatementRowEntry> pageRows,
        Dictionary<string, string> detailedSummaries,
        bool isFirstPage,
        CustomerAccountType accountType,
        bool isUnpaidOnly)
    {
        string wrapClass = isFirstPage ? "table-wrap" : "table-wrap cont-table";
        int colCount = isUnpaidOnly ? 6 : 5;
        sb.AppendLine($"    <div class=\"{wrapClass}\"><table>");
        if (isUnpaidOnly)
        {
            sb.AppendLine("      <thead><tr><th style=\"width:14%;\">رقم الحركة</th><th style=\"width:13%;\">التاريخ</th><th>البيان</th><th style=\"width:14%;\">قيمة الفاتورة</th><th style=\"width:13%;\">المسدّد</th><th style=\"width:18%;\">الرصيد الحالي</th></tr></thead>");
        }
        else
        {
            sb.AppendLine("      <thead><tr><th style=\"width:16%;\">رقم الحركة</th><th style=\"width:14%;\">التاريخ</th><th>البيان</th><th style=\"width:16%;\">المبلغ</th><th style=\"width:20%;\">الرصيد الحالي</th></tr></thead>");
        }
        sb.AppendLine("      <tbody>");

        if (pageRows.Count == 0)
        {
            sb.AppendLine($"        <tr><td colspan=\"{colCount}\" class=\"empty-row\">لا توجد حركات ضمن هذه الفترة.</td></tr>");
        }
        else
        {
            foreach (StatementRowEntry entry in pageRows)
            {
                TransactionItem item = entry.Item;
                string codeText = entry.IsInvoice ? $"#INV-{item.Number}" : $"#RC-{item.Number}";
                string pillClass = entry.IsInvoice ? "pill pill-inv" : "pill pill-rc";
                string amtClass = entry.IsInvoice ? "amt-inv" : "amt-rc";
                string dateText = item.IssueDate.Length >= 10 ? item.IssueDate[..10] : item.IssueDate;
                string descHtml = BuildDescriptionHtml(item, entry.IsInvoice, detailedSummaries);
                string balColor = GetBalanceHexColor(entry.RunningBalance);
                string dirLabel = AccountTypeLabels.BalanceDirectionWord(entry.RunningBalance, accountType);
                string balanceText = string.IsNullOrEmpty(dirLabel)
                    ? $"{Math.Abs(entry.RunningBalance):N0} {CurrencySuffix}"
                    : $"{Math.Abs(entry.RunningBalance):N0} {CurrencySuffix} {dirLabel}";

                sb.AppendLine("        <tr>");
                sb.AppendLine($"          <td><span class=\"{pillClass}\">{codeText}</span></td>");
                sb.AppendLine($"          <td style=\"direction:ltr;\">{Escape(dateText)}</td>");
                sb.AppendLine($"          <td class=\"desc-col\">{descHtml}</td>");
                sb.AppendLine($"          <td class=\"{amtClass}\">{item.Amount:N0} {CurrencySuffix}</td>");
                if (isUnpaidOnly)
                {
                    string paidHtml = item.SettledAmount > 0m
                        ? $"<td class=\"amt-rc\">{item.SettledAmount:N0} {CurrencySuffix}</td>"
                        : $"<td style=\"color:#94A3B8;\">0 {CurrencySuffix}</td>";
                    sb.AppendLine($"          {paidHtml}");
                }
                sb.AppendLine($"          <td style=\"font-weight:700;color:{balColor};\">{balanceText}</td>");
                sb.AppendLine("        </tr>");
            }
        }

        sb.AppendLine("      </tbody></table></div>");
    }

    private static void AppendSummaryCard(StringBuilder sb, StatementPdfData data)
    {
        bool isSupplier = data.AccountType == CustomerAccountType.Supplier;
        string netLabel = isSupplier
            ? (data.NetBalance > 0m
                ? "الرصيد المستحق للمورد"
                : data.NetBalance < 0m
                    ? "رصيد على المورد"
                    : "الحساب مسدّد بالكامل")
            : (data.NetBalance > 0m
                ? "الرصيد المتبقي المستحق"
                : data.NetBalance < 0m
                    ? "رصيد دائن للعميل"
                    : "الحساب مسدّد بالكامل");

        string netColor = GetBalanceHexColor(data.NetBalance);

        sb.AppendLine("    <div class=\"summary-wrap\"><div class=\"summary-card\">");
        sb.AppendLine($"      <div class=\"sum-row\"><span class=\"sum-label\">إجمالي الفواتير</span><span class=\"sum-val\">{data.TotalInvoices:N0} {CurrencySuffix}</span></div>");
        sb.AppendLine($"      <div class=\"sum-row\"><span class=\"sum-label\">إجمالي السداد</span><span class=\"sum-val-green\">{data.TotalPayments:N0} {CurrencySuffix}</span></div>");
        sb.AppendLine("      <div class=\"sum-divider\"></div>");
        sb.AppendLine($"      <div class=\"sum-net\"><span class=\"sum-net-label\">{netLabel}</span><span class=\"sum-net-val\" style=\"color:{netColor};\">{Math.Abs(data.NetBalance):N0} {CurrencySuffix}</span></div>");
        sb.AppendLine("    </div></div>");
    }

    private static void AppendFooter(StringBuilder sb, int pageNumber, int totalPages)
    {
        sb.AppendLine("  <div class=\"footer\">");
        sb.AppendLine("    <span>تم إصدار هذا الكشف إلكترونياً عبر تطبيق أمان الديون ولا يتطلب توقيعاً خطياً.</span>");
        sb.AppendLine($"    <span class=\"page-num\">صفحة {pageNumber} / {totalPages}</span>");
        sb.AppendLine("  </div>");
    }

    private static void AppendFontFaces(StringBuilder sb, string? regularBase64, string? boldBase64)
    {
        if (!string.IsNullOrWhiteSpace(regularBase64))
        {
            sb.AppendLine($"@font-face {{ font-family: 'Cairo'; font-weight: 400; src: url('data:font/ttf;base64,{regularBase64}') format('truetype'); }}");
        }

        if (!string.IsNullOrWhiteSpace(boldBase64))
        {
            sb.AppendLine($"@font-face {{ font-family: 'Cairo'; font-weight: 700; src: url('data:font/ttf;base64,{boldBase64}') format('truetype'); }}");
        }
    }

    private static void AppendStyles(StringBuilder sb)
    {
        sb.AppendLine("""
            @page { size: A4; margin: 0; }
            * { box-sizing: border-box; margin: 0; padding: 0; }
            html, body {
                width: 794px;
                margin: 0;
                padding: 0;
                font-family: 'Cairo', 'Segoe UI', Tahoma, Arial, sans-serif;
                background: #FFFFFF;
                color: #0F172A;
                direction: rtl;
                font-size: 13px;
                line-height: 1.45;
            }
            .pdf-page {
                width: 794px;
                height: 1123px;
                padding: 28px 30px 22px;
                display: flex;
                flex-direction: column;
                justify-content: space-between;
                background: #FFFFFF;
                page-break-after: always;
                break-after: page;
                overflow: hidden;
            }
            .pdf-page.last-page {
                page-break-after: auto;
                break-after: auto;
            }
            .page-body { flex: 1; }

            .top-header {
                display: flex;
                justify-content: space-between;
                align-items: center;
                gap: 10px;
                padding-bottom: 10px;
                border-bottom: 1.5px solid #001D37;
            }
            .store-info { flex: 1; min-width: 0; text-align: right; }
            .store-caption { font-size: 10.5px; color: #64748B; }
            .store-name { font-size: 18px; font-weight: 700; color: #001D37; margin: 1px 0 4px; }
            .store-phone {
                display: inline-block;
                background: #F1F5F9;
                color: #0F172A;
                font-size: 10px;
                font-weight: 700;
                padding: 2px 9px;
                border-radius: 999px;
                direction: ltr;
            }
            .app-promo-box {
                display: flex;
                align-items: center;
                gap: 7px;
                background: #F8FAFC;
                border: 1px solid #DCE2EA;
                border-radius: 10px;
                padding: 4px 8px;
                flex-shrink: 0;
            }
            .app-qr-svg {
                width: 48px;
                height: 48px;
                display: block;
                border-radius: 4px;
                border: 1px solid #E2E8F0;
                flex-shrink: 0;
            }
            .app-promo-text { text-align: right; line-height: 1.3; }
            .app-promo-title { font-size: 10px; font-weight: 700; color: #001D37; }
            .app-promo-meta { font-size: 9px; color: #475569; margin-top: 1px; }
            .app-promo-link { font-size: 8.8px; font-weight: 700; color: #001D37; direction: ltr; unicode-bidi: embed; margin-top: 1px; }
            .ltr-inline { direction: ltr; unicode-bidi: embed; font-weight: 700; color: #0F172A; }
            .brand-box { flex: 1; min-width: 0; display: flex; align-items: center; justify-content: flex-end; gap: 8px; text-align: left; }
            .brand-title { font-size: 20px; font-weight: 700; color: #001D37; }
            .brand-sub { font-size: 9.8px; color: #64748B; }
            .brand-logo { width: 44px; height: 44px; border-radius: 12px; object-fit: cover; flex-shrink: 0; }

            .banner {
                margin-top: 12px;
                background: #001D37;
                color: #FFFFFF;
                border-radius: 12px;
                padding: 10px 16px;
                display: flex;
                justify-content: space-between;
                align-items: center;
            }
            .banner-title { font-size: 16px; font-weight: 700; }
            .banner-date {
                background: #163452;
                color: #FFFFFF;
                font-size: 11px;
                padding: 4px 12px;
                border-radius: 8px;
                direction: ltr;
            }

            .cards-row { display: flex; gap: 12px; margin-top: 12px; }
            .info-card {
                flex: 1;
                background: #F8FAFC;
                border: 1px solid #DCE2EA;
                border-radius: 12px;
                padding: 10px 14px;
            }
            .card-title {
                font-size: 13px;
                font-weight: 700;
                color: #001D37;
                padding-bottom: 6px;
                margin-bottom: 7px;
                border-bottom: 1px solid #DCE2EA;
            }
            .customer-grid { display: flex; justify-content: space-between; gap: 10px; }
            .field-label { font-size: 10px; color: #64748B; }
            .field-value { font-size: 13.5px; font-weight: 700; color: #0F172A; margin-top: 2px; }
            .kv-row { display: flex; justify-content: space-between; margin-bottom: 4px; font-size: 11.5px; }
            .kv-row:last-child { margin-bottom: 0; }
            .kv-label { color: #64748B; }
            .kv-val { font-weight: 700; color: #0F172A; direction: ltr; }

            .section-head {
                display: flex;
                justify-content: space-between;
                align-items: baseline;
                margin: 14px 0 6px;
            }
            .section-title { font-size: 14.5px; font-weight: 700; color: #001D37; }
            .currency-note { font-size: 10.5px; color: #64748B; }

            .table-wrap {
                border: 1px solid #DCE2EA;
                border-radius: 12px;
                overflow: hidden;
            }
            .table-wrap.cont-table { margin-top: 14px; }
            table { width: 100%; border-collapse: collapse; }
            thead th {
                background: #F1F5F9;
                color: #001D37;
                font-size: 11.5px;
                font-weight: 700;
                padding: 8px 6px;
                text-align: center;
            }
            tbody td {
                padding: 8px 6px;
                border-top: 1px solid #EEF2F6;
                text-align: center;
                font-size: 11.5px;
                vertical-align: middle;
            }
            tbody td.desc-col { text-align: right; }
            .items-summary { font-size: 10px; color: #475569; margin-top: 2px; line-height: 1.35; }
            .pill {
                display: inline-block;
                padding: 2px 8px;
                border-radius: 7px;
                font-size: 10.5px;
                font-weight: 700;
                direction: ltr;
            }
            .pill-inv { background: #FEE2E2; color: #BA1A1A; }
            .pill-rc { background: #DCFCE7; color: #006C4C; }
            .amt-inv { color: #BA1A1A; font-weight: 700; }
            .amt-rc { color: #006C4C; font-weight: 700; }
            .empty-row { padding: 20px; color: #64748B; text-align: center; }

            .summary-wrap {
                display: flex;
                justify-content: flex-end;
                margin-top: 14px;
            }
            .summary-card {
                width: 275px;
                background: #F8FAFC;
                border: 1px solid #DCE2EA;
                border-radius: 12px;
                padding: 12px 15px;
            }
            .sum-row { display: flex; justify-content: space-between; margin-bottom: 6px; font-size: 12px; }
            .sum-label { color: #64748B; }
            .sum-val { font-weight: 700; color: #0F172A; }
            .sum-val-green { font-weight: 700; color: #006C4C; }
            .sum-divider { border-top: 1px solid #DCE2EA; margin: 7px 0; }
            .sum-net { display: flex; justify-content: space-between; align-items: center; }
            .sum-net-label { font-size: 13px; font-weight: 700; color: #001D37; }
            .sum-net-val { font-size: 15.5px; font-weight: 700; }

            .footer {
                padding-top: 8px;
                border-top: 1px solid #DCE2EA;
                display: flex;
                justify-content: space-between;
                align-items: center;
                font-size: 10.5px;
                color: #64748B;
            }
            .page-num { font-weight: 700; color: #0F172A; }
        """);
    }

    private static string BuildDescriptionHtml(
        TransactionItem item,
        bool isInvoice,
        Dictionary<string, string> detailedSummaries)
    {
        string noteText = string.IsNullOrWhiteSpace(item.Notes) ? string.Empty : item.Notes.Trim();
        string? itemsSummary = null;
        bool hasItems = isInvoice &&
                        item.IsDetailed &&
                        detailedSummaries.TryGetValue(item.Id, out itemsSummary) &&
                        !string.IsNullOrWhiteSpace(itemsSummary);

        if (hasItems)
        {
            return string.IsNullOrEmpty(noteText)
                ? $"<div class=\"items-summary\">{Escape(itemsSummary!)}</div>"
                : $"<div>{Escape(noteText)}</div><div class=\"items-summary\">{Escape(itemsSummary!)}</div>";
        }

        return string.IsNullOrEmpty(noteText) ? "—" : Escape(noteText);
    }

    private static string GetBalanceHexColor(decimal balance)
    {
        if (balance > 0m) return "#BA1A1A";
        if (balance < 0m) return "#2151DA";
        return "#006C4C";
    }

    private static string Escape(string value)
    {
        return WebUtility.HtmlEncode(value ?? string.Empty);
    }

    private sealed record StatementRowEntry(TransactionItem Item, bool IsInvoice, decimal RunningBalance);
}
