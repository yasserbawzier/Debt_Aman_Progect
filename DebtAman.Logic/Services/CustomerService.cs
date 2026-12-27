using System.Globalization;
using DebtAman.Data.Models;
using DebtAman.Data.Repositories;
using DebtAman.Logic.Constants;
using DebtAman.Logic.Helpers;

namespace DebtAman.Logic.Services;

/// <summary>
/// كلاس طبقة المنطق المسؤول عن قواعد العمل والتحقق من بيانات العملاء.
/// يعتمد على واجهة ICustomerRepository فقط ولا يتعامل مع SQLite أو الواجهة مباشرة.
/// </summary>
public class CustomerService
{
    // مرجع مستودع العملاء المحقون عبر الـ Constructor للوصول لطبقة البيانات.
    private readonly CustomerRepository _customerRepository;

    // صيغة التاريخ والوقت القياسية المعتمدة في مخطط قاعدة البيانات.
    private const string IsoDateTimeFormat = "yyyy-MM-ddTHH:mm:ss";

    // عدد الأيام المعتمدة لاعتبار العميل المدين متأخرًا عن السداد.
    private const int OverdueDaysThreshold = 30;

    /// <summary>
    /// يهيئ خدمة العملاء بواجهة مستودع العملاء.
    /// </summary>
    /// <param name="customerRepository">واجهة مستودع العملاء في طبقة البيانات.</param>
    public CustomerService(CustomerRepository customerRepository)
    {
        // نحفظ واجهة المستودع لاستخدامها في عمليات العملاء.
        _customerRepository = customerRepository;
    }

    /// <summary>
    /// يجلب عميلًا نشطًا واحدًا بمعرّفه مع رصيده وآخر دفعة محسوبة لحظيًا.
    /// </summary>
    public async Task<Customer?> GetByIdAsync(string customerId)
    {
        if (string.IsNullOrWhiteSpace(customerId))
        {
            throw new ArgumentException("معرّف العميل مطلوب.", nameof(customerId));
        }

        return await _customerRepository.GetByIdAsync(customerId.Trim());
    }

    /// <summary>
    /// يرجع العدد الإجمالي للعملاء النشطين المسجلين لعرضه في الواجهة.
    /// </summary>
    /// <returns>عدد العملاء النشطين.</returns>
    public async Task<int> GetActiveCountAsync(CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        // نطلب عدد العملاء أو الموردين النشطين من مستودع العملاء.
        return await _customerRepository.GetActiveCountAsync(accountType);
    }

    /// <summary>
    /// يبحث عن العملاء أو الموردين بذكاء: يبحث بالهاتف إذا كان النص أرقامًا فقط، وبالاسم في غير ذلك.
    /// </summary>
    public async Task<List<Customer>> SearchAsync(
        string query,
        int pageNumber = PagingConstants.FirstPageNumber,
        int pageSize = PagingConstants.DefaultPageSize,
        CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        // إذا كان النص فارغًا نرجع القائمة العادية بالصفحات.
        if (string.IsNullOrWhiteSpace(query))
        {
            return await GetPagedAsync(pageNumber, pageSize, accountType);
        }

        // نتحقق هل النص يحتوي أرقامًا فقط لنختار البحث بالهاتف أم بالاسم (بعد تحويل الأرقام العربية لإنجليزية).
        string normalizedQuery = DigitNormalizer.NormalizeToEnglishDigits(query);
        if (IsPhoneSearchQuery(normalizedQuery))
        {
            return await SearchByPhoneAsync(normalizedQuery, pageNumber, pageSize, accountType);
        }

        // نبحث بالاسم إذا احتوى النص على أحرف.
        return await SearchByNameAsync(query, pageNumber, pageSize, accountType);
    }

