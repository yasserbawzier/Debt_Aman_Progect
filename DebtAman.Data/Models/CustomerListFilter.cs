namespace DebtAman.Data.Models;

/// <summary>
/// خيارات فلترة وترتيب قائمة العملاء في شاشة العملاء مع جلب 20 سجلًا في كل دفعة.
/// </summary>
public enum CustomerListFilter
{
    /// <summary>عرض جميع العملاء النشطين بترتيب الأحدث حركة.</summary>
    All = 0,

    /// <summary>عرض العملاء الذين عليهم ديون فقط مرتبين من الأعلى دينًا إلى الأقل.</summary>
    HighestDebt = 1,

    /// <summary>عرض العملاء الذين لهم فلوس (رصيد دائن) مرتبين من الأكثر رصيدًا دائنًا.</summary>
    HighestCredit = 2,

    /// <summary>عرض العملاء المدينين الذين لم يسدّدوا منذ أكثر من 30 يومًا مرتبين بالأعلى دينًا.</summary>
    Overdue30Days = 3
}
