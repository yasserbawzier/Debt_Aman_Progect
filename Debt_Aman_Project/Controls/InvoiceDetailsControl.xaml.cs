using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
using DebtAman.Logic.Helpers;

namespace Debt_Aman_Project.Controls;

/// <summary>
/// كنترول النافذة المنبثقة لتفاصيل الفاتورة (يدعم الفاتورة السريعة والفاتورة التفصيلية بأصنافها).
/// لا يتصل بأي Service أو قاعدة بيانات، بل يستقبل بيانات الفاتورة والأصناف عبر Load ويطلق أحداثًا للصفحة.
/// </summary>
public partial class InvoiceDetailsControl : ContentView
{
    // ثوابت النصوص والعملة (الريال اليمني).
    private static string CurrencySuffix => CurrencyHelper.Symbol;
    private const string QuickSubtitle = "فاتورة سريعة";
    private const string DetailedSalesSubtitle = "فاتورة مبيعات تفصيلية";
    private const string DetailedPurchasesSubtitle = "فاتورة مشتريات تفصيلية";
    private const string NoPhoneText = "بدون رقم هاتف";
    private const string NoNotesText = "لا توجد ملاحظات";

    // بيانات الفاتورة وأصنافها المعروضة حاليًا.
    private TransactionItem? _currentInvoice;
    private List<InvoiceItem>? _currentItems;

    /// <summary>الأصناف المحمّلة حاليًا (تُستخدم عند بناء رسالة واتساب أو SMS للفاتورة التفصيلية).</summary>
    public List<InvoiceItem>? CurrentItems => _currentItems;

    /// <summary>حدث عند الضغط على «إرسال رسالة واتساب».</summary>
    public event EventHandler<TransactionItem>? WhatsAppClicked;

    /// <summary>حدث عند الضغط على «إرسال رسالة SMS».</summary>
    public event EventHandler<TransactionItem>? SmsClicked;

    /// <summary>حدث عند الضغط على «تعديل».</summary>
    public event EventHandler<TransactionItem>? EditClicked;

    /// <summary>حدث عند الضغط على «حذف».</summary>
    public event EventHandler<TransactionItem>? DeleteClicked;

    /// <summary>حدث عند إغلاق النافذة بزر X أو بالضغط على الخلفية المظللة.</summary>
    public event EventHandler? Closed;

    /// <summary>
    /// يهيئ كنترول تفاصيل الفاتورة ويحمّل الأيقونات.
    /// </summary>
    public InvoiceDetailsControl()
    {
        InitializeComponent();
        InitializeIcons();
        PopupLayoutHelper.AttachAdaptiveScrollHeight(this, BodyScrollView, hasFooterButton: false);
    }

    /// <summary>
    /// يعبّئ النافذة المنبثقة ببيانات الفاتورة ويعرض جدول الأصناف تلقائيًا إذا كانت تفصيلية.
    /// </summary>
    /// <param name="invoiceTransaction">بيانات حركة الفاتورة.</param>
    /// <param name="items">قائمة أصناف الفاتورة التفصيلية (أو null للفاتورة السريعة).</param>
    public void Load(TransactionItem invoiceTransaction, List<InvoiceItem>? items = null)
    {
        _currentInvoice = invoiceTransaction;
        _currentItems = items;

        bool isSupplier = AccountTypeLabels.IsSupplier(invoiceTransaction.AccountType);
        string detailedSubtitle = isSupplier ? DetailedPurchasesSubtitle : DetailedSalesSubtitle;
        InvoiceTypeSubtitleLabel.Text = invoiceTransaction.IsDetailed ? detailedSubtitle : QuickSubtitle;
        AccountNameFieldLabel.Text = AccountTypeLabels.NameField(invoiceTransaction.AccountType);
        AccountPhoneFieldLabel.Text = AccountTypeLabels.PhoneField(invoiceTransaction.AccountType);
        InvoiceCodeLabel.Text = $"#INV-{invoiceTransaction.Number}";
        AmountLabel.Text = $"{invoiceTransaction.Amount:N0} {CurrencySuffix}";
        CustomerNameLabel.Text = invoiceTransaction.CustomerName;
        DateLabel.Text = invoiceTransaction.IssueDate.Length >= 10
            ? invoiceTransaction.IssueDate[..10]
            : invoiceTransaction.IssueDate;
        PhoneLabel.Text = string.IsNullOrWhiteSpace(invoiceTransaction.CustomerPhone)
            ? NoPhoneText
            : invoiceTransaction.CustomerPhone;
        NotesLabel.Text = string.IsNullOrWhiteSpace(invoiceTransaction.Notes)
            ? NoNotesText
            : invoiceTransaction.Notes;

        RenderItemsTable(invoiceTransaction.Amount, items);
    }

