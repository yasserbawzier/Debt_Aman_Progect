using DebtAman.Data.Models;

namespace DebtAman.Logic.Helpers;

/// <summary>
/// مصدر موحّد لجميع المسميات العربية ونصوص اتجاه الرصيد الخاصة بالعملاء والموردين،
/// بحيث يمكن تعديل أي صياغة في مكان واحد دون تكرار الشروط عبر الشاشات والخدمات.
/// </summary>
public static class AccountTypeLabels
{
    public const string OwesMoney = "عليه فلوس";
    public const string HasCredit = "له فلوس";
    public const string Settled = "مسدّد بالكامل";

    public static bool IsSupplier(CustomerAccountType accountType)
        => accountType == CustomerAccountType.Supplier;

    public static string RoleDefinite(CustomerAccountType accountType)
        => IsSupplier(accountType) ? "المورد" : "العميل";

    public static string RoleIndefinite(CustomerAccountType accountType)
        => IsSupplier(accountType) ? "مورد" : "عميل";

    public static string RolePluralDefinite(CustomerAccountType accountType)
        => IsSupplier(accountType) ? "الموردين" : "العملاء";

    public static string ForRole(CustomerAccountType accountType)
        => IsSupplier(accountType) ? "للمورد" : "للعميل";

    public static string NameField(CustomerAccountType accountType)
        => IsSupplier(accountType) ? "اسم المورد" : "اسم العميل";

    public static string PhoneField(CustomerAccountType accountType)
        => IsSupplier(accountType) ? "رقم المورد" : "رقم العميل";

    public static string NoPhoneAlert(CustomerAccountType accountType)
        => $"لا يوجد رقم هاتف مسجل لهذا {RoleDefinite(accountType)}.";

    public static string StatementTitle(CustomerAccountType accountType)
        => $"كشف حساب {RoleDefinite(accountType)}";

    public static string BondIndefinite(CustomerAccountType accountType)
        => IsSupplier(accountType) ? "سند سداد" : "سند قبض";

    public static string BondDefinite(CustomerAccountType accountType)
        => IsSupplier(accountType) ? "سند السداد" : "سند القبض";

    /// <summary>
    /// يرجع وصف حالة الرصيد للبطاقات وتفاصيل الحساب وكشف الحساب.
    /// عند تساوي الرصيد مع الصفر يرجع «مسدّد بالكامل» لكل من العميل والمورد.
    /// </summary>
    public static string BalanceStatusLabel(decimal balance, CustomerAccountType accountType)
    {
        if (balance > 0m)
        {
            return IsSupplier(accountType) ? HasCredit : OwesMoney;
        }

        if (balance < 0m)
        {
            return IsSupplier(accountType) ? OwesMoney : HasCredit;
        }

        return Settled;
    }

    /// <summary>
    /// يرجع كلمة الاتجاه القصيرة («له» / «عليه» / فارغ) بجانب الرصيد في جداول كشف الحساب PDF.
    /// </summary>
    public static string BalanceDirectionWord(decimal balance, CustomerAccountType accountType)
    {
        if (balance > 0m)
        {
            return IsSupplier(accountType) ? "له" : "عليه";
        }

        if (balance < 0m)
        {
            return IsSupplier(accountType) ? "عليه" : "له";
        }

        return string.Empty;
    }
}
