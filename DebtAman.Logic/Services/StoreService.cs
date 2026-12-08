using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using DebtAman.Data.Database;
using DebtAman.Data.Models;
using DebtAman.Data.Repositories;
using DebtAman.Logic.Helpers;
using Microsoft.Data.Sqlite;

namespace DebtAman.Logic.Services;

/// <summary>
/// خدمة طبقة المنطق الخاصة بتسجيل المتجر، تسجيل الدخول بالرمز السري، والنسخ الاحتياطي المحلي.
/// </summary>
public class StoreService
{
    // مرجع مستودع بيانات المتجر في طبقة البيانات.
    private readonly StoreRepository _storeRepository;

    // مرجع مصنع اتصالات SQLite لأخذ النسخ الاحتياطية بأمان.
    private readonly SqliteConnectionFactory _connectionFactory;

    // مرجع مُهيّئ قاعدة البيانات لتطبيق أي ترقيات أعمدة أو فهارس على النسخ الاحتياطية المستوردة القديمة.
    private readonly DatabaseInitializer _databaseInitializer;

    // أقل طول مسموح به للرمز السري لحماية التطبيق.
    private const int MinPasswordLength = 4;

    // أقل طول مسموح به لرقم هاتف المتجر.
    private const int MinPhoneLength = 9;

    /// <summary>
    /// يهيئ خدمة المتجر باستقبال مستودع المتجر ومصنع اتصالات ومُهيّئ قاعدة البيانات.
    /// </summary>
    public StoreService(
        StoreRepository storeRepository,
        SqliteConnectionFactory connectionFactory,
        DatabaseInitializer databaseInitializer)
    {
        // نحفظ مرجع مستودع المتجر للتعامل مع جدول Stores.
        _storeRepository = storeRepository;

        // نحفظ مرجع مصنع الاتصالات لتنفيذ النسخ الاحتياطي الآمن.
        _connectionFactory = connectionFactory;

        // نحفظ مرجع المُهيّئ لترقية أي قاعدة بيانات قديمة يتم استيرادها تلقائيًا.
        _databaseInitializer = databaseInitializer;
    }

    /// <summary>
    /// يتحقق مما إذا كان هناك متجر مسجل بالفعل في قاعدة البيانات المحلية.
    /// </summary>
    public async Task<bool> HasRegisteredStoreAsync()
    {
        // نجلب سجل المتجر من طبقة البيانات ونرجع true إذا كان موجودًا.
        Store? existingStore = await _storeRepository.GetAsync();
        return existingStore is not null;
    }

    /// <summary>
    /// يجلب بيانات المتجر المسجل في القاعدة (أو null إذا لم يُسجّل متجر بعد).
    /// </summary>
    public async Task<Store?> GetStoreAsync()
    {
        // نطلب سجل المتجر الوحيد من المستودع مباشرة.
        return await _storeRepository.GetAsync();
    }

    /// <summary>
    /// يجلب اسم المتجر المسجل لعرضه في الرسائل، أو «أمان الديون» كبديل افتراضي إذا لم يُسجّل بعد.
    /// </summary>
    public async Task<string> GetStoreNameOrDefaultAsync()
    {
        Store? store = await _storeRepository.GetAsync();
        return string.IsNullOrWhiteSpace(store?.StoreName) ? "أمان الديون" : store.StoreName.Trim();
    }

