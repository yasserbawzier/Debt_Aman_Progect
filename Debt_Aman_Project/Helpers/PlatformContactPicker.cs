using DebtAman.Logic.Helpers;

namespace Debt_Aman_Project.Helpers;

/// <summary>
/// بيانات جهة الاتصال المختارة من منتقي جهات الاتصال الرسمي في النظام.
/// </summary>
public sealed record PickedContactResult(string? Name, string? Phone);

/// <summary>
/// أداة مساعدة تفتح منتقي جهات الاتصال الرسمي في أندرويد (ACTION_PICK)
/// بدون طلب صلاحية READ_CONTACTS الحساسة، مما يضمن التوافق الكامل مع سياسات Google Play.
/// </summary>
public static class PlatformContactPicker
{
#if ANDROID
    private const int RequestCodePickContact = 9413;
    private const string YemenCountryCode = "967";
    private const int YemenLocalPhoneLength = 9;
    private static TaskCompletionSource<PickedContactResult?>? _contactPickerTcs;

    /// <summary>
    /// يستقبل نتيجة اختيار جهة الاتصال من MainActivity.OnActivityResult على أندرويد.
    /// </summary>
    public static void HandleAndroidContactPickerResult(
        int requestCode,
        Android.App.Result resultCode,
        Android.Content.Intent? data)
    {
        if (requestCode != RequestCodePickContact)
        {
            return;
        }

        TaskCompletionSource<PickedContactResult?>? pending = _contactPickerTcs;
        _contactPickerTcs = null;

        if (resultCode != Android.App.Result.Ok || data?.Data is null)
        {
            pending?.TrySetResult(null);
            return;
        }

        try
        {
            Android.Content.Context context = Platform.CurrentActivity ?? Android.App.Application.Context;
            Android.Content.ContentResolver? resolver = context.ContentResolver;
            if (resolver is null)
            {
                pending?.TrySetResult(null);
                return;
            }

            string[] projection =
            [
                Android.Provider.ContactsContract.Contacts.InterfaceConsts.DisplayName,
                Android.Provider.ContactsContract.CommonDataKinds.Phone.Number
            ];

            using Android.Database.ICursor? cursor = resolver.Query(data.Data, projection, null, null, null);
            if (cursor is null || !cursor.MoveToFirst())
            {
                pending?.TrySetResult(null);
                return;
            }

            int nameIdx = cursor.GetColumnIndex(Android.Provider.ContactsContract.Contacts.InterfaceConsts.DisplayName);
            int phoneIdx = cursor.GetColumnIndex(Android.Provider.ContactsContract.CommonDataKinds.Phone.Number);

            string? displayName = nameIdx >= 0 && !cursor.IsNull(nameIdx) ? cursor.GetString(nameIdx)?.Trim() : null;
            string? rawPhone = phoneIdx >= 0 && !cursor.IsNull(phoneIdx) ? cursor.GetString(phoneIdx) : null;
            string? normalizedPhone = NormalizePickedPhone(rawPhone);

            pending?.TrySetResult(new PickedContactResult(displayName, normalizedPhone));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"تعذّرت قراءة جهة الاتصال المختارة: {ex.Message}");
            pending?.TrySetResult(null);
        }
    }

    private static string? NormalizePickedPhone(string? rawPhone)
    {
        if (string.IsNullOrWhiteSpace(rawPhone))
        {
            return null;
        }

        string english = DigitNormalizer.NormalizeToEnglishDigits(rawPhone);
        string digits = new string(english.Where(char.IsDigit).ToArray());

        if (digits.StartsWith("00" + YemenCountryCode, StringComparison.Ordinal))
        {
            digits = digits[5..];
        }
        else if (digits.StartsWith(YemenCountryCode, StringComparison.Ordinal) && digits.Length > YemenLocalPhoneLength)
        {
            digits = digits[3..];
        }

        if (digits.StartsWith('0') && digits.Length == YemenLocalPhoneLength + 1)
        {
            digits = digits[1..];
        }

        return string.IsNullOrEmpty(digits) ? null : digits;
    }
#endif

    /// <summary>
    /// يفتح منتقي جهات الاتصال ويعيد الاسم ورقم الهاتف بعد تنظيفه، أو null عند الإلغاء أو عدم الدعم.
    /// </summary>
    public static Task<PickedContactResult?> PickContactAsync()
    {
#if ANDROID
        Android.App.Activity? activity = Platform.CurrentActivity;
        if (activity is null)
        {
            return Task.FromResult<PickedContactResult?>(null);
        }

        _contactPickerTcs?.TrySetResult(null);
        var pickerTcs = new TaskCompletionSource<PickedContactResult?>();
        _contactPickerTcs = pickerTcs;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                using var intent = new Android.Content.Intent(
                    Android.Content.Intent.ActionPick,
                    Android.Provider.ContactsContract.CommonDataKinds.Phone.ContentUri);
                activity.StartActivityForResult(intent, RequestCodePickContact);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"تعذّر فتح جهات الاتصال: {ex.Message}");
                _contactPickerTcs = null;
                pickerTcs.TrySetResult(null);
            }
        });

        return pickerTcs.Task;
#else
        return Task.FromResult<PickedContactResult?>(null);
#endif
    }
}
