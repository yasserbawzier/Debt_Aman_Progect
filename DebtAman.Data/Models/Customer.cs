namespace DebtAman.Data.Models;

/// <summary>
/// كلاس يمثّل بيانات عميل واحد مع رصيده المحسوب لحظيًا من قاعدة البيانات.
/// حقل الرصيد لا يُخزّن كعمود في جدول Customers، بل يُحسب دائمًا بـ SUM من الفواتير والسندات.
/// </summary>
public class Customer
{
    /// <summary>
    /// المعرّف الفريد للعميل بصيغة GUID.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// اسم العميل الظاهر في القوائم والفواتير.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// رقم هاتف العميل للتواصل وإرسال الكشوفات (اختياري).
    /// </summary>
    public string? Phone { get; set; }

    /// <summary>
    /// الحد الائتماني المسموح به للعميل بالريال اليمني (0 يعني غير محدد).
    /// </summary>
    public decimal CreditLimit { get; set; }

    /// <summary>
    /// الرصيد المحسوب لحظيًا من الحركات (مجموع الفواتير النشطة ناقص مجموع سندات القبض النشطة).
    /// موجب يعني دين على العميل، وسالب يعني رصيد دائن للعميل.
    /// </summary>
    public decimal Balance { get; set; }

    /// <summary>
    /// تاريخ آخر سند قبض (سداد) نشط للعميل بصيغة ISO8601، أو null إذا لم يسجّل له أي سداد بعد.
    /// </summary>
    public string? LastPaymentDate { get; set; }

    /// <summary>
    /// علامة الحذف الناعم؛ true تعني أن العميل ملغى منطقيًا ولا يظهر في القوائم.
    /// </summary>
    public bool IsDeleted { get; set; }

    /// <summary>
    /// تاريخ إنشاء سجل العميل بصيغة ISO8601.
    /// </summary>
    public string CreatedAt { get; set; } = string.Empty;

    /// <summary>
    /// تاريخ آخر تحديث على سجل العميل بصيغة ISO8601.
    /// </summary>
    public string UpdatedAt { get; set; } = string.Empty;
}
