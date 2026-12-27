using System.Globalization;
using Debt_Aman_Project.Helpers;
using DebtAman.Data.Models;
using DebtAman.Logic.Helpers;
using DebtAman.Logic.Services;
using Microsoft.Maui.Controls.Shapes;

namespace Debt_Aman_Project.Controls;

/// <summary>
/// كنترول النافذة المنبثقة لإضافة فاتورة جديدة (سريعة أو تفصيلية) للعميل.
/// يدعم التنقل السريع بزر Enter، وبناء جدول الأصناف بأعمدة فاصلة وزر حذف لكل صنف، والحفظ عبر InvoiceService.
/// </summary>
public partial class AddInvoiceControl : ContentView
{
    // ثوابت القيم الافتراضية والعملة (الريال اليمني).
    private const string DefaultQuantityText = "1";
    private const string DefaultPriceText = "0";
    private static string CurrencySuffix => CurrencyHelper.Symbol;

    // خدمة الفواتير من طبقة المنطق والعميل المختار حاليًا.
    private InvoiceService? _invoiceService;
    private Customer? _customer;
    private Invoice? _editingInvoice;

    // قائمة الأصناف المضافة في الفاتورة التفصيلية وحالة الوضع الحالي وحارس منع تكرار الحفظ.
    private readonly List<InvoiceItem> _items = new();
    private bool _isDetailedMode;
    private bool _isSaving;
    private bool _isApplyingSuggestion;
    private int _suggestionVersion;
    private const double BusyOpacity = 0.6;
    private const int SuggestionDebounceMs = 120;

    /// <summary>
    /// حدث يُطلق بعد نجاح حفظ الفاتورة في قاعدة البيانات لتقوم الصفحة بتحديث رصيد العميل.
    /// </summary>
    public event EventHandler<Invoice>? Saved;

    /// <summary>
    /// حدث يُطلق عند إغلاق النافذة المنبثقة بزر X أو بالضغط على الخلفية المظللة.
    /// </summary>
    public event EventHandler? Cancelled;

    /// <summary>
    /// يهيئ كنترول إضافة الفاتورة ويحمّل الأيقونات.
    /// </summary>
    public AddInvoiceControl()
    {
        InitializeComponent();
        InitializeIcons();
        PopupLayoutHelper.AttachAdaptiveScrollHeight(this, BodyScrollView, hasFooterButton: true);

        // نفعّل تنسيق فواصل الآلاف على حقلي قيمة الفاتورة السريعة وسعر الصنف فقط (دون الكمية).
        EntryDigitFormattingHelper.AttachAmountFormatting(QuickAmountEntry, ItemPriceEntry);
    }

    /// <summary>
    /// يجهّز النافذة المنبثقة لفاتورة سريعة جديدة لعميل محدد ويضع التركيز تلقائيًا على حقل القيمة.
    /// </summary>
    /// <param name="invoiceService">خدمة الفواتير في طبقة المنطق.</param>
    /// <param name="customer">العميل الذي تُسجّل له الفاتورة.</param>
    public void Load(InvoiceService invoiceService, Customer customer)
    {
        _invoiceService = invoiceService;
        _customer = customer;
        _editingInvoice = null;
        _isSaving = false;
        SaveButtonBorder.Opacity = 1;
        bool isSupplier = AccountTypeLabels.IsSupplier(customer.AccountType);
        TitleLabel.Text = "إضافة فاتورة";
        SubtitleLabel.Text = isSupplier ? "تسجيل فاتورة مشتريات أو دين جديد" : "تسجيل فاتورة مبيعات أو دين جديد";
        HeroTitleLabel.Text = "فاتورة جديدة";
        HeroSubtitleLabel.Text = "حدد نوع الفاتورة وأدخل البيانات المطلوبة";
        AccountNameFieldLabel.Text = AccountTypeLabels.NameField(customer.AccountType);
        QuickAmountCurrencyLabel.Text = CurrencySuffix;
        ItemPriceCurrencyLabel.Text = CurrencySuffix;
        SaveButtonLabel.Text = "حفظ";
        CustomerNameLabel.Text = customer.Name;

        // نفرّغ جميع الحقول والأصناف والأخطاء السابقة.
        QuickAmountEntry.Text = string.Empty;
        NotesEntry.Text = string.Empty;
        _items.Clear();
        ResetItemInputs();
        RebuildItemsTable();
        HideErrors();

        // تبدأ النافذة دائمًا في وضع «فاتورة سريعة» مع التركيز على حقل القيمة.
        SetMode(isDetailed: false);
    }

