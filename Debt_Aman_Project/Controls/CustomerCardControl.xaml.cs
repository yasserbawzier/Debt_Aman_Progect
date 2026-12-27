using DebtAman.Data.Models;
using DebtAman.Logic.Helpers;

namespace Debt_Aman_Project.Controls;

/// <summary>
/// كنترول بطاقة العميل القابل لإعادة الاستخدام؛ يعرض اسم العميل ورقمه ورصيده بالريال اليمني وأزرار الإجراءات.
/// لا يتصل بقاعدة البيانات ولا بأي Service، بل يستقبل بيانات العميل عبر دالة Load ويبلّغ الصفحة عبر الأحداث.
/// </summary>
public partial class CustomerCardControl : ContentView
{
    // نصوص العملة والبدائل في بطاقة الحساب.
    private static string CurrencySuffix => CurrencyHelper.Symbol;
    private const string NoPhonePlaceholder = "بدون رقم هاتف";

    // العميل المعروض حاليًا داخل هذه البطاقة.
    private Customer? _currentCustomer;

    /// <summary>
    /// حدث يُطلق عند الضغط على البطاقة نفسها ويمرّر العميل للصفحة.
    /// </summary>
    public event EventHandler<Customer>? CardClicked;

    /// <summary>
    /// حدث يُطلق عند الضغط على زر «سند قبض» ويمرّر العميل للصفحة.
    /// </summary>
    public event EventHandler<Customer>? ReceiptClicked;

    /// <summary>
    /// حدث يُطلق عند الضغط على زر «فاتورة» ويمرّر العميل للصفحة.
    /// </summary>
    public event EventHandler<Customer>? InvoiceClicked;

    /// <summary>
    /// حدث يُطلق عند الضغط على زر «كشف حساب» ويمرّر العميل للصفحة.
    /// </summary>
    public event EventHandler<Customer>? StatementClicked;

    /// <summary>
    /// يهيئ مكونات بطاقة العميل ويحمّل أيقونات الأزرار الثلاثة.
    /// </summary>
    public CustomerCardControl()
    {
        // نهيئ عناصر XAML الخاصة بالبطاقة.
        InitializeComponent();

        // نرسم أيقونات الأزرار الثلاثة من قاموس Icons.xaml.
        ReceiptIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Payments");
        InvoiceIconPath.Data = IconGeometryHelper.GetGeometry("Icon_ReceiptLong");
        StatementIconPath.Data = IconGeometryHelper.GetGeometry("Icon_Summarize");
    }

    /// <summary>
    /// يعبّئ البطاقة ببيانات العميل ويضبط ألوان وأيقونة حالة الرصيد.
    /// </summary>
    /// <param name="customer">بيانات العميل المراد عرضه في البطاقة.</param>
    public void Load(Customer customer)
    {
        // نحفظ العميل الحالي لإرساله مع الأحداث عند الضغط على الأزرار.
        _currentCustomer = customer;

        // نعرض اسم العميل ورقم هاتفه (أو نص بديل إذا لم يكن له رقم).
        NameLabel.Text = customer.Name;
        PhoneLabel.Text = string.IsNullOrWhiteSpace(customer.Phone) ? NoPhonePlaceholder : customer.Phone;

        // نعرض الرصيد بالقيمة المطلقة مع عملة الريال اليمني ونضبط مظهر الحالة حسب نوع الحساب (عميل / مورد).
        ReceiptButtonLabel.Text = AccountTypeLabels.BondIndefinite(customer.AccountType);
        decimal displayAmount = Math.Abs(customer.Balance);
        BalanceLabel.Text = $"{displayAmount:N0} {CurrencySuffix}";
        ApplyBalanceStatusStyle(customer.Balance, customer.AccountType);
    }