    /// <summary>
    /// يتحقق هل نص البحث يمثّل رقم هاتف (أرقام ومسافات أو علامة + فقط).
    /// </summary>
    /// <param name="query">نص البحث المدخل.</param>
    /// <returns>true إذا كان النص رقميًا مناسبًا للبحث بالهاتف.</returns>
    private static bool IsPhoneSearchQuery(string query)
    {
        // نمر على كل حرف في النص بعد إزالة المسافات الزائدة.
        foreach (char character in query.Trim())
        {
            // نسمح بالأرقام والمسافة والشرطة وعلامة + فقط في أرقام الهواتف.
            bool isAllowedPhoneChar = char.IsDigit(character) || character == ' ' || character == '-' || character == '+';
            if (!isAllowedPhoneChar)
            {
                return false;
            }
        }

        // إذا كانت كل الأحرف مسموحة كأرقام هاتف نرجع true.
        return true;
    }

    /// <summary>
    /// يجلب صفحة من العملاء النشطين بعد التحقق من صحة معاملات التصفح.
    /// </summary>
    /// <param name="pageNumber">رقم الصفحة المطلوبة (يبدأ من 1).</param>
    /// <param name="pageSize">عدد العملاء في الصفحة الواحدة.</param>
    /// <returns>قائمة العملاء في الصفحة المطلوبة.</returns>
    public async Task<List<Customer>> GetPagedAsync(
        int pageNumber = PagingConstants.FirstPageNumber,
        int pageSize = PagingConstants.DefaultPageSize,
        CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        // نتحقق أن رقم الصفحة وحجمها ضمن الحدود المسموحة قبل استدعاء طبقة البيانات.
        ValidatePaging(pageNumber, pageSize);

        // نطلب الصفحة من مستودع العملاء ونرجعها للواجهة.
        return await _customerRepository.GetPagedAsync(pageNumber, pageSize, accountType);
    }

    /// <summary>
    /// يجلب دفعة (20 سجلًا) حسب الفلتر والترتيب المختار ونوع الحساب أو حسب نص البحث إذا وُجد.
    /// </summary>
    public async Task<List<Customer>> GetFilteredAsync(
        CustomerListFilter filter,
        string? searchText,
        int pageNumber = PagingConstants.FirstPageNumber,
        int pageSize = PagingConstants.DefaultPageSize,
        CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        if (!string.IsNullOrWhiteSpace(searchText))
        {
            return await SearchAsync(searchText, pageNumber, pageSize, accountType);
        }

        ValidatePaging(pageNumber, pageSize);
        string? overdueCutoffIso = filter == CustomerListFilter.Overdue30Days
            ? DateTime.Now.AddDays(-OverdueDaysThreshold).ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture)
            : null;