    /// <summary>
    /// يجهّز النافذة المنبثقة لتعديل فاتورة حالية (سريعة أو تفصيلية بأصنافها) مع تعبئة بياناتها.
    /// </summary>
    public void LoadForEdit(InvoiceService invoiceService, Customer customer, Invoice existingInvoice)
    {
        _invoiceService = invoiceService;
        _customer = customer;
        _editingInvoice = existingInvoice;
        _isSaving = false;
        SaveButtonBorder.Opacity = 1;
        TitleLabel.Text = $"تعديل فاتورة #INV-{existingInvoice.InvoiceNumber}";
        SubtitleLabel.Text = "تعديل بيانات ومبلغ الفاتورة";
        HeroTitleLabel.Text = "تعديل الفاتورة";
        HeroSubtitleLabel.Text = "عدّل بيانات أو أصناف الفاتورة ثم احفظ التعديلات";
        AccountNameFieldLabel.Text = AccountTypeLabels.NameField(customer.AccountType);
        QuickAmountCurrencyLabel.Text = CurrencySuffix;
        ItemPriceCurrencyLabel.Text = CurrencySuffix;
        SaveButtonLabel.Text = "حفظ التعديل";
        CustomerNameLabel.Text = customer.Name;
        NotesEntry.Text = existingInvoice.Notes ?? string.Empty;

        _items.Clear();
        ResetItemInputs();
        HideErrors();

        QuickAmountEntry.Text = Math.Round(existingInvoice.Total, 0, MidpointRounding.AwayFromZero).ToString("N0", CultureInfo.InvariantCulture);

        if (existingInvoice.IsDetailed && existingInvoice.Items is { Count: > 0 })
        {
            foreach (InvoiceItem item in existingInvoice.Items)
            {
                _items.Add(new InvoiceItem
                {
                    ItemName = item.ItemName,
                    Quantity = item.Quantity,
                    UnitPrice = item.UnitPrice
                });
            }

            RebuildItemsTable();
            SetMode(isDetailed: true);
        }
        else
        {
            RebuildItemsTable();
            SetMode(isDetailed: false);
        }
    }

    /// <summary>
    /// يحفظ الفاتورة (سريعة أو تفصيلية) عبر InvoiceService ويعرض أي رسالة خطأ للمستخدم.
    /// </summary>
    public async Task<bool> SaveAsync()
    {
        // نمنع تكرار تسجيل الفاتورة عند الضغط السريع مرتين (بما في ذلك أثناء نافذة تنبيه سقف الدين).
        if (_isSaving)
        {
            return false;
        }

        HideErrors();

        if (_invoiceService is null || _customer is null)
        {
            ShowError("تعذّر تجهيز بيانات الحساب أو خدمة الفواتير.");
            return false;
        }

        _isSaving = true;
        SaveButtonBorder.Opacity = BusyOpacity;
        try
        {
            return _isDetailedMode
                ? await SaveDetailedInvoiceAsync()
                : await SaveQuickInvoiceAsync();
        }
        finally
        {
            SaveButtonBorder.Opacity = 1;
            _isSaving = false;
        }
    }

    /// <summary>
    /// يبدّل بين وضع الفاتورة السريعة ووضع الفاتورة التفصيلية ويضبط الألوان والتركيز.
    /// </summary>
    private void SetMode(bool isDetailed)
    {
        _isDetailedMode = isDetailed;
        HideErrors();

        QuickAmountSection.IsVisible = !isDetailed;
        DetailedSection.IsVisible = isDetailed;
        if (!isDetailed)
        {
            ClearItemSuggestions();
        }
        UpdateModeButtonsStyle(isDetailed);

        // عند الفاتورة السريعة نضع التركيز على القيمة، وعند التفصيلية على اسم المنتج مع فتح الكيبورد.
        KeyboardHelper.FocusWithKeyboard(isDetailed ? ItemNameEntry : QuickAmountEntry);
    }

