using DebtAman.Data.Models;
using DebtAman.Logic.Helpers;

namespace Debt_Aman_Project.Controls;

/// <summary>
/// كنترول بطاقة حركة واحدة (فاتورة أو سند قبض) القابل لإعادة الاستخدام في شاشة الحركات وكشف الحساب.
/// لا يتصل بأي Service أو قاعدة بيانات، بل يستقبل بيانات الحركة عبر Load ويطلق CardClicked عند الضغط.
/// </summary>
public partial class TransactionCardControl : ContentView
{
    // ثوابت العملة والنصوص المعتمدة.
    private static string CurrencySuffix => CurrencyHelper.Symbol;
    private const string PaidStatusText = "مدفوع";
    private const string PartialStatusText = "مسدد جزئياً";
    private const string UnpaidStatusText = "لم يسدد";

    // ألوان حالة «مسدد جزئياً» (أصفر دافئ مع نص بني غامق).
    private static readonly Color PartialBadgeBg = Color.FromArgb("#FCE59B");
    private static readonly Color PartialBadgeText = Color.FromArgb("#6B4700");

    // الحركة المعروضة حاليًا داخل البطاقة.
    private TransactionItem? _currentItem;

    /// <summary>
    /// حدث يُطلق عند الضغط على البطاقة نفسها ويمرّر بيانات الحركة للصفحة لفتح تفاصيل الفاتورة أو السند.
    /// </summary>
    public event EventHandler<TransactionItem>? CardClicked;

    /// <summary>
    /// يهيئ مكونات بطاقة الحركة.
    /// </summary>
    public TransactionCardControl()
    {
        InitializeComponent();
    }

    /// <summary>
    /// يعبّئ البطاقة ببيانات الحركة ويضبط مظهرها تلقائيًا حسب نوعها (سند قبض أو فاتورة).
    /// </summary>
    /// <param name="item">بيانات الحركة المراد عرضها.</param>
    public void Load(TransactionItem item)
    {
        _currentItem = item;
        CustomerNameLabel.Text = item.CustomerName;
        DateLabel.Text = FormatIssueDate(item.IssueDate);

        if (item.AccountType == CustomerAccountType.Supplier)
        {
            AccountTypeBadgeBorder.BackgroundColor = GetColorResource("BrandNavy");
            AccountTypeBadgeLabel.TextColor = Colors.White;
            AccountTypeBadgeLabel.Text = "مورد";
        }
        else
        {
            AccountTypeBadgeBorder.BackgroundColor = GetColorResource("LightSurfaceContainer");
            AccountTypeBadgeLabel.TextColor = GetColorResource("LightOnSurfaceVariant");
            AccountTypeBadgeLabel.Text = "عميل";
        }

        if (item.Type == TransactionType.PaymentBond)
        {
            ApplyPaymentBondLayout(item);
        }
        else
        {
            ApplyInvoiceLayout(item);
        }
    }

    /// <summary>
    /// يضبط البطاقة لشكل «سند قبض» (إطار أخضر + شارة #RC + المبلغ بالأخضر).
    /// </summary>
    private void ApplyPaymentBondLayout(TransactionItem item)
    {
        CardBorder.Stroke = GetColorResource("SuccessGreen");
        CodeBadgeBorder.BackgroundColor = GetColorResource("SuccessGreenContainer");
        CodeBadgeLabel.TextColor = GetColorResource("SuccessGreenOnContainer");
        CodeBadgeLabel.Text = $"#RC-{item.Number}";

        BondAmountLabel.Text = $"{item.Amount:N0} {CurrencySuffix}";
        BondAmountLabel.IsVisible = true;
        InvoiceStatusBadgeBorder.IsVisible = false;
        InvoiceSummaryBorder.IsVisible = false;
    }

    /// <summary>
    /// يضبط البطاقة لشكل «فاتورة» (إطار أحمر + شارة #INV + حالة السداد + ملخص الإجمالي والمدفوع والمتبقي).
    /// </summary>
    private void ApplyInvoiceLayout(TransactionItem item)
    {
        CardBorder.Stroke = GetColorResource("ErrorRed");
        CodeBadgeBorder.BackgroundColor = GetColorResource("ErrorRedContainer");
        CodeBadgeLabel.TextColor = GetColorResource("ErrorRedOnContainer");
        CodeBadgeLabel.Text = $"#INV-{item.Number}";

        BondAmountLabel.IsVisible = false;
        InvoiceStatusBadgeBorder.IsVisible = true;
        InvoiceSummaryBorder.IsVisible = true;

        decimal remaining = Math.Max(0m, item.Amount - item.SettledAmount);
        TotalLabel.Text = $"{item.Amount:N0} {CurrencySuffix}";
        PaidLabel.Text = $"{item.SettledAmount:N0} {CurrencySuffix}";
        RemainingLabel.Text = $"{remaining:N0} {CurrencySuffix}";
        RemainingLabel.TextColor = remaining > 0m
            ? GetColorResource("ErrorRed")
            : GetColorResource("LightOnSurface");

        ApplyInvoiceStatusBadge(item.Amount, item.SettledAmount);
    }

    /// <summary>
    /// يضبط شارة حالة السداد للفاتورة (مدفوع / مسدد جزئياً / لم يسدد).
    /// </summary>
    private void ApplyInvoiceStatusBadge(decimal total, decimal paid)
    {
        // مدفوع بالكامل (أخضر).
        if (paid >= total && total > 0m)
        {
            SetStatusBadge(GetColorResource("SuccessGreenContainer"), GetColorResource("SuccessGreenOnContainer"), "Icon_CheckCircle", PaidStatusText);
            return;
        }

        // مسدد جزئيًا (أصفر).
        if (paid > 0m)
        {
            SetStatusBadge(PartialBadgeBg, PartialBadgeText, "Icon_Info", PartialStatusText);
            return;
        }

        // لم يسدد بعد (أحمر).
        SetStatusBadge(GetColorResource("ErrorRed"), Colors.White, "Icon_Info", UnpaidStatusText);
    }

    private void SetStatusBadge(Color bgColor, Color fgColor, string iconKey, string text)
    {
        InvoiceStatusBadgeBorder.BackgroundColor = bgColor;
        InvoiceStatusLabel.TextColor = fgColor;
        InvoiceStatusLabel.Text = text;
        InvoiceStatusIconPath.Fill = fgColor;
        InvoiceStatusIconPath.Data = IconGeometryHelper.GetGeometry(iconKey);
    }

    /// <summary>
    /// يستخرج جزء التاريخ (yyyy-MM-dd) من تاريخ ISO8601 لعرضه بوضوح على البطاقة.
    /// </summary>
    private static string FormatIssueDate(string isoDate)
    {
        if (string.IsNullOrWhiteSpace(isoDate))
        {
            return string.Empty;
        }

        return isoDate.Length >= 10 ? isoDate[..10] : isoDate;
    }

    private static Color GetColorResource(string key)
    {
        if (Application.Current?.Resources.TryGetValue(key, out object? value) == true && value is Color color)
        {
            return color;
        }

        return Colors.Black;
    }

    private void OnCardTapped(object? sender, TappedEventArgs e)
    {
        if (_currentItem is not null)
        {
            CardClicked?.Invoke(this, _currentItem);
        }
    }
}