    /// <summary>
    /// يبني جدول عناصر الفاتورة إذا كانت تفصيلية وبها أصناف، ويخفيه للفاتورة السريعة.
    /// </summary>
    private void RenderItemsTable(decimal totalAmount, List<InvoiceItem>? items)
    {
        ItemsRowsContainer.Children.Clear();

        if (items is null || items.Count == 0)
        {
            ItemsSection.IsVisible = false;
            return;
        }

        ItemsSection.IsVisible = true;
        ItemsCountLabel.Text = $"{items.Count} أصناف";
        GrandTotalLabel.Text = $"{totalAmount:N0} {CurrencySuffix}";

        Color dividerColor = GetColorResource("LightOutlineVariant");
        foreach (InvoiceItem item in items)
        {
            decimal lineTotal = InvoiceItemCalculator.CalculateLineTotal(item.Quantity, item.UnitPrice);
            ItemsRowsContainer.Children.Add(BuildItemRowView(item, lineTotal, dividerColor));
            ItemsRowsContainer.Children.Add(new BoxView { HeightRequest = 1, Color = dividerColor });
        }
    }

    /// <summary>
    /// يبني صفًا واحدًا في جدول عناصر الفاتورة بأعمدة فاصلة (المنتج | الكمية | السعر | الإجمالي).
    /// </summary>
    private View BuildItemRowView(InvoiceItem item, decimal lineTotal, Color dividerColor)
    {
        Color textColor = GetColorResource("LightOnSurface");
        Color redColor = GetColorResource("ErrorRed");

        var rowGrid = new Grid
        {
            Padding = new Thickness(10, 9),
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(2.2, GridUnitType.Star)),
                new ColumnDefinition(new GridLength(1, GridUnitType.Absolute)),
                new ColumnDefinition(new GridLength(0.9, GridUnitType.Star)),
                new ColumnDefinition(new GridLength(1, GridUnitType.Absolute)),
                new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
                new ColumnDefinition(new GridLength(1, GridUnitType.Absolute)),
                new ColumnDefinition(new GridLength(1.1, GridUnitType.Star))
            }
        };

        rowGrid.Add(CreateCellLabel(item.ItemName, "CairoSemiBold", textColor, TextAlignment.Start), 0);
        rowGrid.Add(new BoxView { WidthRequest = 1, Color = dividerColor }, 1);
        rowGrid.Add(CreateCellLabel($"{item.Quantity:0.##}", "CairoSemiBold", textColor, TextAlignment.Center), 2);
        rowGrid.Add(new BoxView { WidthRequest = 1, Color = dividerColor }, 3);
        rowGrid.Add(CreateCellLabel($"{item.UnitPrice:N0}", "CairoSemiBold", textColor, TextAlignment.Center), 4);
        rowGrid.Add(new BoxView { WidthRequest = 1, Color = dividerColor }, 5);
        rowGrid.Add(CreateCellLabel($"{lineTotal:N0}", "CairoBold", redColor, TextAlignment.Center), 6);

        return rowGrid;
    }

    private static Label CreateCellLabel(string text, string fontFamily, Color color, TextAlignment alignment)
    {
        return new Label
        {
            Text = text,
            FontFamily = fontFamily,
            FontSize = 12,
            TextColor = color,
            HorizontalTextAlignment = alignment,
            VerticalOptions = LayoutOptions.Center
        };
    }

    private void InitializeIcons()
    {
        CloseIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Close");
        BannerIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ReceiptLong");
        PersonIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Person");
        CalendarIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Calendar");
        PhoneIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Call");
        NotesIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Notes");
        WhatsAppIconPath.Data = IconGeometryHelper.GetGeometry("Icon_WhatsApp");
        SmsIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Notes");
        EditIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Edit");
        DeleteIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Delete");
    }

    private static Color GetColorResource(string key)
    {
        if (Application.Current?.Resources.TryGetValue(key, out object? value) == true && value is Color color)
        {
            return color;
        }

        return Colors.Black;
    }

    private void OnWhatsAppTapped(object? sender, TappedEventArgs e)
    {
        if (_currentInvoice is not null) WhatsAppClicked?.Invoke(this, _currentInvoice);
    }

    private void OnSmsTapped(object? sender, TappedEventArgs e)
    {
        if (_currentInvoice is not null) SmsClicked?.Invoke(this, _currentInvoice);
    }

    private void OnEditTapped(object? sender, TappedEventArgs e)
    {
        if (_currentInvoice is not null) EditClicked?.Invoke(this, _currentInvoice);
    }

    private void OnDeleteTapped(object? sender, TappedEventArgs e)
    {
        if (_currentInvoice is not null) DeleteClicked?.Invoke(this, _currentInvoice);
    }

    private void OnCloseTapped(object? sender, TappedEventArgs e) => Closed?.Invoke(this, EventArgs.Empty);

    private void OnBackdropTapped(object? sender, TappedEventArgs e) => Closed?.Invoke(this, EventArgs.Empty);
}