    /// <summary>
    /// يحدّث ألوان زري التبديل بين الفاتورة السريعة والفاتورة التفصيلية.
    /// </summary>
    private void UpdateModeButtonsStyle(bool isDetailed)
    {
        Color activeBg = GetColorResource("ErrorRed");
        Color inactiveBg = GetColorResource("LightSurfaceLowest");
        Color inactiveStroke = GetColorResource("LightOutlineVariant");
        Color inactiveText = GetColorResource("LightOnSurface");

        QuickModeButton.BackgroundColor = isDetailed ? inactiveBg : activeBg;
        QuickModeButton.Stroke = isDetailed ? inactiveStroke : activeBg;
        QuickModeLabel.TextColor = isDetailed ? inactiveText : Colors.White;
        QuickModeIconPath.Fill = isDetailed ? inactiveText : Colors.White;

        DetailedModeButton.BackgroundColor = isDetailed ? activeBg : inactiveBg;
        DetailedModeButton.Stroke = isDetailed ? activeBg : inactiveStroke;
        DetailedModeLabel.TextColor = isDetailed ? Colors.White : inactiveText;
        DetailedModeIconPath.Fill = isDetailed ? Colors.White : inactiveText;
    }

    /// <summary>
    /// يحفظ فاتورة سريعة بعد قراءة المبلغ والتحقق منه.
    /// </summary>
    private async Task<bool> SaveQuickInvoiceAsync()
    {
        if (!DigitNormalizer.TryParseAmount(QuickAmountEntry.Text, out decimal amount) || amount <= 0m)
        {
            ShowError("يرجى إدخال قيمة فاتورة صحيحة أكبر من صفر.");
            QuickAmountEntry.Focus();
            return false;
        }

        decimal creditCheckAmount = _editingInvoice is null ? amount : amount - _editingInvoice.Total;
        string? creditWarning = _invoiceService!.BuildCreditLimitWarningMessage(_customer!, creditCheckAmount);
        if (!await ConfirmCreditLimitIfExceededAsync(creditWarning))
        {
            return false;
        }

        if (_editingInvoice is not null)
        {
            var editedInvoice = new Invoice
            {
                Id = _editingInvoice.Id,
                InvoiceNumber = _editingInvoice.InvoiceNumber,
                CustomerId = _editingInvoice.CustomerId,
                IssueDate = _editingInvoice.IssueDate,
                Total = amount,
                Notes = NotesEntry.Text
            };

            return await ExecuteSaveAsync(() => _invoiceService!.UpdateQuickAsync(editedInvoice));
        }

        var invoice = new Invoice
        {
            CustomerId = _customer!.Id,
            Total = amount,
            Notes = NotesEntry.Text
        };

        return await ExecuteSaveAsync(() => _invoiceService!.AddQuickAsync(invoice));
    }

