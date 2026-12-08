using System.Net;
using System.Text;
using DebtAman.Data.Models;
using DebtAman.Logic.Models;

namespace DebtAman.Logic.Services;

/// <summary>
/// خدمة طبقة المنطق المستقلة المسؤولة عن بناء مستند HTML/CSS عربي (RTL) لتقرير الأرصدة والديون الشامل:
/// يعرض أولًا جدول العملاء الذين عليهم ديون مع إجماليهم، ثم جدول العملاء الذين لهم فلوس مرتبين من الأكثر رصيدًا مع إجماليهم.
/// </summary>
public class AllDebtsReportPdfService
{
    private const string CurrencySuffix = "ر.ي";

    // بيانات التطبيق والباركود المتجهي الموحّدة في رأس كل صفحة.
    private const string AppWebsiteUrl = "https://debtaman.com/";
    private const string AppContactPhone = "736664065";
    private const string AppWebsiteQrPath = "M0,0 h7 v1 h-7 zM10,0 h2 v1 h-2 zM14,0 h2 v1 h-2 zM18,0 h7 v1 h-7 zM0,1 h1 v1 h-1 zM6,1 h1 v1 h-1 zM8,1 h1 v1 h-1 zM12,1 h1 v1 h-1 zM15,1 h1 v1 h-1 zM18,1 h1 v1 h-1 zM24,1 h1 v1 h-1 zM0,2 h1 v1 h-1 zM2,2 h3 v1 h-3 zM6,2 h1 v1 h-1 zM9,2 h1 v1 h-1 zM11,2 h1 v1 h-1 zM15,2 h1 v1 h-1 zM18,2 h1 v1 h-1 zM20,2 h3 v1 h-3 zM24,2 h1 v1 h-1 zM0,3 h1 v1 h-1 zM2,3 h3 v1 h-3 zM6,3 h1 v1 h-1 zM9,3 h3 v1 h-3 zM14,3 h1 v1 h-1 zM18,3 h1 v1 h-1 zM20,3 h3 v1 h-3 zM24,3 h1 v1 h-1 zM0,4 h1 v1 h-1 zM2,4 h3 v1 h-3 zM6,4 h1 v1 h-1 zM8,4 h1 v1 h-1 zM11,4 h1 v1 h-1 zM13,4 h4 v1 h-4 zM18,4 h1 v1 h-1 zM20,4 h3 v1 h-3 zM24,4 h1 v1 h-1 zM0,5 h1 v1 h-1 zM6,5 h1 v1 h-1 zM9,5 h2 v1 h-2 zM12,5 h1 v1 h-1 zM14,5 h2 v1 h-2 zM18,5 h1 v1 h-1 zM24,5 h1 v1 h-1 zM0,6 h7 v1 h-7 zM8,6 h1 v1 h-1 zM10,6 h1 v1 h-1 zM12,6 h1 v1 h-1 zM14,6 h1 v1 h-1 zM16,6 h1 v1 h-1 zM18,6 h7 v1 h-7 zM9,7 h2 v1 h-2 zM13,7 h2 v1 h-2 zM16,7 h1 v1 h-1 zM0,8 h1 v1 h-1 zM2,8 h1 v1 h-1 zM4,8 h1 v1 h-1 zM6,8 h1 v1 h-1 zM12,8 h2 v1 h-2 zM15,8 h2 v1 h-2 zM20,8 h1 v1 h-1 zM23,8 h1 v1 h-1 zM0,9 h1 v1 h-1 zM3,9 h1 v1 h-1 zM5,9 h1 v1 h-1 zM9,9 h1 v1 h-1 zM11,9 h2 v1 h-2 zM16,9 h3 v1 h-3 zM24,9 h1 v1 h-1 zM5,10 h2 v1 h-2 zM9,10 h4 v1 h-4 zM17,10 h2 v1 h-2 zM20,10 h1 v1 h-1 zM22,10 h3 v1 h-3 zM0,11 h1 v1 h-1 zM4,11 h2 v1 h-2 zM7,11 h2 v1 h-2 zM12,11 h4 v1 h-4 zM23,11 h1 v1 h-1 zM0,12 h2 v1 h-2 zM3,12 h1 v1 h-1 zM5,12 h2 v1 h-2 zM8,12 h1 v1 h-1 zM12,12 h3 v1 h-3 zM16,12 h3 v1 h-3 zM21,12 h1 v1 h-1 zM23,12 h2 v1 h-2 zM2,13 h1 v1 h-1 zM8,13 h1 v1 h-1 zM10,13 h3 v1 h-3 zM16,13 h3 v1 h-3 zM21,13 h1 v1 h-1 zM24,13 h1 v1 h-1 zM0,14 h1 v1 h-1 zM2,14 h1 v1 h-1 zM5,14 h3 v1 h-3 zM9,14 h5 v1 h-5 zM18,14 h2 v1 h-2 zM22,14 h3 v1 h-3 zM1,15 h1 v1 h-1 zM4,15 h2 v1 h-2 zM7,15 h3 v1 h-3 zM12,15 h7 v1 h-7 zM20,15 h1 v1 h-1 zM23,15 h1 v1 h-1 zM0,16 h1 v1 h-1 zM2,16 h3 v1 h-3 zM6,16 h3 v1 h-3 zM10,16 h2 v1 h-2 zM14,16 h8 v1 h-8 zM8,17 h2 v1 h-2 zM11,17 h1 v1 h-1 zM15,17 h2 v1 h-2 zM20,17 h2 v1 h-2 zM23,17 h2 v1 h-2 zM0,18 h7 v1 h-7 zM13,18 h1 v1 h-1 zM15,18 h2 v1 h-2 zM18,18 h1 v1 h-1 zM20,18 h2 v1 h-2 zM23,18 h2 v1 h-2 zM0,19 h1 v1 h-1 zM6,19 h1 v1 h-1 zM10,19 h2 v1 h-2 zM16,19 h1 v1 h-1 zM20,19 h2 v1 h-2 zM0,20 h1 v1 h-1 zM2,20 h3 v1 h-3 zM6,20 h1 v1 h-1 zM8,20 h1 v1 h-1 zM10,20 h1 v1 h-1 zM12,20 h1 v1 h-1 zM16,20 h6 v1 h-6 zM23,20 h2 v1 h-2 zM0,21 h1 v1 h-1 zM2,21 h3 v1 h-3 zM6,21 h1 v1 h-1 zM11,21 h3 v1 h-3 zM19,21 h4 v1 h-4 zM0,22 h1 v1 h-1 zM2,22 h3 v1 h-3 zM6,22 h1 v1 h-1 zM8,22 h1 v1 h-1 zM10,22 h3 v1 h-3 zM14,22 h1 v1 h-1 zM16,22 h2 v1 h-2 zM20,22 h1 v1 h-1 zM24,22 h1 v1 h-1 zM0,23 h1 v1 h-1 zM6,23 h1 v1 h-1 zM9,23 h1 v1 h-1 zM12,23 h5 v1 h-5 zM20,23 h2 v1 h-2 zM23,23 h1 v1 h-1 zM0,24 h7 v1 h-7 zM8,24 h2 v1 h-2 zM11,24 h1 v1 h-1 zM14,24 h3 v1 h-3 zM18,24 h2 v1 h-2 zM23,24 h2 v1 h-2 z";

