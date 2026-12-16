using System.Diagnostics;
using System.Runtime.CompilerServices;
using DebtAman.Logic.Helpers;

namespace Debt_Aman_Project.Helpers;

/// <summary>
/// ينسّق حقول المبالغ المالية (Entry) بفواصل الآلاف لحظيًا أثناء الكتابة مع حماية كاملة
/// من الإغلاق المفاجئ على أندرويد: يؤجّل تعديل النص إلى خارج حدث TextWatcher عبر Dispatcher،
/// ويضبط KeyListener لقبول الفاصلة، ويحصر موضع المؤشر ضمن حدود النص الفعلية.
/// </summary>
public static class EntryDigitFormattingHelper
{
    // رمز فاصلة الآلاف المستخدم داخل حقول المبالغ.
    private const char ThousandsSeparator = ',';

#if ANDROID
    // الأحرف المسموح بها في لوحة المفاتيح الرقمية لأندرويد حتى لا يحذف النظام الفاصلة (,) عند التنسيق.
    private const string AcceptedAndroidAmountChars = "0123456789,\u0660\u0661\u0662\u0663\u0664\u0665\u0666\u0667\u0668\u0669\u06F0\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7\u06F8\u06F9";

    // يحتفظ بـ DigitsKeyListener مستقل لكل AppCompatEditText دون تسريب للذاكرة.
    private static readonly ConditionalWeakTable<AndroidX.AppCompat.Widget.AppCompatEditText, Android.Text.Method.DigitsKeyListener> AndroidKeyListeners = new();

    // يمنع ربط حدث ViewAttachedToWindow أكثر من مرة على نفس عنصر أندرويد.
    private static readonly ConditionalWeakTable<AndroidX.AppCompat.Widget.AppCompatEditText, object> AttachedAndroidEditTexts = new();
#endif

    // جدول مراجع ضعيفة يسجّل حقول المبالغ المفعّل عليها التنسيق دون التسبب في تسرب للذاكرة.
    private static readonly ConditionalWeakTable<Entry, object> RegisteredAmountEntries = new();

    // مجموعة تحمي من إعادة دخول حدث TextChanged أثناء تعديل النص برمجيًا.
    private static readonly HashSet<Entry> ActiveFormattingEntries = new();

    // تمنع جدولة أكثر من عملية تنسيق متراكمة لنفس الحقل في نفس الإطار.
    private static readonly HashSet<Entry> ScheduledEntries = new();

    // تحفظ آخر طلب تنسيق لكل حقل حتى يُنفّذ بأمان خارج دورة TextWatcher على أندرويد.
    private static readonly Dictionary<Entry, PendingFormatRequest> PendingRequests = new();

    /// <summary>
    /// بيانات مؤقتة لطلب تنسيق مؤجّل يُنفّذ على الإطار التالي للواجهة.
    /// </summary>
    private sealed record PendingFormatRequest(string? OldText, string ExpectedNewText, int CursorPosition);

    /// <summary>
    /// يربط حقلًا أو أكثر من حقول المبالغ المالية بتنسيق فواصل الآلاف الآمن تلقائيًا.
    /// يُستخدم فقط مع القيم المالية (الفاتورة، السعر، السند، سقف الدين) وليس مع أرقام الجوال أو الكمية.
    /// </summary>
    /// <param name="entries">حقول المبالغ المراد تفعيل الفواصل فيها.</param>
    public static void AttachAmountFormatting(params Entry[] entries)
    {
        foreach (Entry entry in entries)
        {
            // نتحقق من عدم تسجيل نفس الحقل مرتين حتى لا تتكرر الأحداث.
            if (RegisteredAmountEntries.TryGetValue(entry, out _))
            {
                continue;
            }

            RegisteredAmountEntries.Add(entry, new object());
            entry.TextChanged += OnAmountEntryTextChanged;
            entry.HandlerChanged += OnAmountEntryHandlerChanged;
            ApplyPlatformKeyboardIfReady(entry);
        }
    }