    /// <summary>
    /// يحفظ فاتورة تفصيلية بأصنافها عبر InvoiceService.
    /// </summary>
    private async Task<bool> SaveDetailedInvoiceAsync()
    {
        if (_items.Count == 0)
        {
            ShowError("يرجى إضافة صنف واحد على الأقل قبل حفظ الفاتورة التفصيلية.");
            ItemNameEntry.Focus();
            return false;
        }

        decimal newTotal = InvoiceItemCalculator.CalculateInvoiceTotal(_items);
        decimal creditCheckAmount = _editingInvoice is null ? newTotal : newTotal - _editingInvoice.Total;
        string? creditWarning = _invoiceService!.BuildCreditLimitWarningMessage(_customer!, creditCheckAmount);
        if (!await ConfirmCreditLimitIfExceededAsync(creditWarning))
        {
            return false;
        }

        if (_editingInvoice is not null)
        {
            var editedInvoice = new Invoice
            {
                Id = _editingInvoice.Id,
                InvoiceNumber = _editingInvoice.InvoiceNumber,
                CustomerId = _editingInvoice.CustomerId,
                IssueDate = _editingInvoice.IssueDate,
                Notes = NotesEntry.Text,
                Items = new List<InvoiceItem>(_items)
            };

            return await ExecuteSaveAsync(() => _invoiceService!.UpdateDetailedAsync(editedInvoice));
        }

        var invoice = new Invoice
        {
            CustomerId = _customer!.Id,
            Notes = NotesEntry.Text,
            Items = new List<InvoiceItem>(_items)
        };

        return await ExecuteSaveAsync(() => _invoiceService!.AddDetailedAsync(invoice));
    }