    /// <summary>
    /// يجهّز كائن متجر جديد بعد التحقق من المدخلات والموافقة على سياسة الخصوصية وعدم وجود متجر مسجل محليًا.
    /// </summary>
    public async Task<Store> PrepareNewStoreAsync(string storeName, string storePhone, string password, bool privacyPolicyAccepted = true)
    {
        // نتحقق من صحة مدخلات المتجر الجديد ونطبّع الأرقام قبل التجهيز.
        (string cleanName, string cleanPhone, string cleanPassword) = ValidateRegistrationInput(storeName, storePhone, password);

        if (!privacyPolicyAccepted)
        {
            throw new ArgumentException("يرجى الموافقة على سياسة الخصوصية وشروط الاستخدام قبل إنشاء الحساب.");
        }

        // نتأكد من عدم وجود متجر مسجل مسبقًا في نفس قاعدة البيانات المحلية.
        if (await HasRegisteredStoreAsync())
        {
            throw new InvalidOperationException("يوجد حساب متجر مسجل بالفعل على هذا الجهاز. يمكنك تسجيل الدخول إليه من شاشة الحساب الحالي.");
        }

        // ننشئ كائن المتجر بمعرّف فريد وكلمة مرور مشفرة بـ SHA256 وتوثيق تاريخ الموافقة على سياسة الخصوصية.
        return new Store
        {
            Id = Guid.NewGuid().ToString(),
            StoreName = cleanName,
            StorePhone = cleanPhone,
            PasswordHash = ComputeSha256Hash(cleanPassword),
            IsActive = true,
            PrivacyPolicyAccepted = true,
            PrivacyPolicyAcceptedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss")
        };
    }

    /// <summary>
    /// يحفظ كائن المتجر المجهّز داخل جدول Stores في قاعدة البيانات المحلية.
    /// </summary>
    public async Task SaveStoreAsync(Store store)
    {
        // نمرّر الكائن الجاهز مباشرة لمستودع المتجر في طبقة البيانات.
        await _storeRepository.AddAsync(store);
    }

    /// <summary>
    /// يسجّل حساب متجر جديد محليًا بعد التحقق من الاسم والرقم وتشفير كلمة المرور بـ SHA256.
    /// </summary>
    public async Task<Store> RegisterStoreAsync(string storeName, string storePhone, string password)
    {
        // نجهّز كائن المتجر ثم نحفظه مباشرة في قاعدة البيانات المحلية.
        Store newStore = await PrepareNewStoreAsync(storeName, storePhone, password);
        await SaveStoreAsync(newStore);
        return newStore;
    }

