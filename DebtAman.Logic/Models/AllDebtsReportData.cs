using DebtAman.Data.Models;

namespace DebtAman.Logic.Models;

/// <summary>
/// كائن بيانات يجمع كل المعلومات اللازمة لتوليد تقرير الديون الشامل PDF لجميع العملاء المدينين.
/// </summary>
public class AllDebtsReportData
{
    /// <summary>اسم المتجر الظاهر في ترويسة التقرير.</summary>
    public string StoreName { get; set; } = string.Empty;

    /// <summary>رقم هاتف المتجر الظاهر في الترويسة.</summary>
    public string StorePhone { get; set; } = string.Empty;

    /// <summary>تاريخ ووقت إصدار التقرير.</summary>
    public DateTime GeneratedAt { get; set; } = DateTime.Now;

    /// <summary>قائمة جميع العملاء الذين عليهم ديون (مرتبة من الأعلى دينًا للأقل).</summary>
    public List<Customer> Debtors { get; set; } = new();

    /// <summary>الإجمالي العام للديون المستحقة للمتجر بالريال اليمني.</summary>
    public decimal TotalDebt { get; set; }

    /// <summary>قائمة جميع العملاء الذين لهم فلوس (رصيد دائن) مرتبة من أكثر عميل له فلوس أولًا.</summary>
    public List<Customer> Creditors { get; set; } = new();

    /// <summary>الإجمالي العام للمبالغ التي للعملاء (الأرصدة الدائنة) بالريال اليمني.</summary>
    public decimal TotalCredit { get; set; }

    /// <summary>قائمة الموردين الذين لهم فلوس (Balance موجب).</summary>
    public List<Customer> SupplierCreditors { get; set; } = new();

    /// <summary>إجمالي مستحقات الموردين (المبالغ التي للموردين) بالريال اليمني.</summary>
    public decimal TotalSupplierCredit { get; set; }

    /// <summary>قائمة الموردين الذين عليهم فلوس (Balance سالب).</summary>
    public List<Customer> SupplierDebtors { get; set; } = new();

    /// <summary>إجمالي المبالغ التي على الموردين بالريال اليمني.</summary>
    public decimal TotalSupplierDebt { get; set; }

    /// <summary>بيانات صورة شعار التطبيق (PNG) لتضمينها داخل التقرير أوفلاين.</summary>
    public byte[]? LogoBytes { get; set; }
}