    /// <summary>
    /// يعرض رسالة تأكيد واضحة للتاجر إذا تجاوزت الفاتورة الحد الائتماني المسموح للعميل.
    /// </summary>
    private static async Task<bool> ConfirmCreditLimitIfExceededAsync(string? warningMessage)
    {
        if (string.IsNullOrEmpty(warningMessage))
        {
            return true;
        }

        Page? currentPage = Shell.Current?.CurrentPage ?? Application.Current?.Windows.FirstOrDefault()?.Page;
        if (currentPage is null)
        {
            return true;
        }

        try
        {
            return await currentPage.DisplayAlertAsync(
                "تنبيه سقف الدين",
                warningMessage,
                "حفظ رغم التجاوز",
                "إلغاء");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"تعذّر عرض تنبيه سقف الدين: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// ينفّذ دالة الحفظ ويعالج رسائل التحقق والأخطاء ويطلق حدث Saved عند النجاح.
    /// </summary>
    private async Task<bool> ExecuteSaveAsync(Func<Task<Invoice>> saveAction)
    {
        try
        {
            Invoice savedInvoice = await saveAction();
            KeyboardHelper.HideKeyboard(QuickAmountEntry, ItemNameEntry, ItemQuantityEntry, ItemPriceEntry, NotesEntry);
            Saved?.Invoke(this, savedInvoice);
            return true;
        }
        catch (ArgumentException ex)
        {
            ShowError(ex.Message);
            return false;
        }
        catch (Exception)
        {
            ShowError("حدث خطأ أثناء حفظ الفاتورة. يرجى المحاولة مرة أخرى.");
            return false;
        }
    }

    /// <summary>
    /// يضيف الصنف الحالي إلى جدول الأصناف، وينبّه المستخدم إذا كان السعر صفرًا، ثم يعيد التركيز لاسم المنتج.
    /// </summary>
    private void AddCurrentItem()
    {
        ItemErrorLabel.IsVisible = false;

        string itemName = (ItemNameEntry.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(itemName))
        {
            ShowItemError("يرجى إدخال اسم المنتج.");
            ItemNameEntry.Focus();
            return;
        }

        // الكمية الافتراضية 1 إذا تركها المستخدم فارغة.
        string rawQuantity = string.IsNullOrWhiteSpace(ItemQuantityEntry.Text) ? DefaultQuantityText : ItemQuantityEntry.Text;
        if (!TryParseDecimal(rawQuantity, out decimal quantity) || quantity <= 0m)
        {
            ShowItemError("يرجى إدخال كمية صحيحة أكبر من صفر.");
            ItemQuantityEntry.Focus();
            return;
        }

        // تنبيه واضح إذا كانت قيمة السعر صفرًا أو غير صالحة.
        if (!DigitNormalizer.TryParseAmount(ItemPriceEntry.Text, out decimal unitPrice) || unitPrice <= 0m)
        {
            ShowItemError("انتبه! سعر الصنف صفر، يرجى إدخال سعر أكبر من صفر.");
            ItemPriceEntry.Focus();
            return;
        }

        // نضيف الصنف للقائمة ونعيد بناء الجدول وتحديث الإجمالي الكلي.
        _items.Add(new InvoiceItem { ItemName = itemName, Quantity = quantity, UnitPrice = unitPrice });
        RebuildItemsTable();

        // نفرّغ حقول الصنف (الكمية 1 والسعر 0) ونعيد التركيز فورًا لاسم المنتج لإضافة الصنف التالي.
        ResetItemInputs();
        Dispatcher.Dispatch(() => ItemNameEntry.Focus());
    }

    /// <summary>
    /// يعيد بناء صفوف جدول الأصناف بالأعمدة الفاصلة ويحدّث الإجمالي الكلي بالريال اليمني.
    /// </summary>
    private void RebuildItemsTable()
    {
        ItemsRowsContainer.Children.Clear();
        ItemsTableBorder.IsVisible = _items.Count > 0;

        decimal grandTotal = 0m;
        foreach (InvoiceItem item in _items)
        {
            decimal lineTotal = InvoiceItemCalculator.CalculateLineTotal(item.Quantity, item.UnitPrice);
            grandTotal += lineTotal;
            ItemsRowsContainer.Children.Add(BuildItemRowView(item, lineTotal));
            ItemsRowsContainer.Children.Add(new BoxView { HeightRequest = 1, Color = GetColorResource("LightOutlineVariant") });
        }

        GrandTotalLabel.Text = $"{grandTotal:N0} {CurrencySuffix}";
    }

    /// <summary>
    /// يبني صفًا واحدًا في جدول الأصناف مع أعمدة فاصلة (المنتج | الكمية | السعر | الإجمالي | زر الحذف).
    /// </summary>
    private View BuildItemRowView(InvoiceItem item, decimal lineTotal)
    {
        Color dividerColor = GetColorResource("LightOutlineVariant");
        Color textColor = GetColorResource("LightOnSurface");
        Color redColor = GetColorResource("ErrorRed");

        var rowGrid = new Grid
        {
            Padding = new Thickness(8, 8),
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(2.2, GridUnitType.Star)),
                new ColumnDefinition(new GridLength(1, GridUnitType.Absolute)),
                new ColumnDefinition(new GridLength(0.85, GridUnitType.Star)),
                new ColumnDefinition(new GridLength(1, GridUnitType.Absolute)),
                new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
                new ColumnDefinition(new GridLength(1, GridUnitType.Absolute)),
                new ColumnDefinition(new GridLength(1.1, GridUnitType.Star)),
                new ColumnDefinition(new GridLength(1, GridUnitType.Absolute)),
                new ColumnDefinition(new GridLength(38, GridUnitType.Absolute))
            }
        };

        rowGrid.Add(CreateCellLabel(item.ItemName, "CairoSemiBold", textColor, TextAlignment.Start), 0);
        rowGrid.Add(CreateColumnDivider(dividerColor), 1);
        rowGrid.Add(CreateCellLabel($"{item.Quantity:0.##}", "CairoSemiBold", textColor, TextAlignment.Center), 2);
        rowGrid.Add(CreateColumnDivider(dividerColor), 3);
        rowGrid.Add(CreateCellLabel($"{item.UnitPrice:N0}", "CairoSemiBold", textColor, TextAlignment.Center), 4);
        rowGrid.Add(CreateColumnDivider(dividerColor), 5);
        rowGrid.Add(CreateCellLabel($"{lineTotal:N0}", "CairoBold", redColor, TextAlignment.Center), 6);
        rowGrid.Add(CreateColumnDivider(dividerColor), 7);
        rowGrid.Add(CreateDeleteItemButton(item, redColor), 8);

        return rowGrid;
    }

    /// <summary>
    /// ينشئ خلية نصية لصف جدول الأصناف.
    /// </summary>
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

    /// <summary>
    /// ينشئ فاصلًا عموديًا رفيعًا بين أعمدة جدول الأصناف.
    /// </summary>
    private static BoxView CreateColumnDivider(Color color)
    {
        return new BoxView { WidthRequest = 1, Color = color };
    }