    /// <summary>
    /// يتحقق من بيانات تسجيل الدخول للحساب المحفوظ محليًا (بالرمز السري، ورقم المتجر إن أُدخل).
    /// </summary>
    public async Task<Store> LoginAsync(string? enteredStorePhone, string password)
    {
        // نطبّع كلمة المرور للتعامل مع الأرقام العربية أو الإنجليزية بنفس الكفاءة.
        string cleanPassword = DigitNormalizer.NormalizeToEnglishDigits(password ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(cleanPassword))
        {
            throw new ArgumentException("يرجى إدخال كلمة المرور أولاً.", nameof(password));
        }

        // نجلب حساب المتجر المحفوظ في قاعدة البيانات المحلية.
        Store? existingStore = await _storeRepository.GetAsync();
        if (existingStore is null)
        {
            throw new InvalidOperationException("لا يوجد حساب متجر محفوظ على هذا الجهاز. يرجى استيراد قاعدة بياناتك أولاً أو إنشاء حساب جديد.");
        }

        // نتحقق من مطابقة رقم المتجر فقط إذا كانت خانة الرقم ظاهرة ومملوءة.
        VerifyEnteredPhoneIfProvided(enteredStorePhone, existingStore.StorePhone);

        // نقارن هاش كلمة المرور المدخلة بالهاش المحفوظ في القاعدة.
        if (!string.Equals(ComputeSha256Hash(cleanPassword), existingStore.PasswordHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("كلمة المرور غير صحيحة. يرجى التأكد والمحاولة مرة أخرى.");
        }

        // نمنع الدخول إذا كان الحساب موقوفًا.
        if (!existingStore.IsActive)
        {
            throw new InvalidOperationException("حساب هذا المتجر غير مفعل حاليًا.");
        }

        // نرجع بيانات المتجر بعد نجاح التحقق.
        return existingStore;
    }

    /// <summary>
    /// يغيّر الرمز السري للمتجر بعد التحقق من طوله وتشفيره بـ SHA256.
    /// </summary>
    public async Task ChangePasswordAsync(string newPassword)
    {
        // نطبّع الرمز الجديد ونتحقق من استيفائه الحد الأدنى للطول.
        string cleanPassword = DigitNormalizer.NormalizeToEnglishDigits(newPassword ?? string.Empty).Trim();
        if (cleanPassword.Length < MinPasswordLength)
        {
            throw new ArgumentException($"الرمز السري يجب أن يتكون من {MinPasswordLength} أحرف أو أرقام على الأقل.", nameof(newPassword));
        }

        // نشفّر الرمز الجديد ونحدّث سجل المتجر الحالي.
        string passwordHash = ComputeSha256Hash(cleanPassword);
        Store? existingStore = await _storeRepository.GetAsync();
        if (existingStore is null)
        {
            throw new InvalidOperationException("لا يوجد حساب متجر مسجل لتغيير رمزه.");
        }

        await _storeRepository.UpdatePasswordHashAsync(existingStore.Id, passwordHash);
    }

    /// <summary>
    /// يغيّر الرمز السري للمتجر بعد التحقق أولاً من صحة الرمز الحالي وتطابق الرمز الجديد مع تأكيده.
    /// </summary>
    public async Task ChangePasswordVerifiedAsync(string currentPassword, string newPassword, string confirmPassword)
    {
        string cleanCurrent = DigitNormalizer.NormalizeToEnglishDigits(currentPassword ?? string.Empty).Trim();
        string cleanNew = DigitNormalizer.NormalizeToEnglishDigits(newPassword ?? string.Empty).Trim();
        string cleanConfirm = DigitNormalizer.NormalizeToEnglishDigits(confirmPassword ?? string.Empty).Trim();

        if (string.IsNullOrEmpty(cleanCurrent))
        {
            throw new ArgumentException("يرجى إدخال الرمز الحالي أولاً.", nameof(currentPassword));
        }

        if (cleanNew.Length < MinPasswordLength)
        {
            throw new ArgumentException($"الرمز الجديد يجب أن يتكون من {MinPasswordLength} أحرف أو أرقام على الأقل.", nameof(newPassword));
        }

        if (!string.Equals(cleanNew, cleanConfirm, StringComparison.Ordinal))
        {
            throw new ArgumentException("الرمز الجديد وتأكيده غير متطابقين.", nameof(confirmPassword));
        }

        Store? existingStore = await _storeRepository.GetAsync();
        if (existingStore is null)
        {
            throw new InvalidOperationException("لا يوجد حساب متجر مسجل لتغيير رمزه.");
        }

        if (!string.Equals(ComputeSha256Hash(cleanCurrent), existingStore.PasswordHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("الرمز الحالي غير صحيح. يرجى التأكد والمحاولة مرة أخرى.");
        }

        await _storeRepository.UpdatePasswordHashAsync(existingStore.Id, ComputeSha256Hash(cleanNew));
    }

    /// <summary>
    /// يعيد تعيين كلمة المرور إذا طابق رقم المتجر المدخل الرقم المسجل في قاعدة البيانات المحلية.
    /// </summary>
    public async Task ResetPasswordByStorePhoneAsync(string storePhone, string newPassword, string confirmPassword)
    {
        // نطبّع المدخلات لدعم الأرقام العربية والإنجليزية بدون أخطاء.
        string cleanPhone = DigitNormalizer.NormalizeToEnglishDigits(storePhone ?? string.Empty).Trim();
        string cleanPassword = DigitNormalizer.NormalizeToEnglishDigits(newPassword ?? string.Empty).Trim();
        string cleanConfirm = DigitNormalizer.NormalizeToEnglishDigits(confirmPassword ?? string.Empty).Trim();

        ValidateResetInputs(cleanPhone, cleanPassword, cleanConfirm);

        // نجلب حساب المتجر المحفوظ محليًا ونتحقق من مطابقة رقم المتجر.
        Store? existingStore = await _storeRepository.GetAsync();
        if (existingStore is null)
        {
            throw new InvalidOperationException("لا يوجد حساب متجر محفوظ على هذا الجهاز لإعادة تعيين كلمة مروره.");
        }

        if (!string.Equals(cleanPhone, existingStore.StorePhone, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("رقم المتجر المدخل غير مطابق لرقم المتجر المسجل في قاعدة البيانات.");
        }

        // نعتمد كلمة المرور الجديدة بعد تشفيرها بـ SHA256.
        string newHash = ComputeSha256Hash(cleanPassword);
        await _storeRepository.UpdatePasswordHashAsync(existingStore.Id, newHash);
    }

    /// <summary>
    /// يتحقق من اكتمال وتطابق مدخلات استعادة كلمة المرور.
    /// </summary>
    private static void ValidateResetInputs(string cleanPhone, string cleanPassword, string cleanConfirm)
    {
        if (string.IsNullOrEmpty(cleanPhone))
        {
            throw new ArgumentException("يرجى إدخال رقم المتجر المسجل أولاً.", nameof(cleanPhone));
        }

        if (cleanPassword.Length < MinPasswordLength)
        {
            throw new ArgumentException($"كلمة المرور الجديدة يجب أن تتكون من {MinPasswordLength} أحرف أو أرقام على الأقل.", nameof(cleanPassword));
        }

        if (!string.Equals(cleanPassword, cleanConfirm, StringComparison.Ordinal))
        {
            throw new ArgumentException("كلمة المرور الجديدة وتأكيدها غير متطابقتين.", nameof(cleanConfirm));
        }
    }

    /// <summary>
    /// ينشئ نسخة احتياطية آمنة وكاملة من قاعدة بيانات SQLite (بعد دمج ملف WAL) في المسار المحدد.
    /// </summary>
    public async Task CreateLocalBackupAsync(string destinationFilePath)
    {
        // ننشئ مجلد النسخ الاحتياطية إذا لم يكن موجودًا.
        string? directory = Path.GetDirectoryName(destinationFilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // نستخدم BackupDatabase مع تعطيل Pooling حتى يُغلق مقبض الملف فورًا ويمكن ضغطه ومشاركته بدون قفل.
        var destinationBuilder = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = destinationFilePath,
            Pooling = false
        };

        await using var sourceConnection = await _connectionFactory.CreateOpenConnectionAsync();
        await using var destinationConnection = new Microsoft.Data.Sqlite.SqliteConnection(destinationBuilder.ToString());
        await destinationConnection.OpenAsync();
        sourceConnection.BackupDatabase(destinationConnection);
        await destinationConnection.CloseAsync();
    }

    /// <summary>
    /// يفرغ جميع جداول قاعدة البيانات المحلية نهائيًا (يُستدعى فقط بعد نجاح رفع النسخة الاحتياطية السحابية).
    /// </summary>
    public async Task ClearAllLocalDataAsync()
    {
        await _storeRepository.ClearAllDataAsync();
    }

    /// <summary>
    /// يستورد قاعدة بيانات من ملف نسخة احتياطية (.zip أو .db) بعد التحقق من سلامتها،
    /// ويستبدل بها القاعدة الحالية بأمان عبر SQLite BackupDatabase دون مشاكل قفل أو ملفات WAL.
    /// </summary>
    public async Task<Store> ImportDatabaseAsync(string sourceFilePath, string tempDirectory)
    {
        // نجهّز مجلد العمل المؤقت ونستخرج ملف القاعدة المرشح للاستيراد.
        Directory.CreateDirectory(tempDirectory);
        string candidateDbPath = Path.Combine(tempDirectory, $"import_{Guid.NewGuid():N}.db");

        try
        {
            ExtractOrCopyCandidateDatabase(sourceFilePath, candidateDbPath);
            ValidateImportedDatabaseFile(candidateDbPath);
            await ReplaceLiveDatabaseSafelyAsync(candidateDbPath);

            // نطبّق أي ترقيات أعمدة أو فهارس جديدة على القاعدة المستوردة (مثل أعمدة الموافقة على الخصوصية في النسخ القديمة).
            await _databaseInitializer.InitializeAsync();

            // نقرأ بيانات المتجر المستورد من القاعدة الحية لتحديث شاشة الدخول فورًا.
            Store? importedStore = await _storeRepository.GetAsync();
            if (importedStore is null)
            {
                throw new InvalidOperationException("قاعدة البيانات المستوردة لا تحتوي على حساب متجر مسجل.");
            }

            return importedStore;
        }
        finally
        {
            DeleteTempFileQuietly(candidateDbPath);
        }
    }

    // الترويسة القياسية لملفات SQLite (SQLite format 3\0) وملفات الضغط ZIP (PK).
    private static readonly byte[] SqliteFileHeader = Encoding.ASCII.GetBytes("SQLite format 3\0");
    private const byte ZipHeaderByte0 = (byte)'P';
    private const byte ZipHeaderByte1 = (byte)'K';

    /// <summary>
    /// يستخرج ملف .db من داخل ملف .zip أو ينسخ ملف .db مباشرة بالاعتماد على البايتات الفعلية للملف
    /// (وليس الامتداد فقط) حتى يعمل الاستيراد بسلاسة عند إرسال النسخة عبر واتساب أو Google Drive على أندرويد.
    /// </summary>
    private static void ExtractOrCopyCandidateDatabase(string sourceFilePath, string candidateDbPath)
    {
        byte[] header = ReadFileHeaderBytes(sourceFilePath, SqliteFileHeader.Length);

        if (IsZipHeader(header))
        {
            ExtractDatabaseFromZip(sourceFilePath, candidateDbPath);
            return;
        }

        if (IsSqliteHeader(header))
        {
            File.Copy(sourceFilePath, candidateDbPath, overwrite: true);
            return;
        }

        throw new InvalidOperationException("يرجى اختيار ملف نسخة احتياطية صالح بصيغة .zip أو .db فقط.");
    }

    private static byte[] ReadFileHeaderBytes(string filePath, int maxLength)
    {
        byte[] buffer = new byte[maxLength];
        using FileStream stream = File.OpenRead(filePath);
        int read = stream.Read(buffer, 0, maxLength);
        return read == maxLength ? buffer : buffer[..read];
    }

    private static bool IsZipHeader(byte[] header)
    {
        return header.Length >= 2 && header[0] == ZipHeaderByte0 && header[1] == ZipHeaderByte1;
    }

    private static bool IsSqliteHeader(byte[] header)
    {
        if (header.Length < SqliteFileHeader.Length)
        {
            return false;
        }

        for (int i = 0; i < SqliteFileHeader.Length; i++)
        {
            if (header[i] != SqliteFileHeader[i])
            {
                return false;
            }
        }

        return true;
    }

    private static void ExtractDatabaseFromZip(string zipPath, string candidateDbPath)
    {
        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        ZipArchiveEntry? dbEntry = archive.Entries.FirstOrDefault(
            entry => entry.Name.EndsWith(".db", StringComparison.OrdinalIgnoreCase)
                  || entry.Name.EndsWith(".sqlite", StringComparison.OrdinalIgnoreCase));

        // إذا تم تغيير اسم الملف داخل الضغط، نبحث عن أي ملف داخله يبدأ بترويسة SQLite الحقيقية.
        dbEntry ??= archive.Entries.FirstOrDefault(entry =>
        {
            if (entry.Length < SqliteFileHeader.Length)
            {
                return false;
            }

            using Stream entryStream = entry.Open();
            byte[] entryHeader = new byte[SqliteFileHeader.Length];
            int bytesRead = entryStream.Read(entryHeader, 0, entryHeader.Length);
            return bytesRead == SqliteFileHeader.Length && IsSqliteHeader(entryHeader);
        });

        if (dbEntry is null)
        {
            throw new InvalidOperationException("ملف الضغط المختار لا يحتوي على ملف قاعدة بيانات (.db).");
        }

        dbEntry.ExtractToFile(candidateDbPath, overwrite: true);
    }

    /// <summary>
    /// يتحقق أن الملف المستورد قاعدة بيانات SQLite صالحة وتحتوي جدول Stores بحساب متجر فعلي.
    /// </summary>
    private static void ValidateImportedDatabaseFile(string candidateDbPath)
    {
        var readOnlyBuilder = new SqliteConnectionStringBuilder
        {
            DataSource = candidateDbPath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        };

        try
        {
            using var connection = new SqliteConnection(readOnlyBuilder.ToString());
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = """SELECT COUNT(1) FROM "Stores";""";
            long storeCount = Convert.ToInt64(command.ExecuteScalar() ?? 0);

            if (storeCount <= 0)
            {
                throw new InvalidOperationException("قاعدة البيانات المختارة فارغة ولا تحتوي على حساب متجر مسجل.");
            }
        }
        catch (SqliteException)
        {
            throw new InvalidOperationException("الملف المختار تالف أو ليس قاعدة بيانات صالحة لتطبيق أمان الديون.");
        }
    }

    /// <summary>
    /// ينسخ جميع صفحات القاعدة المستوردة إلى قاعدة التطبيق الحية بأمان عبر BackupDatabase.
    /// </summary>
    private async Task ReplaceLiveDatabaseSafelyAsync(string candidateDbPath)
    {
        var sourceBuilder = new SqliteConnectionStringBuilder
        {
            DataSource = candidateDbPath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        };

        await using var sourceConnection = new SqliteConnection(sourceBuilder.ToString());
        await sourceConnection.OpenAsync();

        await using var destinationConnection = await _connectionFactory.CreateOpenConnectionAsync();
        sourceConnection.BackupDatabase(destinationConnection);
        await sourceConnection.CloseAsync();
    }

    /// <summary>
    /// يحذف الملف المؤقت بعد انتهاء الاستيراد بأمان.
    /// </summary>
    private static void DeleteTempFileQuietly(string filePath)
    {
        try
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
        catch (IOException ex)
        {
            Debug.WriteLine($"تعذّر حذف ملف الاستيراد المؤقت: {ex.Message}");
        }
    }

    /// <summary>
    /// يتحقق من صحة اسم المتجر ورقمه وكلمة المرور عند إنشاء حساب جديد.
    /// </summary>
    private static (string Name, string Phone, string Password) ValidateRegistrationInput(string storeName, string storePhone, string password)
    {
        // ننظّف النصوص ونحوّل الأرقام العربية إلى إنجليزية قياسية.
        string cleanName = (storeName ?? string.Empty).Trim();
        string cleanPhone = DigitNormalizer.NormalizeToEnglishDigits(storePhone ?? string.Empty).Trim();
        string cleanPassword = DigitNormalizer.NormalizeToEnglishDigits(password ?? string.Empty).Trim();

        if (string.IsNullOrEmpty(cleanName))
        {
            throw new ArgumentException("يرجى إدخال اسم المتجر.", nameof(storeName));
        }

        if (cleanPhone.Length < MinPhoneLength || !cleanPhone.All(char.IsDigit))
        {
            throw new ArgumentException("يرجى إدخال رقم متجر صحيح مكوّن من أرقام فقط.", nameof(storePhone));
        }

        if (cleanPassword.Length < MinPasswordLength)
        {
            throw new ArgumentException($"كلمة المرور يجب أن تتكون من {MinPasswordLength} أحرف أو أرقام على الأقل.", nameof(password));
        }

        return (cleanName, cleanPhone, cleanPassword);
    }

    /// <summary>
    /// يتحقق من مطابقة رقم المتجر المدخل للرقم المسجل في القاعدة إذا قام المستخدم بإدخاله.
    /// </summary>
    private static void VerifyEnteredPhoneIfProvided(string? enteredPhone, string registeredPhone)
    {
        // إذا كانت خانة الرقم مخفية (لأن المتجر مسجل محليًا) نتجاوز فحص الرقم.
        string cleanPhone = DigitNormalizer.NormalizeToEnglishDigits(enteredPhone ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(cleanPhone))
        {
            return;
        }

        if (!string.Equals(cleanPhone, registeredPhone, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("رقم المتجر المدخل غير مطابق للحساب المحفوظ على هذا الجهاز.");
        }
    }

    /// <summary>
    /// يشفّر النص باستخدام خوارزمية SHA256 لإخراج نص Hex قياسي.
    /// </summary>
    private static string ComputeSha256Hash(string input)
    {
        // نحسب بصمة SHA256 للنص بترميز UTF-8 ونحوّلها إلى نص ست عشري.
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes);
    }
}