    // عدد صفوف العملاء المحسوب بدقة لكل صفحة A4 لمنع قص أي صف أو خروج الملخص وتقليل عدد الصفحات.
    private const int MaxRowsSinglePageWithSummary = 20;
    private const int MaxRowsFirstPageNoSummary = 24;
    private const int MaxRowsMiddlePageNoSummary = 27;
    private const int MaxRowsLastPageWithSummary = 22;

    // عدد الصفحات الأقصى في كل دفعة رسم داخل نفس الملف (4 صفحات ≈ 8,984 بكسل) لتفادي حد ارتفاع WebView.
    public const int DefaultPagesPerBatch = 4;

    // الحد الأقصى للعملاء في كل ملف PDF مستقل (~7 صفحات) لتفادي حد ذاكرة PdfDocument على أندرويد بعد الصفحة 10.
    public const int MaxCustomersPerPdfFile = 180;

    /// <summary>
    /// يبني مستند HTML الكامل لتقرير الديون والأرصدة الشامل مقسمًا إلى صفحات A4 جاهزة للتحويل إلى PDF.
    /// </summary>
    public string BuildReportHtml(AllDebtsReportData data, string? cairoRegularBase64 = null, string? cairoBoldBase64 = null)
    {
        List<ReportPageSpec> pages = BuildAllPages(data);
        string styleBlock = BuildHeadAndStylesBlock(cairoRegularBase64, cairoBoldBase64);
        string logoDataUri = BuildLogoDataUri(data.LogoBytes);

        return BuildHtmlDocumentForPageRange(data, pages, 0, pages.Count, styleBlock, logoDataUri);
    }

