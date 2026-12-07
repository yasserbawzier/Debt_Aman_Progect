using System.Net;
using System.Text;
using DebtAman.Data.Models;
using DebtAman.Logic.Models;

namespace DebtAman.Logic.Services;

/// <summary>
/// خدمة طبقة المنطق المسؤولة عن بناء مستند HTML/CSS عربي (RTL) مقسّم إلى صفحات A4 دقيقة
/// بحيث تحتوي كل صفحة على الرأس (الشعار واسم المتجر) ورأس جدول الحركات والتذييل مع ترقيم الصفحات،
/// وتحتوي الصفحة الأولى فقط على بيانات العميل وفترة الكشف، والصفحة الأخيرة على ملخص الإجماليات.
/// </summary>
public class StatementPdfService
{
    private const string CurrencySuffix = "ر.ي";

    // عدد الصفوف المحسوب بدقة لكل صفحة A4 لضمان عدم قص أي صف أو خروج الملخص عن الصفحة.
    private const int MaxRowsSinglePageWithSummary = 11;
    private const int MaxRowsFirstPageNoSummary = 12;
    private const int MaxRowsMiddlePageNoSummary = 16;
    private const int MaxRowsLastPageWithSummary = 13;

    /// <summary>
    /// يبني نص HTML الكامل لكشف حساب العميل مقسمًا إلى صفحات A4 جاهزة للتحويل إلى PDF على أندرويد وويندوز.
    /// </summary>
    public string BuildStatementHtml(StatementPdfData data, string? cairoRegularBase64 = null, string? cairoBoldBase64 = null)
    {
        // نجهّز الصفوف مع الرصيد التراكمي من الأقدم للأحدث ثم نقسّمها على صفحات A4.
        List<StatementRowEntry> allRows = BuildRowsWithRunningBalance(data.Transactions);
        List<List<StatementRowEntry>> pages = PaginateRows(allRows);
        int totalPages = pages.Count;

        string logoDataUri = data.LogoBytes is { Length: > 0 }
            ? $"data:image/png;base64,{Convert.ToBase64String(data.LogoBytes)}"
            : string.Empty;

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

        for (int pageIndex = 0; pageIndex < totalPages; pageIndex++)
        {
            bool isFirstPage = pageIndex == 0;
            bool isLastPage = pageIndex == totalPages - 1;
            AppendPageHtml(sb, data, logoDataUri, pages[pageIndex], pageIndex + 1, totalPages, isFirstPage, isLastPage);
        }

        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    /// <summary>
    /// يحسب الرصيد التراكمي لكل حركة بالترتيب من الأقدم للأحدث قبل تقسيم الصفحات.
    /// </summary>
    private static List<StatementRowEntry> BuildRowsWithRunningBalance(List<TransactionItem> transactions)
    {
        var rows = new List<StatementRowEntry>(transactions.Count);
        decimal runningBalance = 0m;

        foreach (TransactionItem item in transactions)
        {
            bool isInvoice = item.Type == TransactionType.Invoice;
            runningBalance += isInvoice ? item.Amount : -item.Amount;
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
        bool isLastPage)
    {
        string pageClass = isLastPage ? "pdf-page last-page" : "pdf-page";
        sb.AppendLine($"<div class=\"{pageClass}\">");
        sb.AppendLine("  <div class=\"page-body\">");

        // 1. الرأس الثابت في كل صفحة (اسم المتجر ورقمه + شعار أمان الديون).
        AppendTopHeader(sb, data, logoDataUri);

        // 2. في الصفحة الأولى فقط: شريط «كشف حساب» + بطاقتي بيانات العميل وفترة الكشف + عنوان الحركات.
        if (isFirstPage)
        {
            AppendFirstPageIntro(sb, data);
        }

        // 3. جدول الحركات (مع تكرار أسماء الأعمدة في بداية كل صفحة).
        AppendTransactionsTable(sb, pageRows, data.DetailedInvoiceSummaries, isFirstPage);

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

    private static void AppendFirstPageIntro(StringBuilder sb, StatementPdfData data)
    {
        // الشريط الكحلي الرئيسي.
        sb.AppendLine("    <div class=\"banner\">");
        sb.AppendLine("      <div class=\"banner-title\">كشف حساب</div>");
        sb.AppendLine($"      <div class=\"banner-date\">تاريخ الإصدار: {data.GeneratedAt:yyyy-MM-dd &bull; HH:mm}</div>");
        sb.AppendLine("    </div>");

        // بطاقتا بيانات العميل وفترة الكشف.
        sb.AppendLine("    <div class=\"cards-row\">");
        sb.AppendLine("      <div class=\"info-card\">");
        sb.AppendLine("        <div class=\"card-title\">بيانات العميل</div>");
        sb.AppendLine("        <div class=\"customer-grid\">");
        sb.AppendLine($"          <div><div class=\"field-label\">اسم العميل</div><div class=\"field-value\">{Escape(data.CustomerName)}</div></div>");
        sb.AppendLine($"          <div><div class=\"field-label\">رقم العميل</div><div class=\"field-value\" style=\"direction:ltr;\">{Escape(string.IsNullOrWhiteSpace(data.CustomerPhone) ? "—" : data.CustomerPhone)}</div></div>");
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
        bool isFirstPage)
    {
        string wrapClass = isFirstPage ? "table-wrap" : "table-wrap cont-table";
        sb.AppendLine($"    <div class=\"{wrapClass}\"><table>");
        sb.AppendLine("      <thead><tr><th style=\"width:16%;\">رقم الحركة</th><th style=\"width:15%;\">التاريخ</th><th>البيان</th><th style=\"width:17%;\">المبلغ</th><th style=\"width:18%;\">الرصيد الحالي</th></tr></thead>");
        sb.AppendLine("      <tbody>");

        if (pageRows.Count == 0)
        {
            sb.AppendLine("        <tr><td colspan=\"5\" class=\"empty-row\">لا توجد حركات ضمن هذه الفترة.</td></tr>");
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

                sb.AppendLine("        <tr>");
                sb.AppendLine($"          <td><span class=\"{pillClass}\">{codeText}</span></td>");
                sb.AppendLine($"          <td style=\"direction:ltr;\">{Escape(dateText)}</td>");
                sb.AppendLine($"          <td class=\"desc-col\">{descHtml}</td>");
                sb.AppendLine($"          <td class=\"{amtClass}\">{item.Amount:N0} {CurrencySuffix}</td>");
                sb.AppendLine($"          <td style=\"font-weight:700;color:{balColor};\">{Math.Abs(entry.RunningBalance):N0} {CurrencySuffix}</td>");
                sb.AppendLine("        </tr>");
            }
        }

        sb.AppendLine("      </tbody></table></div>");
    }

    private static void AppendSummaryCard(StringBuilder sb, StatementPdfData data)
    {
        string netLabel = data.NetBalance > 0m
            ? "الرصيد المتبقي المستحق"
            : data.NetBalance < 0m
                ? "رصيد دائن للعميل"
                : "الحساب مسدّد بالكامل";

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
                padding-bottom: 10px;
                border-bottom: 1.5px solid #001D37;
            }
            .store-info { text-align: right; }
            .store-caption { font-size: 10.5px; color: #64748B; }
            .store-name { font-size: 19px; font-weight: 700; color: #001D37; margin: 1px 0 4px; }
            .store-phone {
                display: inline-block;
                background: #F1F5F9;
                color: #0F172A;
                font-size: 10.5px;
                font-weight: 700;
                padding: 2px 10px;
                border-radius: 999px;
                direction: ltr;
            }
            .brand-box { display: flex; align-items: center; gap: 10px; text-align: left; }
            .brand-title { font-size: 21px; font-weight: 700; color: #001D37; }
            .brand-sub { font-size: 10.5px; color: #64748B; }
            .brand-logo { width: 46px; height: 46px; border-radius: 12px; object-fit: cover; }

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