        return await _customerRepository.GetFilteredPagedAsync(filter, pageNumber, pageSize, overdueCutoffIso, accountType);
    }

    /// <summary>
    /// يجلب جميع الحسابات ذات الرصيد الموجب حسب التصنيف لتصدير تقرير أرصدة الحسابات PDF.
    /// </summary>
    public async Task<List<Customer>> GetAllDebtorsForReportAsync(CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        return await _customerRepository.GetAllDebtorsForReportAsync(accountType);
    }

    /// <summary>
    /// يجلب جميع الحسابات ذات الرصيد السالب حسب التصنيف لتصدير تقرير أرصدة الحسابات PDF.
    /// </summary>
    public async Task<List<Customer>> GetAllCreditorsForReportAsync(CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        return await _customerRepository.GetAllCreditorsForReportAsync(accountType);
    }

    /// <summary>
    /// يحسب نص تاريخ آخر سداد للعميل والمدة المنقضية بشكل منفصل وهل يُعدّ متأخرًا عن السداد (أكثر من 30 يومًا وعليه دين).
    /// </summary>
    public (string DateText, string ElapsedText, bool IsOverdue) BuildLastPaymentStatus(Customer customer)
    {
        if (!string.IsNullOrWhiteSpace(customer.LastPaymentDate) &&
            DateTime.TryParse(customer.LastPaymentDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsedPaymentDate))
        {
            int daysSincePayment = Math.Max(0, (DateTime.Today - parsedPaymentDate.Date).Days);
            bool isOverdue = customer.Balance > 0m && daysSincePayment >= OverdueDaysThreshold;
            string dateLabel = FormatArabicSlashDate(parsedPaymentDate);
            string dateText = $"آخر سداد بتاريخ {dateLabel}";

            if (daysSincePayment == 0)
            {
                return (dateText, "اليوم", false);
            }

            string elapsedText = isOverdue ? $"متأخر • قبل {daysSincePayment} يوم" : $"قبل {daysSincePayment} يوم";
            return (dateText, elapsedText, isOverdue);
        }

        if (customer.Balance > 0m && DateTime.TryParse(customer.CreatedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime createdDate))
        {
            bool isSupplier = AccountTypeLabels.IsSupplier(customer.AccountType);
            int daysSinceCreated = Math.Max(0, (DateTime.Today - createdDate.Date).Days);
            bool isOverdue = daysSinceCreated >= OverdueDaysThreshold;
            string newTodayText = isSupplier ? "مورد جديد اليوم" : "عميل جديد اليوم";
            string elapsedText = daysSinceCreated == 0 ? newTodayText : $"منذ {daysSinceCreated} يوم";
            string noPaymentText = isSupplier ? "لم يتم السداد بعد" : "لم يسدّد بعد";
            return (noPaymentText, elapsedText, isOverdue);
        }

        return ("لا توجد دفعات سداد مسجلة", string.Empty, false);
    }

    /// <summary>
    /// ينسّق التاريخ بصيغة yyyy/MM/dd بالأرقام العربية (مثل ٢٠٢٦/١٢/٠٧).
    /// </summary>
    private static string FormatArabicSlashDate(DateTime date)
    {
        string raw = date.ToString("yyyy/MM/dd", System.Globalization.CultureInfo.InvariantCulture);
        char[] chars = raw.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (chars[i] >= '0' && chars[i] <= '9')
            {
                chars[i] = (char)('٠' + (chars[i] - '0'));
            }
        }

        return new string(chars);
    }

    /// <summary>
    /// يبحث عن العملاء بالاسم بعد التحقق من معاملات التصفح.
    /// </summary>
    /// <param name="searchText">الاسم أو جزء منه.</param>
    /// <param name="pageNumber">رقم الصفحة المطلوبة.</param>
    /// <param name="pageSize">عدد النتائج في الصفحة.</param>
    /// <returns>قائمة العملاء المطابقين للبحث.</returns>
    public async Task<List<Customer>> SearchByNameAsync(
        string searchText,
        int pageNumber = PagingConstants.FirstPageNumber,
        int pageSize = PagingConstants.DefaultPageSize,
        CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        // نتحقق من صحة رقم الصفحة وحجمها أولًا.
        ValidatePaging(pageNumber, pageSize);

        // إذا كان نص البحث فارغًا نرجع القائمة العادية بدل البحث الفارغ.
        if (string.IsNullOrWhiteSpace(searchText))
        {
            return await _customerRepository.GetPagedAsync(pageNumber, pageSize, accountType);
        }

        // نمرّر نص البحث لطبقة البيانات لتنفيذ البحث داخل SQLite.
        return await _customerRepository.SearchByNameAsync(searchText, pageNumber, pageSize, accountType);
    }

    public async Task<List<Customer>> SearchByPhoneAsync(
        string phoneNumber,
        int pageNumber = PagingConstants.FirstPageNumber,
        int pageSize = PagingConstants.DefaultPageSize,
        CustomerAccountType accountType = CustomerAccountType.Customer)
    {
        // نتحقق من صحة رقم الصفحة وحجمها أولًا.
        ValidatePaging(pageNumber, pageSize);

        // إذا كان رقم الهاتف فارغًا نرجع القائمة العادية.
        if (string.IsNullOrWhiteSpace(phoneNumber))
        {
            return await _customerRepository.GetPagedAsync(pageNumber, pageSize, accountType);
        }

        // نمرّر رقم الهاتف لطبقة البيانات للبحث داخل SQLite.
        return await _customerRepository.SearchByPhoneAsync(phoneNumber, pageNumber, pageSize, accountType);
    }

    /// <summary>
    /// يتحقق من بيانات العميل أو المورد الجديد ويجهّز معرّفه وتواريخه ثم يحفظه.
    /// </summary>
    public async Task<Customer> AddAsync(Customer customer)
    {
        // نتحقق من صحة البيانات وننظّف النصوص قبل الحفظ.
        ValidateAndNormalizeCustomer(customer);

        // نمنع التكرار ضمن نفس التصنيف (عملاء منفصلين عن الموردين).
        if (await _customerRepository.ExistsByNameAsync(customer.Name, accountType: customer.AccountType))
        {
            string role = AccountTypeLabels.RoleIndefinite(customer.AccountType);
            throw new ArgumentException($"يوجد {role} مسجل بنفس الاسم مسبقًا.", nameof(customer));
        }

        // نولّد معرّفًا فريدًا جديدًا (GUID) ونجهّز القيم الافتراضية والتوقيت الحالي بصيغة ISO8601.
        string currentTimestamp = DateTime.Now.ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);
        customer.Id = Guid.NewGuid().ToString();
        customer.Balance = 0m;
        customer.IsDeleted = false;
        customer.CreatedAt = currentTimestamp;
        customer.UpdatedAt = currentTimestamp;

        // نحفظ العميل الجديد عبر طبقة البيانات.
        await _customerRepository.AddAsync(customer);

        // نرجع كائن العميل الجاهز بعد الحفظ.
        return customer;
    }

    /// <summary>
    /// يتحقق من بيانات العميل المعدّل ويحدّث تاريخ التعديل ثم يحفظ التغييرات.
    /// </summary>
    /// <param name="customer">بيانات العميل المحدّثة مع معرّفه.</param>
    /// <returns>true إذا تم التعديل، وfalse إذا لم يُعثر على العميل.</returns>
    public async Task<bool> UpdateAsync(Customer customer)
    {
        // نتحقق أولًا أن كائن العميل غير فارغ وأن الاسم والحد الائتماني صحيحان.
        ValidateAndNormalizeCustomer(customer);

        // نتحقق أن معرّف العميل موجود قبل محاولة التعديل.
        if (string.IsNullOrWhiteSpace(customer.Id))
        {
            throw new ArgumentException("معرّف العميل مطلوب لإتمام التعديل.", nameof(customer));
        }

        // ننظّف المسافات من المعرّف ونمنع تكرار الاسم مع سجل نشط آخر ضمن نفس التصنيف.
        customer.Id = customer.Id.Trim();
        if (await _customerRepository.ExistsByNameAsync(customer.Name, customer.Id, customer.AccountType))
        {
            string role = AccountTypeLabels.RoleIndefinite(customer.AccountType);
            throw new ArgumentException($"يوجد {role} آخر مسجل بنفس الاسم مسبقًا.", nameof(customer));
        }

        // نحدّث تاريخ آخر تعديل بالوقت الحالي.
        customer.UpdatedAt = DateTime.Now.ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);

        // نرسل التعديل لطبقة البيانات ونرجع نتيجة التنفيذ.
        return await _customerRepository.UpdateAsync(customer);
    }

    /// <summary>
    /// يحذف العميل وتوابعه حذفًا ناعمًا بعد التحقق من وجود المعرّف.
    /// </summary>
    /// <param name="customerId">معرّف العميل المراد حذفه منطقيًا.</param>
    /// <returns>true إذا تم الحذف، وfalse إذا لم يُعثر على العميل.</returns>
    public async Task<bool> SoftDeleteAsync(string customerId)
    {
        // نمنع استدعاء الحذف بمعرّف فارغ.
        if (string.IsNullOrWhiteSpace(customerId))
        {
            throw new ArgumentException("معرّف العميل مطلوب لإتمام الحذف.", nameof(customerId));
        }

        // نطلب الحذف الناعم من طبقة البيانات ونرجع النتيجة.
        return await _customerRepository.SoftDeleteAsync(customerId.Trim());
    }

    /// <summary>
    /// يبني رسالة ترحيبية للعميل توضح حالته المالية بالريال اليمني لإرسالها عبر واتساب أو SMS.
    /// </summary>
    /// <param name="customer">بيانات العميل مع رصيده.</param>
    /// <param name="storeName">اسم المتجر (أو الافتراضي إذا كان فارغًا).</param>
    /// <returns>نص الرسالة العربية الجاهز للإرسال.</returns>
    public string BuildBalanceMessage(Customer customer, string storeName)
    {
        // نستخدم اسم المتجر أو اسم التطبيق كبديل افتراضي إذا لم يُسجّل اسم متجر بعد.
        string safeStoreName = string.IsNullOrWhiteSpace(storeName) ? "أمان الديون" : storeName.Trim();
        decimal displayAmount = Math.Abs(customer.Balance);

        bool isSupplier = AccountTypeLabels.IsSupplier(customer.AccountType);

        // رصيد موجب يعني على العميل مبلغ مستحق، وللمورد مبلغ مستحق له لدينا.
        if (customer.Balance > 0m)
        {
            string phrase = isSupplier ? "لك رصيد" : "عليك رصيد";
            return $"مرحباً {customer.Name}، كيف حالك؟ معك متجر {safeStoreName}، {phrase} {displayAmount:N0} {CurrencyHelper.Symbol}. شكراً لتعاملكم معنا.";
        }

        // رصيد سالب يعني للعميل مبلغ دائن لدينا، وعلى المورد مبلغ مستحق لنا.
        if (customer.Balance < 0m)
        {
            string phrase = isSupplier ? "عليك رصيد" : "لك رصيد";
            return $"مرحباً {customer.Name}، كيف حالك؟ معك متجر {safeStoreName}، {phrase} {displayAmount:N0} {CurrencyHelper.Symbol}. شكراً لتعاملكم معنا.";
        }

        // رصيد صفر يعني الحساب مسدّد بالكامل.
        return $"مرحباً {customer.Name}، كيف حالك؟ معك متجر {safeStoreName}، رصيدك مسدّد بالكامل (لا لك ولا عليك). شكراً لتعاملكم معنا.";
    }

    /// <summary>
    /// يتحقق من صحة بيانات العميل الأساسية وينظّف المسافات الزائدة.
    /// </summary>
    /// <param name="customer">كائن العميل المراد فحصه.</param>
    private static void ValidateAndNormalizeCustomer(Customer customer)
    {
        // نتحقق أن كائن العميل نفسه ليس فارغًا.
        if (customer is null)
        {
            throw new ArgumentNullException(nameof(customer), "بيانات العميل مطلوبة.");
        }

        // نتحقق أن اسم العميل أو المورد مُدخل وليس مسافات فقط.
        if (string.IsNullOrWhiteSpace(customer.Name))
        {
            throw new ArgumentException($"يرجى إدخال {AccountTypeLabels.NameField(customer.AccountType)}.", nameof(customer));
        }

        // نمنع إدخال حد ائتماني سالب.
        if (customer.CreditLimit < PagingConstants.MinimumCreditLimit)
        {
            throw new ArgumentException("سقف الدين لا يمكن أن يكون أقل من صفر.", nameof(customer));
        }

        // نزيل المسافات الزائدة من الاسم، ونحوّل أرقام الهاتف إلى إنجليزية (أو null إن كان فارغًا).
        customer.Name = customer.Name.Trim();
        customer.Phone = string.IsNullOrWhiteSpace(customer.Phone)
            ? null
            : DigitNormalizer.NormalizeToEnglishDigits(customer.Phone.Trim());
    }

    /// <summary>
    /// يتحقق أن رقم الصفحة وحجمها ضمن النطاق المسموح به.
    /// </summary>
    /// <param name="pageNumber">رقم الصفحة.</param>
    /// <param name="pageSize">عدد العناصر في الصفحة.</param>
    private static void ValidatePaging(int pageNumber, int pageSize)
    {
        // نتحقق أن رقم الصفحة لا يقل عن الصفحة الأولى (1).
        if (pageNumber < PagingConstants.FirstPageNumber)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "رقم الصفحة يجب أن يكون 1 أو أكبر.");
        }

        // نتحقق أن حجم الصفحة بين 1 والحد الأقصى المسموح به.
        if (pageSize < PagingConstants.FirstPageNumber || pageSize > PagingConstants.MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), "عدد العناصر في الصفحة خارج النطاق المسموح.");
        }
    }
}