    /// <summary>
    /// يضبط لون الإطار والرصيد والشارة والأيقونة حسب إشارة الرصيد ونوع الحساب.
    /// للعميل: أحمر = عليه فلوس، أزرق = له فلوس، أخضر = مسدّد بالكامل.
    /// للمورد: أحمر = له فلوس، أزرق = عليه فلوس، أخضر = مسدّد بالكامل.
    /// </summary>
    private void ApplyBalanceStatusStyle(decimal balance, CustomerAccountType accountType)
    {
        string label = AccountTypeLabels.BalanceStatusLabel(balance, accountType);

        if (balance > 0m)
        {
            SetStatusVisuals("ErrorRed", "ErrorRedContainer", "ErrorRedOnContainer", "Icon_CallMade", label);
            return;
        }

        if (balance < 0m)
        {
            SetStatusVisuals("CreditBlue", "CreditBlueContainer", "CreditBlueOnContainer", "Icon_CallReceived", label);
            return;
        }

        SetStatusVisuals("SuccessGreen", "SuccessGreenContainer", "SuccessGreenOnContainer", "Icon_CheckCircle", label);
    }

    /// <summary>
    /// يطبّق الألوان والأيقونة والنص على عناصر الحالة داخل البطاقة.
    /// </summary>
    private void SetStatusVisuals(string mainColorKey, string badgeBgKey, string badgeTextKey, string iconKey, string labelText)
    {
        // نجلب الألوان المعرّفة في Colors.xaml عبر مفاتيحها.
        Color mainColor = GetColorResource(mainColorKey);
        Color badgeTextColor = GetColorResource(badgeTextKey);

        // نضبط لون إطار البطاقة ونص الرصيد.
        CardBorder.Stroke = mainColor;
        BalanceLabel.TextColor = mainColor;

        // نضبط خلفية الشارة ولون النص والأيقونة بداخلها.
        StatusBadgeBorder.BackgroundColor = GetColorResource(badgeBgKey);
        StatusTextLabel.TextColor = badgeTextColor;
        StatusTextLabel.Text = labelText;
        StatusIconPath.Fill = badgeTextColor;
        StatusIconPath.Data = IconGeometryHelper.GetGeometry(iconKey);
    }

    /// <summary>
    /// يجلب لونًا من موارد التطبيق باستخدام مفتاحه.
    /// </summary>
    private static Color GetColorResource(string key)
    {
        // إذا وُجد اللون في موارد التطبيق نرجعه، وإلا نرجع اللون الأسود كاحتياط.
        if (Application.Current?.Resources.TryGetValue(key, out object? value) == true && value is Color color)
        {
            return color;
        }

        return Colors.Black;
    }

    /// <summary>
    /// يبلّغ الصفحة عند الضغط على البطاقة نفسها.
    /// </summary>
    private void OnCardTapped(object? sender, TappedEventArgs e)
    {
        // نتحقق من وجود عميل محمّل قبل إطلاق الحدث.
        if (_currentCustomer is not null)
        {
            CardClicked?.Invoke(this, _currentCustomer);
        }
    }

    /// <summary>
    /// يبلّغ الصفحة عند الضغط على زر «سند قبض».
    /// </summary>
    private void OnReceiptTapped(object? sender, TappedEventArgs e)
    {
        // نتحقق من وجود عميل محمّل قبل إطلاق الحدث.
        if (_currentCustomer is not null)
        {
            ReceiptClicked?.Invoke(this, _currentCustomer);
        }
    }

    /// <summary>
    /// يبلّغ الصفحة عند الضغط على زر «فاتورة».
    /// </summary>
    private void OnInvoiceTapped(object? sender, TappedEventArgs e)
    {
        // نتحقق من وجود عميل محمّل قبل إطلاق الحدث.
        if (_currentCustomer is not null)
        {
            InvoiceClicked?.Invoke(this, _currentCustomer);
        }
    }

    /// <summary>
    /// يبلّغ الصفحة عند الضغط على زر «كشف حساب».
    /// </summary>
    private void OnStatementTapped(object? sender, TappedEventArgs e)
    {
        // نتحقق من وجود عميل محمّل قبل إطلاق الحدث.
        if (_currentCustomer is not null)
        {
            StatementClicked?.Invoke(this, _currentCustomer);
        }
    }
}