    /// <summary>
    /// ينشئ زر سلة حذف أحمر تظهر له خلفية حمراء خفيفة عند التأشير أو الضغط عليه.
    /// </summary>
    private View CreateDeleteItemButton(InvoiceItem item, Color redColor)
    {
        Color hoverBackground = GetColorResource("ErrorRedContainer");

        var deleteIcon = new Microsoft.Maui.Controls.Shapes.Path
        {
            Data = IconGeometryHelper.GetGeometry("Icon_Delete"),
            Fill = redColor,
            WidthRequest = 16,
            HeightRequest = 16,
            Aspect = Stretch.Uniform,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };

        var container = new Border
        {
            BackgroundColor = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            WidthRequest = 28,
            HeightRequest = 28,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Content = deleteIcon
        };

        // عند التأشير على السلة تظهر خلفية حمراء خفيفة، وتختفي عند مغادرة المؤشر.
        var pointerGesture = new PointerGestureRecognizer();
        pointerGesture.PointerEntered += (_, _) => container.BackgroundColor = hoverBackground;
        pointerGesture.PointerExited += (_, _) => container.BackgroundColor = Colors.Transparent;
        container.GestureRecognizers.Add(pointerGesture);

        var tapGesture = new TapGestureRecognizer();
        tapGesture.Tapped += async (_, _) =>
        {
            await SafeUiHelper.RunSafeAsync(async () =>
            {
                container.BackgroundColor = hoverBackground;
                await container.ScaleToAsync(0.88, 60);
                _items.Remove(item);
                RebuildItemsTable();
            }, nameof(CreateDeleteItemButton));
        };
        container.GestureRecognizers.Add(tapGesture);

        return container;
    }

    private void ResetItemInputs()
    {
        _isApplyingSuggestion = true;
        ItemNameEntry.Text = string.Empty;
        _isApplyingSuggestion = false;
        ClearItemSuggestions();
        ItemQuantityEntry.Text = DefaultQuantityText;
        ItemPriceEntry.Text = DefaultPriceText;
    }