    /// <summary>
    /// يتحقق هل حقل الإدخال مسجّل كحقل مبلغ مالي مفعّل عليه تنسيق الفواصل.
    /// </summary>
    public static bool IsAmountEntry(Entry entry)
    {
        return RegisteredAmountEntries.TryGetValue(entry, out _);
    }

#if ANDROID
    /// <summary>
    /// يضبط KeyListener على أندرويد لحقول المبالغ فقط ليُبقي لوحة الأرقام مفتوحة مع السماح بالفاصلة (,)
    /// ويعطّل EmojiCompat على الحقل الرقمي لمنع تعارض spans في SpannableStringBuilder.
    /// </summary>
    public static void ApplyAndroidAmountKeyListener(AndroidX.AppCompat.Widget.AppCompatEditText editText)
    {
        Android.Text.Method.DigitsKeyListener listener = AndroidKeyListeners.GetValue(
            editText,
            static _ => Android.Text.Method.DigitsKeyListener.GetInstance(AcceptedAndroidAmountChars));

        editText.EmojiCompatEnabled = false;

        if (!ReferenceEquals(editText.KeyListener, listener))
        {
            editText.KeyListener = listener;
        }

        // نضبط نوع الإدخال الخام لإبقاء لوحة الأرقام (0-9) ظاهرة دون مسح KeyListener.
        editText.SetRawInputType(Android.Text.InputTypes.ClassNumber);
        AttachAndroidWindowGuard(editText);
    }

    /// <summary>
    /// يعيد تأكيد KeyListener عند ربط العنصر بالنافذة بعد اكتمال جميع mappers الخاصة بـ MAUI.
    /// </summary>
    private static void AttachAndroidWindowGuard(AndroidX.AppCompat.Widget.AppCompatEditText editText)
    {
        if (AttachedAndroidEditTexts.TryGetValue(editText, out _))
        {
            return;
        }

        AttachedAndroidEditTexts.Add(editText, new object());
        editText.ViewAttachedToWindow += (_, _) => ApplyAndroidAmountKeyListener(editText);
    }
#endif

    /// <summary>
    /// يعيد تطبيق إعدادات لوحة المفاتيح على أندرويد فور ربط الحقل بالمعالج الأصلي للمنصة.
    /// </summary>
    private static void OnAmountEntryHandlerChanged(object? sender, EventArgs e)
    {
        if (sender is Entry entry)
        {
            ApplyPlatformKeyboardIfReady(entry);
        }
    }

    /// <summary>
    /// يطبّق إعدادات KeyListener المسموح فيها بالفاصلة على أندرويد إذا كان المعالج الأصلي جاهزًا.
    /// </summary>
    private static void ApplyPlatformKeyboardIfReady(Entry entry)
    {
#if ANDROID
        if (entry.Handler?.PlatformView is AndroidX.AppCompat.Widget.AppCompatEditText editText)
        {
            ApplyAndroidAmountKeyListener(editText);
        }
#endif
    }