    /// <summary>
    /// يولّد ملفات PDF مستقلة تمامًا: ملف/ملفات منفصلة لمن «عليهم ديون» وملف/ملفات منفصلة لمن «لهم فلوس»
    /// (بحد أقصى 180 عميلًا لكل ملف)، وكل ملف يحتوي في آخر صفحته على إجمالي العملاء والمبلغ الخاص به وحده.
    /// </summary>
    public List<AllDebtsReportPart> BuildReportParts(
        AllDebtsReportData data,
        string? cairoRegularBase64 = null,
        string? cairoBoldBase64 = null,
        int maxCustomersPerFile = MaxCustomersPerPdfFile,
        int pagesPerBatch = DefaultPagesPerBatch)
    {
        int safeLimit = Math.Max(1, maxCustomersPerFile);
        string styleBlock = BuildHeadAndStylesBlock(cairoRegularBase64, cairoBoldBase64);
        string logoDataUri = BuildLogoDataUri(data.LogoBytes);
        string dateStamp = data.GeneratedAt.ToString("yyyyMMdd_HHmm");

        var rawParts = new List<(bool IsCredit, int CustomerCount, int FromIndex, int ToIndex, AllDebtsReportData PartData, List<ReportPageSpec> Pages)>();
        AppendIndependentSectionParts(rawParts, data, data.Debtors, isCreditSection: false, safeLimit);
        AppendIndependentSectionParts(rawParts, data, data.Creditors, isCreditSection: true, safeLimit);

        var parts = new List<AllDebtsReportPart>(rawParts.Count);
        for (int i = 0; i < rawParts.Count; i++)
        {
            int partNumber = i + 1;
            var raw = rawParts[i];
            string shortKind = raw.IsCredit ? "لهم فلوس" : "عليهم ديون";
            string fileSlug = raw.IsCredit ? "لهم_فلوس" : "عليهم_ديون";

            parts.Add(BuildPartFromPages(
                raw.PartData,
                raw.Pages,
                partNumber,
                rawParts.Count,
                raw.IsCredit,
                raw.CustomerCount,
                displayTitle: $"{partNumber} {shortKind}",
                subtitle: $"{raw.CustomerCount} عميل ({raw.FromIndex} – {raw.ToIndex})",
                suggestedFileName: $"{partNumber}_{fileSlug}_{dateStamp}.pdf",
                styleBlock,
                logoDataUri,
                pagesPerBatch));
        }

        return parts;
    }

    private static void AppendIndependentSectionParts(
        List<(bool IsCredit, int CustomerCount, int FromIndex, int ToIndex, AllDebtsReportData PartData, List<ReportPageSpec> Pages)> rawParts,
        AllDebtsReportData sourceData,
        List<Customer> customers,
        bool isCreditSection,
        int maxPerFile)
    {
        if (customers.Count == 0)
        {
            return;
        }

        for (int start = 0; start < customers.Count; start += maxPerFile)
        {
            int count = Math.Min(maxPerFile, customers.Count - start);
            int fromIndex = start + 1;
            int toIndex = start + count;
            List<Customer> slice = customers.GetRange(start, count);
            decimal sliceTotal = isCreditSection
                ? slice.Sum(c => Math.Abs(c.Balance))
                : slice.Sum(c => c.Balance);

            // ننشئ كائن بيانات مستقل لكل ملف حتى يعرض آخر صفحة إجمالي هذا الملف تحديدًا.
            var partData = new AllDebtsReportData
            {
                StoreName = sourceData.StoreName,
                StorePhone = sourceData.StorePhone,
                GeneratedAt = sourceData.GeneratedAt,
                Debtors = isCreditSection ? new List<Customer>() : slice,
                TotalDebt = isCreditSection ? 0m : sliceTotal,
                Creditors = isCreditSection ? slice : new List<Customer>(),
                TotalCredit = isCreditSection ? sliceTotal : 0m,
                LogoBytes = sourceData.LogoBytes
            };

            // نُكمل الترقيم التسلسلي للعملاء عبر الملفات المتتالية (1–180 ثم 181–360 وهكذا).
            List<List<CustomerRow>> chunks = PaginateCustomers(slice, startingRowNumber: fromIndex);
            var pages = new List<ReportPageSpec>(chunks.Count);

            for (int i = 0; i < chunks.Count; i++)
            {
                pages.Add(new ReportPageSpec(
                    IsCreditSection: isCreditSection,
                    IsSectionFirstPage: i == 0,
                    IsSectionLastPage: i == chunks.Count - 1,
                    Rows: chunks[i]));
            }

            rawParts.Add((isCreditSection, slice.Count, fromIndex, toIndex, partData, pages));
        }
    }