    private async void OnItemNameTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isApplyingSuggestion || !_isDetailedMode || _invoiceService is null)
        {
            return;
        }

        string query = (e.NewTextValue ?? string.Empty).Trim();
        int version = ++_suggestionVersion;

        if (query.Length == 0)
        {
            ClearItemSuggestions();
            return;
        }

        try
        {
            await Task.Delay(SuggestionDebounceMs);
            if (version != _suggestionVersion)
            {
                return;
            }

            List<(string ItemName, decimal LastUnitPrice)> suggestions =
                await Task.Run(() => _invoiceService.SearchItemSuggestionsAsync(query));

            if (version != _suggestionVersion)
            {
                return;
            }

            RenderItemSuggestions(suggestions);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"تعذّر جلب اقتراحات المنتجات: {ex.Message}");
            ClearItemSuggestions();
        }
    }

    private void RenderItemSuggestions(List<(string ItemName, decimal LastUnitPrice)> suggestions)
    {
        ItemSuggestionsContainer.Children.Clear();
        if (suggestions.Count == 0)
        {
            ItemSuggestionsScrollView.IsVisible = false;
            return;
        }

        Color chipBg = GetColorResource("LightSurfaceLowest");
        Color chipStroke = GetColorResource("BrandTeal");
        Color nameColor = GetColorResource("BrandNavy");
        Color priceColor = GetColorResource("LightOnSurfaceVariant");

        foreach ((string itemName, decimal lastPrice) in suggestions)
        {
            string priceText = Math.Round(lastPrice, 0, MidpointRounding.AwayFromZero).ToString("N0", CultureInfo.InvariantCulture);
            var chip = new Border
            {
                BackgroundColor = chipBg,
                Stroke = chipStroke,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(10, 6),
                Content = new HorizontalStackLayout
                {
                    Spacing = 5,
                    VerticalOptions = LayoutOptions.Center,
                    Children =
                    {
                        new Label
                        {
                            Text = itemName,
                            FontFamily = "CairoBold",
                            FontSize = 11.5,
                            TextColor = nameColor,
                            VerticalOptions = LayoutOptions.Center
                        },
                        new Label
                        {
                            Text = $"• {priceText}",
                            FontFamily = "CairoSemiBold",
                            FontSize = 10.5,
                            TextColor = priceColor,
                            VerticalOptions = LayoutOptions.Center
                        }
                    }
                }
            };

            string capturedName = itemName;
            decimal capturedPrice = lastPrice;
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => ApplyItemSuggestion(capturedName, capturedPrice);
            chip.GestureRecognizers.Add(tap);

            ItemSuggestionsContainer.Children.Add(chip);
        }

        ItemSuggestionsScrollView.IsVisible = true;
    }

    private void ApplyItemSuggestion(string itemName, decimal lastPrice)
    {
        _isApplyingSuggestion = true;
        try
        {
            ItemNameEntry.Text = itemName;
            string rawPrice = Math.Round(lastPrice, 0, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);
            ItemPriceEntry.Text = DigitNormalizer.FormatAmountWithCommas(rawPrice);
            ClearItemSuggestions();
        }
        finally
        {
            _isApplyingSuggestion = false;
        }

        ItemQuantityEntry.Focus();
    }

    private void ClearItemSuggestions()
    {
        _suggestionVersion++;
        ItemSuggestionsContainer.Children.Clear();
        ItemSuggestionsScrollView.IsVisible = false;
    }

    private void HideErrors()
    {
        ErrorLabel.Text = string.Empty;
        ErrorLabel.IsVisible = false;
        ItemErrorLabel.Text = string.Empty;
        ItemErrorLabel.IsVisible = false;
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }

    private void ShowItemError(string message)
    {
        ItemErrorLabel.Text = message;
        ItemErrorLabel.IsVisible = true;
    }

    private static bool TryParseDecimal(string? rawText, out decimal result)
    {
        string normalized = DigitNormalizer.NormalizeToEnglishDigits((rawText ?? string.Empty).Trim())
            .Replace(',', '.')
            .Replace('\u060C', '.')
            .Replace('\u066B', '.');
        return decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out result);
    }

    private void InitializeIcons()
    {
        CloseIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Close");
        HeroIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ReceiptLong");
        CustomerIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Person");
        QuickModeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Bolt");
        DetailedModeIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ListAlt");
        QuickAmountIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Payments");
        ItemNameIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Inventory");
        AddItemIconPath.Data = IconGeometryHelper.GetGeometry("Icon_AddCircle");
        NotesIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Notes");
        SaveIconPath.Data = IconGeometryHelper.GetGeometry("Icon_CheckCircle");
    }

    private static Color GetColorResource(string key)
    {
        if (Application.Current?.Resources.TryGetValue(key, out object? value) == true && value is Color color)
        {
            return color;
        }

        return Colors.Black;
    }

    /// <summary>
    /// يمنع كتابة الأحرف في حقل الكمية ويسمح بالأرقام وبنقطة عشرية واحدة فقط (مثل 1.5).
    /// </summary>
    private void OnQuantityEntryTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is not Entry entry || string.IsNullOrEmpty(e.NewTextValue))
        {
            return;
        }

        string normalized = DigitNormalizer.NormalizeToEnglishDigits(e.NewTextValue);
        string cleaned = FilterDecimalDigits(normalized);

        if (cleaned != e.NewTextValue)
        {
            EntryDigitFormattingHelper.DeferSanitizedTextUpdate(entry, cleaned);
        }
    }

    /// <summary>
    /// يستبقي الأرقام وفاصلة عشرية واحدة فقط في نص الكمية (يدعم النقطة والفاصلة العربية والإنجليزية).
    /// </summary>
    private static string FilterDecimalDigits(string text)
    {
        var result = new System.Text.StringBuilder(text.Length);
        bool hasDecimalPoint = false;

        foreach (char character in text)
        {
            if (char.IsDigit(character))
            {
                result.Append(character);
            }
            else if (!hasDecimalPoint && IsDecimalSeparator(character))
            {
                result.Append('.');
                hasDecimalPoint = true;
            }
        }

        return result.ToString();
    }

    private static bool IsDecimalSeparator(char character)
    {
        return character is '.' or ',' or '\u060C' or '\u066B';
    }

    private void OnQuickQuantityChipTapped(object? sender, TappedEventArgs e)
    {
        if (_isSaving || e.Parameter is not string qtyText)
        {
            return;
        }

        ItemErrorLabel.IsVisible = false;
        ItemQuantityEntry.Text = qtyText;
        ItemPriceEntry.Focus();
    }

    /// <summary>
    /// يحدد كامل القيمة الافتراضية (1 أو 0) عند دخول المؤشر حتى تُستبدل فورًا بأول رقم يكتبه المستخدم.
    /// </summary>
    private void OnNumericDefaultEntryFocused(object? sender, FocusEventArgs e)
    {
        if (sender is not Entry entry || string.IsNullOrEmpty(entry.Text))
        {
            return;
        }

        // نستخدم Dispatch ليتم التحديد بعد اكتمال تركيز النظام على الحقل.
        Dispatcher.Dispatch(() =>
        {
            entry.CursorPosition = 0;
            entry.SelectionLength = entry.Text.Length;
        });
    }

    /// <summary>
    /// يعيد الكمية إلى 1 إذا غادر المستخدم الحقل وهو فارغ.
    /// </summary>
    private void OnQuantityEntryUnfocused(object? sender, FocusEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ItemQuantityEntry.Text))
        {
            ItemQuantityEntry.Text = DefaultQuantityText;
        }
    }

    /// <summary>
    /// يعيد سعر الصنف إلى 0 إذا غادر المستخدم الحقل وهو فارغ.
    /// </summary>
    private void OnPriceEntryUnfocused(object? sender, FocusEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ItemPriceEntry.Text))
        {
            ItemPriceEntry.Text = DefaultPriceText;
        }
    }

    private void OnQuickModeTapped(object? sender, TappedEventArgs e)
    {
        if (!_isSaving)
        {
            SetMode(isDetailed: false);
        }
    }

    private void OnDetailedModeTapped(object? sender, TappedEventArgs e)
    {
        if (!_isSaving)
        {
            SetMode(isDetailed: true);
        }
    }

    private void OnQuickAmountCompleted(object? sender, EventArgs e) => NotesEntry.Focus();

    private void OnItemNameCompleted(object? sender, EventArgs e) => ItemQuantityEntry.Focus();

    private void OnItemQuantityCompleted(object? sender, EventArgs e)
    {
        // إذا ترك المستخدم الكمية فارغة وضغط Enter نعيدها للقيمة الافتراضية 1.
        if (string.IsNullOrWhiteSpace(ItemQuantityEntry.Text))
        {
            ItemQuantityEntry.Text = DefaultQuantityText;
        }

        ItemPriceEntry.Focus();
    }

    private void OnItemPriceCompleted(object? sender, EventArgs e) => AddCurrentItem();

    private void OnAddItemTapped(object? sender, TappedEventArgs e)
    {
        if (!_isSaving)
        {
            AddCurrentItem();
        }
    }

    private async void OnNotesCompleted(object? sender, EventArgs e) => await SaveAsync();

    private async void OnSaveTapped(object? sender, TappedEventArgs e) => await SaveAsync();

    private void OnCloseTapped(object? sender, TappedEventArgs e)
    {
        if (_isSaving)
        {
            return;
        }

        KeyboardHelper.HideKeyboard(QuickAmountEntry, ItemNameEntry, ItemQuantityEntry, ItemPriceEntry, NotesEntry);
        Cancelled?.Invoke(this, EventArgs.Empty);
    }

    private void OnBackdropTapped(object? sender, TappedEventArgs e)
    {
        if (_isSaving)
        {
            return;
        }

        KeyboardHelper.HideKeyboard(QuickAmountEntry, ItemNameEntry, ItemQuantityEntry, ItemPriceEntry, NotesEntry);
        Cancelled?.Invoke(this, EventArgs.Empty);
    }
}