    /// <summary>
    /// يكتشف الحاجة لتنسيق النص ويؤجّل التعديل عبر Dispatcher حتى يكتمل TextWatcher في أندرويد بأمان
    /// دون تعديل entry.Text بشكل متزامن داخل OnTextChanged (وهو سبب الإغلاق المفاجئ على أندرويد).
    /// </summary>
    private static void OnAmountEntryTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is not Entry entry || ActiveFormattingEntries.Contains(entry))
        {
            return;
        }

        string input = e.NewTextValue ?? string.Empty;
        if (string.IsNullOrEmpty(input))
        {
            PendingRequests.Remove(entry);
            return;
        }

        int currentCursor = GetCurrentCursorPosition(entry, input);
        if (!NeedsFormatting(e.OldTextValue, input, currentCursor))
        {
            return;
        }

        // نسجّل الطلب ونؤجّل التعديل للإطار التالي خارج دورة SpannableStringBuilder على أندرويد.
        PendingRequests[entry] = new PendingFormatRequest(e.OldTextValue, input, currentCursor);
        if (ScheduledEntries.Add(entry))
        {
            if (entry.Dispatcher?.Dispatch(() => ApplyDeferredFormatting(entry)) != true)
            {
                ScheduledEntries.Remove(entry);
                PendingRequests.Remove(entry);
            }
        }
    }

    /// <summary>
    /// يؤجّل استبدال نص حقل إدخال (مثل أرقام الجوال أو الكمية) إلى الإطار التالي عبر Dispatcher
    /// لمنع تعديل entry.Text متزامنًا داخل TextChanged (تجنّبًا لإغلاق أندرويد في SpannableStringBuilder).
    /// </summary>
    public static void DeferSanitizedTextUpdate(Entry entry, string sanitizedText)
    {
        if (ActiveFormattingEntries.Contains(entry) ||
            string.Equals(entry.Text, sanitizedText, StringComparison.Ordinal))
        {
            return;
        }

        entry.Dispatcher?.Dispatch(() =>
        {
            if (!ActiveFormattingEntries.Add(entry))
            {
                return;
            }

            try
            {
                if (!string.Equals(entry.Text, sanitizedText, StringComparison.Ordinal))
                {
                    entry.Text = sanitizedText;
                    SetSafeCursorPosition(entry, sanitizedText.Length);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Sanitized text update warning: {ex.Message}");
            }
            finally
            {
                ActiveFormattingEntries.Remove(entry);
            }
        });
    }

    /// <summary>
    /// يتحقق هل النص الحالي يحتاج إعادة تنسيق بفواصل الآلاف أو معالجة حذف فاصلة.
    /// </summary>
    private static bool NeedsFormatting(string? oldText, string input, int currentCursor)
    {
        if (IsSingleCommaDeletion(oldText, input, currentCursor))
        {
            return true;
        }

        return !string.Equals(input, DigitNormalizer.FormatAmountWithCommas(input), StringComparison.Ordinal);
    }

    /// <summary>
    /// ينفّذ التنسيق الفعلي بأمان على خيط الواجهة بعد انتهاء حدث TextWatcher في أندرويد.
    /// </summary>
    private static void ApplyDeferredFormatting(Entry entry)
    {
        ScheduledEntries.Remove(entry);
        PendingRequests.TryGetValue(entry, out PendingFormatRequest? pending);
        PendingRequests.Remove(entry);

        if (!ActiveFormattingEntries.Add(entry))
        {
            return;
        }

        try
        {
            FormatEntryTextSafely(entry, pending);
        }
        catch (Exception ex)
        {
            // نمنع أي خطأ منصة عارض في حقل الإدخال من إغلاق التطبيق ونسجّله للتشخيص.
            Debug.WriteLine($"Amount formatting error: {ex.Message}");
        }
        finally
        {
            ActiveFormattingEntries.Remove(entry);
        }
    }

    /// <summary>
    /// ينسّق النص الظاهر داخل حقل المبلغ بفواصل الآلاف ويعيد ضبط المؤشر في موضعه الطبيعي.
    /// </summary>
    private static void FormatEntryTextSafely(Entry entry, PendingFormatRequest? pending)
    {
        string input = entry.Text ?? string.Empty;
        if (string.IsNullOrEmpty(input))
        {
            return;
        }

        ApplyPlatformKeyboardIfReady(entry);

        bool matchesPending = pending is not null && string.Equals(input, pending.ExpectedNewText, StringComparison.Ordinal);
        int currentCursor = matchesPending ? pending!.CursorPosition : GetCurrentCursorPosition(entry, input);

        if (matchesPending)
        {
            AdjustForDeletedComma(pending!.OldText, ref input, ref currentCursor);
        }

        int digitsAfterCursor = CountDigitsFrom(input, currentCursor);
        string formatted = DigitNormalizer.FormatAmountWithCommas(input);

        if (string.Equals(entry.Text, formatted, StringComparison.Ordinal))
        {
            return;
        }

        entry.Text = formatted;
        int targetCursor = CalculateCursorFromRightDigits(formatted, digitsAfterCursor);
        SetSafeCursorPosition(entry, targetCursor);
    }

    /// <summary>
    /// يتحقق هل التعديل الوحيد الذي حدث هو حذف فاصلة آلاف واحدة بزر Backspace.
    /// </summary>
    private static bool IsSingleCommaDeletion(string? oldText, string input, int currentCursor)
    {
        return !string.IsNullOrEmpty(oldText)
            && oldText.Length == input.Length + 1
            && currentCursor > 0
            && currentCursor < oldText.Length
            && oldText[currentCursor] == ThousandsSeparator
            && string.Equals(oldText.Remove(currentCursor, 1), input, StringComparison.Ordinal);
    }

    /// <summary>
    /// إذا ضغط المستخدم زر الحذف (Backspace) مباشرة بعد فاصلة آلاف، نحذف الرقم السابق لها
    /// حتى يستجيب الحذف بشكل طبيعي ولا يعيد التنسيق الفاصلة فقط.
    /// </summary>
    private static void AdjustForDeletedComma(string? oldText, ref string input, ref int currentCursor)
    {
        if (!IsSingleCommaDeletion(oldText, input, currentCursor))
        {
            return;
        }

        input = input.Remove(currentCursor - 1, 1);
        currentCursor--;
    }

    /// <summary>
    /// يقرأ موضع المؤشر الحقيقي مباشرة من عنصر المنصة لتجنّب تأخر تحديث CursorPosition على أندرويد.
    /// </summary>
    private static int GetCurrentCursorPosition(Entry entry, string input)
    {
#if ANDROID
        if (entry.Handler?.PlatformView is AndroidX.AppCompat.Widget.AppCompatEditText editText)
        {
            int selectionEnd = editText.SelectionEnd;
            if (selectionEnd >= 0)
            {
                return Math.Clamp(selectionEnd, 0, input.Length);
            }
        }
#elif WINDOWS
        if (entry.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.TextBox textBox)
        {
            return Math.Clamp(textBox.SelectionStart, 0, input.Length);
        }
#endif
        return Math.Clamp(entry.CursorPosition, 0, input.Length);
    }

    /// <summary>
    /// يحسب عدد الأرقام الموجودة بعد موضع المؤشر في النص المدخل.
    /// </summary>
    private static int CountDigitsFrom(string input, int startIndex)
    {
        int count = 0;
        for (int index = Math.Clamp(startIndex, 0, input.Length); index < input.Length; index++)
        {
            if (char.IsDigit(input[index]))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// يحسب موضع المؤشر الصحيح داخل النص المنسّق بالاعتماد على عدد الأرقام المتبقية يمين المؤشر.
    /// </summary>
    private static int CalculateCursorFromRightDigits(string formatted, int digitsAfterCursor)
    {
        if (digitsAfterCursor <= 0)
        {
            return formatted.Length;
        }

        int remainingDigits = digitsAfterCursor;
        for (int index = formatted.Length - 1; index >= 0; index--)
        {
            if (!char.IsAsciiDigit(formatted[index]))
            {
                continue;
            }

            remainingDigits--;
            if (remainingDigits == 0)
            {
                // إذا سبقت هذا الرقم فاصلة نضع المؤشر قبلها ليكون الحذف والإضافة طبيعيين.
                return index > 0 && formatted[index - 1] == ThousandsSeparator ? index - 1 : index;
            }
        }

        return 0;
    }

    /// <summary>
    /// يضبط موضع المؤشر داخل الحدود الفعلية للنص على المنصة لمنع IndexOutOfBoundsException على أندرويد.
    /// </summary>
    private static void SetSafeCursorPosition(Entry entry, int targetCursor)
    {
        int actualLength = (entry.Text ?? string.Empty).Length;
        int safeCursor = Math.Clamp(targetCursor, 0, actualLength);

#if ANDROID
        if (entry.Handler?.PlatformView is AndroidX.AppCompat.Widget.AppCompatEditText editText)
        {
            int nativeLength = editText.Text?.Length ?? 0;
            editText.SetSelection(Math.Clamp(safeCursor, 0, nativeLength));
            return;
        }
#endif
        entry.CursorPosition = safeCursor;
    }
}