    private static AllDebtsReportPart BuildPartFromPages(
        AllDebtsReportData partData,
        List<ReportPageSpec> pages,
        int partNumber,
        int totalParts,
        bool isCreditSection,
        int customerCount,
        string displayTitle,
        string subtitle,
        string suggestedFileName,
        string styleBlock,
        string logoDataUri,
        int pagesPerBatch)
    {
        int safeBatchSize = Math.Max(1, pagesPerBatch);
        var batches = new List<string>();
        for (int startIndex = 0; startIndex < pages.Count; startIndex += safeBatchSize)
        {
            int count = Math.Min(safeBatchSize, pages.Count - startIndex);
            batches.Add(BuildHtmlDocumentForPageRange(partData, pages, startIndex, count, styleBlock, logoDataUri));
        }

        string fullHtml = BuildHtmlDocumentForPageRange(partData, pages, 0, pages.Count, styleBlock, logoDataUri);
        return new AllDebtsReportPart
        {
            PartNumber = partNumber,
            TotalParts = totalParts,
            IsCreditSection = isCreditSection,
            CustomerCount = customerCount,
            DisplayTitle = displayTitle,
            Subtitle = subtitle,
            SuggestedFileName = suggestedFileName,
            HtmlBatches = batches,
            FullHtml = fullHtml
        };
    }

    /// <summary>
    /// يبني تقرير الديون الشامل على شكل دفعات HTML صغيرة (4 صفحات لكل دفعة افتراضيًا)
    /// لضمان رسم جميع العملاء على أندرويد بدون صفحات فارغة أو تجمّد للواجهة حتى لو تجاوز العدد 500+ عميل.
    /// </summary>
    public List<string> BuildReportHtmlBatches(
        AllDebtsReportData data,
        string? cairoRegularBase64 = null,
        string? cairoBoldBase64 = null,
        int pagesPerBatch = DefaultPagesPerBatch)
    {
        int safeBatchSize = Math.Max(1, pagesPerBatch);
        List<ReportPageSpec> pages = BuildAllPages(data);
        string styleBlock = BuildHeadAndStylesBlock(cairoRegularBase64, cairoBoldBase64);
        string logoDataUri = BuildLogoDataUri(data.LogoBytes);

        var batches = new List<string>();
        for (int startIndex = 0; startIndex < pages.Count; startIndex += safeBatchSize)
        {
            int count = Math.Min(safeBatchSize, pages.Count - startIndex);
            batches.Add(BuildHtmlDocumentForPageRange(data, pages, startIndex, count, styleBlock, logoDataUri));
        }

        return batches;
    }

    /// <summary>
    /// يبني مستند HTML كاملًا لنطاق محدد من الصفحات مع الحفاظ على الترقيم التسلسلي المتصل للصفحات.
    /// </summary>
    private static string BuildHtmlDocumentForPageRange(
        AllDebtsReportData data,
        List<ReportPageSpec> allPages,
        int startIndex,
        int count,
        string headAndStylesBlock,
        string logoDataUri)
    {
        int totalPages = allPages.Count;
        int endIndex = startIndex + count;

        var sb = new StringBuilder();
        sb.Append(headAndStylesBlock);
        sb.AppendLine("<body>");

        for (int i = startIndex; i < endIndex; i++)
        {
            bool isLastInBatch = i == endIndex - 1;
            AppendPageHtml(sb, data, logoDataUri, allPages[i], i + 1, totalPages, isLastInBatch);
        }

        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    private static string BuildHeadAndStylesBlock(string? cairoRegularBase64, string? cairoBoldBase64)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html lang=\"ar\" dir=\"rtl\"><head><meta charset=\"utf-8\" /><style>");
        AppendFontFaces(sb, cairoRegularBase64, cairoBoldBase64);
        AppendStyles(sb);
        sb.AppendLine("</style></head>");
        return sb.ToString();
    }

    private static string BuildLogoDataUri(byte[]? logoBytes)
    {
        return logoBytes is { Length: > 0 }
            ? $"data:image/png;base64,{Convert.ToBase64String(logoBytes)}"
            : string.Empty;
    }

    /// <summary>
    /// يجمع صفحات قسم المدينين أولًا ثم صفحات قسم الدائنين (إن وُجدوا) بترقيم صفحات متصل.
    /// </summary>
    private static List<ReportPageSpec> BuildAllPages(AllDebtsReportData data)
    {
        var allPages = new List<ReportPageSpec>();

        List<List<CustomerRow>> debtorChunks = PaginateCustomers(data.Debtors);
        for (int i = 0; i < debtorChunks.Count; i++)
        {
            allPages.Add(new ReportPageSpec(
                IsCreditSection: false,
                IsSectionFirstPage: i == 0,
                IsSectionLastPage: i == debtorChunks.Count - 1,
                Rows: debtorChunks[i]));
        }

        if (data.Creditors.Count > 0)
        {
            List<List<CustomerRow>> creditorChunks = PaginateCustomers(data.Creditors);
            for (int i = 0; i < creditorChunks.Count; i++)
            {
                allPages.Add(new ReportPageSpec(
                    IsCreditSection: true,
                    IsSectionFirstPage: i == 0,
                    IsSectionLastPage: i == creditorChunks.Count - 1,
                    Rows: creditorChunks[i]));
            }
        }

        return allPages;
    }

    /// <summary>
    /// يقسّم قائمة العملاء إلى صفحات A4 مع ترقيم تسلسلي مستمر لكل قسم.
    /// </summary>
    private static List<List<CustomerRow>> PaginateCustomers(List<Customer> customers, int startingRowNumber = 1)
    {
        var allRows = new List<CustomerRow>(customers.Count);
        for (int i = 0; i < customers.Count; i++)
        {
            allRows.Add(new CustomerRow(startingRowNumber + i, customers[i]));
        }

        if (allRows.Count <= MaxRowsSinglePageWithSummary)
        {
            return new List<List<CustomerRow>> { allRows };
        }

        var pages = new List<List<CustomerRow>>();
        int firstTake = Math.Min(MaxRowsFirstPageNoSummary, allRows.Count - 1);
        pages.Add(allRows.GetRange(0, firstTake));

        int index = firstTake;
        while (index < allRows.Count)
        {
            int remaining = allRows.Count - index;
            if (remaining <= MaxRowsLastPageWithSummary)
            {
                pages.Add(allRows.GetRange(index, remaining));
                break;
            }

            int take = Math.Min(MaxRowsMiddlePageNoSummary, remaining - 1);
            pages.Add(allRows.GetRange(index, take));
            index += take;
        }

        return pages;
    }

    /// <summary>
    /// يبني صفحة A4 واحدة كاملة حسب نوع القسم (مدينين أو دائنين).
    /// </summary>
    private static void AppendPageHtml(
        StringBuilder sb,
        AllDebtsReportData data,
        string logoDataUri,
        ReportPageSpec spec,
        int pageNumber,
        int totalPages,
        bool isLastInDocument)
    {
        string pageClass = isLastInDocument ? "pdf-page last-page" : "pdf-page";

        sb.AppendLine($"<div class=\"{pageClass}\"><div class=\"page-body\">");
        AppendTopHeader(sb, data, logoDataUri);

        if (spec.IsSectionFirstPage)
        {
            AppendSectionBanner(sb, data, spec.IsCreditSection, spec.RangeNote);
        }

        AppendCustomersTable(sb, spec.Rows, spec.IsCreditSection, spec.IsSectionFirstPage);

        if (spec.IsSectionLastPage)
        {
            AppendSectionSummaryCard(sb, data, spec.IsCreditSection);
        }

        sb.AppendLine("</div>");
        AppendFooter(sb, pageNumber, totalPages);
        sb.AppendLine("</div>");
    }

    /// <summary>
    /// يبني ترويسة الصفحة (بيانات المتجر يمينًا + باركود التطبيق وسطًا + شعار أمان الديون يسارًا).
    /// </summary>
    private static void AppendTopHeader(StringBuilder sb, AllDebtsReportData data, string logoDataUri)
    {
        sb.AppendLine("<div class=\"top-header\">");
        sb.AppendLine("  <div class=\"store-info\">");
        sb.AppendLine("    <div class=\"store-caption\">بيانات المنشأة</div>");
        sb.AppendLine($"    <div class=\"store-name\">{Escape(data.StoreName)}</div>");
        if (!string.IsNullOrWhiteSpace(data.StorePhone))
        {
            sb.AppendLine($"    <div class=\"store-phone\">رقم التواصل: {Escape(data.StorePhone)}</div>");
        }
        sb.AppendLine("  </div>");

        sb.AppendLine("  <div class=\"app-promo-box\">");
        sb.AppendLine($"    <svg class=\"app-qr-svg\" viewBox=\"-2 -2 29 29\" shape-rendering=\"crispEdges\" xmlns=\"http://www.w3.org/2000/svg\"><rect x=\"-2\" y=\"-2\" width=\"29\" height=\"29\" fill=\"#FFFFFF\"/><path d=\"{AppWebsiteQrPath}\" fill=\"#001D37\"/></svg>");
        sb.AppendLine("    <div class=\"app-promo-text\">");
        sb.AppendLine("      <div class=\"app-promo-title\">حمّل التطبيق</div>");
        sb.AppendLine($"      <div class=\"app-promo-meta\">للتواصل: <span class=\"ltr-inline\">{AppContactPhone}</span></div>");
        sb.AppendLine($"      <div class=\"app-promo-link\">{AppWebsiteUrl}</div>");
        sb.AppendLine("    </div>");
        sb.AppendLine("  </div>");

        sb.AppendLine("  <div class=\"brand-box\">");
        sb.AppendLine("    <div><div class=\"brand-title\">أمان الديون</div><div class=\"brand-sub\">دقة وأمان في متابعة حساباتكم</div></div>");
        if (!string.IsNullOrEmpty(logoDataUri))
        {
            sb.AppendLine($"    <img class=\"brand-logo\" src=\"{logoDataUri}\" alt=\"logo\" />");
        }
        sb.AppendLine("  </div>");
        sb.AppendLine("</div>");
    }

    /// <summary>
    /// يبني شريط العنوان وعنوان القائمة لكل قسم (العملاء المدينين أو العملاء الذين لهم فلوس).
    /// </summary>
    private static void AppendSectionBanner(StringBuilder sb, AllDebtsReportData data, bool isCreditSection, string? rangeNote = null)
    {
        string bannerClass = isCreditSection ? "banner banner-credit" : "banner";
        string bannerTitle = isCreditSection
            ? "تقرير الأرصدة الدائنة — العملاء الذين لهم فلوس"
            : "تقرير الديون الشامل — العملاء الذين عليهم ديون";
        string baseSectionTitle = isCreditSection
            ? $"قائمة العملاء الذين لهم فلوس ({data.Creditors.Count} عميل)"
            : $"قائمة العملاء الذين عليهم ديون ({data.Debtors.Count} عميل)";
        string sectionTitle = string.IsNullOrWhiteSpace(rangeNote)
            ? baseSectionTitle
            : $"{baseSectionTitle} — {rangeNote}";
        string orderNote = isCreditSection
            ? $"مرتبة من الأكثر رصيدًا دائنًا • جميع المبالغ بالريال اليمني ({CurrencySuffix})"
            : $"مرتبة من الأعلى دينًا • جميع المبالغ بالريال اليمني ({CurrencySuffix})";

        sb.AppendLine($"<div class=\"{bannerClass}\">");
        sb.AppendLine($"  <div class=\"banner-title\">{bannerTitle}</div>");
        sb.AppendLine($"  <div class=\"banner-date\">تاريخ الإصدار: {data.GeneratedAt:yyyy-MM-dd &bull; HH:mm}</div>");
        sb.AppendLine("</div>");
        sb.AppendLine("<div class=\"section-head\">");
        sb.AppendLine($"  <div class=\"section-title\">{sectionTitle}</div>");
        sb.AppendLine($"  <div class=\"currency-note\">{orderNote}</div>");
        sb.AppendLine("</div>");
    }

    /// <summary>
    /// يبني جدول العملاء للصفحة الحالية مع تكرار رأس الأعمدة وتلوين المبلغ حسب القسم.
    /// </summary>
    private static void AppendCustomersTable(StringBuilder sb, List<CustomerRow> rows, bool isCreditSection, bool isFirstSectionPage)
    {
        string wrapClass = isFirstSectionPage ? "table-wrap" : "table-wrap cont-table";
        string amountHeader = isCreditSection ? "الرصيد الذي له" : "المبلغ المستحق عليه";
        string amountClass = isCreditSection ? "amt-credit" : "amt-debt";
        string emptyText = isCreditSection ? "لا يوجد عملاء لهم أرصدة دائنة حاليًا." : "لا يوجد عملاء عليهم ديون حاليًا.";

        sb.AppendLine($"<div class=\"{wrapClass}\"><table>");
        sb.AppendLine($"<thead><tr><th style=\"width:9%;\">م</th><th style=\"width:43%;\">اسم العميل</th><th style=\"width:24%;\">رقم الهاتف</th><th style=\"width:24%;\">{amountHeader}</th></tr></thead>");
        sb.AppendLine("<tbody>");

        if (rows.Count == 0)
        {
            sb.AppendLine($"<tr><td colspan=\"4\" class=\"empty-row\">{emptyText}</td></tr>");
        }
        else
        {
            foreach (CustomerRow row in rows)
            {
                string phoneText = string.IsNullOrWhiteSpace(row.Customer.Phone) ? "—" : Escape(row.Customer.Phone);
                decimal displayAmount = Math.Abs(row.Customer.Balance);
                sb.AppendLine("<tr>");
                sb.AppendLine($"  <td>{row.Index}</td>");
                sb.AppendLine($"  <td class=\"name-col\">{Escape(row.Customer.Name)}</td>");
                sb.AppendLine($"  <td style=\"direction:ltr;\">{phoneText}</td>");
                sb.AppendLine($"  <td class=\"{amountClass}\">{displayAmount:N0} {CurrencySuffix}</td>");
                sb.AppendLine("</tr>");
            }
        }

        sb.AppendLine("</tbody></table></div>");
    }

    /// <summary>
    /// يبني بطاقة الملخص النهائي في آخر صفحة من كل قسم (إجمالي الديون أو إجمالي الأرصدة الدائنة).
    /// </summary>
    private static void AppendSectionSummaryCard(StringBuilder sb, AllDebtsReportData data, bool isCreditSection)
    {
        sb.AppendLine("<div class=\"summary-wrap\"><div class=\"summary-card\">");
        if (isCreditSection)
        {
            sb.AppendLine($"  <div class=\"sum-row\"><span class=\"sum-label\">عدد العملاء الذين لهم فلوس</span><span class=\"sum-val\">{data.Creditors.Count} عميل</span></div>");
            sb.AppendLine("  <div class=\"sum-divider\"></div>");
            sb.AppendLine($"  <div class=\"sum-net\"><span class=\"sum-net-label\">إجمالي المبالغ التي للعملاء</span><span class=\"sum-net-val-credit\">{data.TotalCredit:N0} {CurrencySuffix}</span></div>");
        }
        else
        {
            sb.AppendLine($"  <div class=\"sum-row\"><span class=\"sum-label\">عدد العملاء المدينين</span><span class=\"sum-val\">{data.Debtors.Count} عميل</span></div>");
            sb.AppendLine("  <div class=\"sum-divider\"></div>");
            sb.AppendLine($"  <div class=\"sum-net\"><span class=\"sum-net-label\">الإجمالي العام للديون</span><span class=\"sum-net-val\">{data.TotalDebt:N0} {CurrencySuffix}</span></div>");
        }
        sb.AppendLine("</div></div>");
    }

    /// <summary>
    /// يبني تذييل الصفحة مع رقم الصفحة وإجمالي الصفحات.
    /// </summary>
    private static void AppendFooter(StringBuilder sb, int pageNumber, int totalPages)
    {
        sb.AppendLine("<div class=\"footer\">");
        sb.AppendLine("  <span>تم إصدار هذا التقرير إلكترونياً عبر تطبيق أمان الديون للمراجعة والطباعة.</span>");
        sb.AppendLine($"  <span class=\"page-num\">صفحة {pageNumber} / {totalPages}</span>");
        sb.AppendLine("</div>");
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
            html, body { width: 794px; margin: 0; padding: 0; font-family: 'Cairo', 'Segoe UI', Tahoma, Arial, sans-serif; background: #FFFFFF; color: #0F172A; direction: rtl; font-size: 13px; line-height: 1.45; }
            .pdf-page { width: 794px; height: 1123px; padding: 28px 30px 22px; display: flex; flex-direction: column; justify-content: space-between; background: #FFFFFF; page-break-after: always; break-after: page; overflow: hidden; }
            .pdf-page.last-page { page-break-after: auto; break-after: auto; }
            .page-body { flex: 1; }
            .top-header { display: flex; justify-content: space-between; align-items: center; gap: 10px; padding-bottom: 10px; border-bottom: 1.5px solid #001D37; }
            .store-info { flex: 1; min-width: 0; text-align: right; }
            .store-caption { font-size: 10.5px; color: #64748B; }
            .store-name { font-size: 18px; font-weight: 700; color: #001D37; margin: 1px 0 4px; }
            .store-phone { display: inline-block; background: #F1F5F9; color: #0F172A; font-size: 10px; font-weight: 700; padding: 2px 9px; border-radius: 999px; direction: ltr; }
            .app-promo-box { display: flex; align-items: center; gap: 7px; background: #F8FAFC; border: 1px solid #DCE2EA; border-radius: 10px; padding: 4px 8px; flex-shrink: 0; }
            .app-qr-svg { width: 48px; height: 48px; display: block; border-radius: 4px; border: 1px solid #E2E8F0; flex-shrink: 0; }
            .app-promo-text { text-align: right; line-height: 1.3; }
            .app-promo-title { font-size: 10px; font-weight: 700; color: #001D37; }
            .app-promo-meta { font-size: 9px; color: #475569; margin-top: 1px; }
            .app-promo-link { font-size: 8.8px; font-weight: 700; color: #001D37; direction: ltr; unicode-bidi: embed; margin-top: 1px; }
            .ltr-inline { direction: ltr; unicode-bidi: embed; font-weight: 700; color: #0F172A; }
            .brand-box { flex: 1; min-width: 0; display: flex; align-items: center; justify-content: flex-end; gap: 8px; text-align: left; }
            .brand-title { font-size: 20px; font-weight: 700; color: #001D37; }
            .brand-sub { font-size: 9.8px; color: #64748B; }
            .brand-logo { width: 44px; height: 44px; border-radius: 12px; object-fit: cover; flex-shrink: 0; }
            .banner { margin-top: 12px; background: #001D37; color: #FFFFFF; border-radius: 12px; padding: 10px 16px; display: flex; justify-content: space-between; align-items: center; }
            .banner.banner-credit { background: #163AA3; }
            .banner-title { font-size: 15px; font-weight: 700; }
            .banner-date { background: rgba(255,255,255,0.16); color: #FFFFFF; font-size: 11px; padding: 4px 12px; border-radius: 8px; direction: ltr; }
            .section-head { display: flex; justify-content: space-between; align-items: baseline; margin: 12px 0 6px; }
            .section-title { font-size: 14px; font-weight: 700; color: #001D37; }
            .currency-note { font-size: 10.5px; color: #64748B; }
            .table-wrap { border: 1px solid #DCE2EA; border-radius: 12px; overflow: hidden; }
            .table-wrap.cont-table { margin-top: 14px; }
            table { width: 100%; border-collapse: collapse; }
            thead th { background: #F1F5F9; color: #001D37; font-size: 11px; font-weight: 700; padding: 7px 6px; text-align: center; }
            tbody td { padding: 5.5px 6px; border-top: 1px solid #EEF2F6; text-align: center; font-size: 11px; line-height: 1.38; vertical-align: middle; }
            tbody td.name-col { text-align: right; font-weight: 700; color: #0F172A; }
            .amt-debt { color: #BA1A1A; font-weight: 700; }
            .amt-credit { color: #2151DA; font-weight: 700; }
            .empty-row { padding: 24px; color: #64748B; text-align: center; }
            .summary-wrap { display: flex; justify-content: flex-end; margin-top: 14px; }
            .summary-card { width: 300px; background: #F8FAFC; border: 1px solid #DCE2EA; border-radius: 12px; padding: 12px 15px; }
            .sum-row { display: flex; justify-content: space-between; margin-bottom: 6px; font-size: 12px; }
            .sum-label { color: #64748B; }
            .sum-val { font-weight: 700; color: #0F172A; }
            .sum-divider { border-top: 1px solid #DCE2EA; margin: 7px 0; }
            .sum-net { display: flex; justify-content: space-between; align-items: center; }
            .sum-net-label { font-size: 13px; font-weight: 700; color: #001D37; }
            .sum-net-val { font-size: 15.5px; font-weight: 700; color: #BA1A1A; }
            .sum-net-val-credit { font-size: 15.5px; font-weight: 700; color: #2151DA; }
            .footer { padding-top: 8px; border-top: 1px solid #DCE2EA; display: flex; justify-content: space-between; align-items: center; font-size: 10.5px; color: #64748B; }
            .page-num { font-weight: 700; color: #0F172A; }
        """);
    }

    private static string Escape(string value) => WebUtility.HtmlEncode(value ?? string.Empty);

    private sealed record CustomerRow(int Index, Customer Customer);

    private sealed record ReportPageSpec(
        bool IsCreditSection,
        bool IsSectionFirstPage,
        bool IsSectionLastPage,
        List<CustomerRow> Rows,
        string? RangeNote = null);
}
