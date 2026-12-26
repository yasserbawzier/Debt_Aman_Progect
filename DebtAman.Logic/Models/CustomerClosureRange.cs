namespace DebtAman.Logic.Models;

/// <summary>
/// يمثّل نطاق كشف الحساب المحسوب تلقائيًا من آخر لحظة تصفّر فيها رصيد العميل أو المورد (رصيد = 0).
/// يحتوي على تاريخي العرض (من / إلى) وحدّ المؤشر الدقيق لتفادي أي تداخل في نفس اليوم أو نفس الثانية.
/// </summary>
public sealed record CustomerClosureRange(
    DateTime FromDate,
    DateTime ToDate,
    string? AfterIssueDate,
    int? AfterTypeCode,
    int? AfterNumber,
    string? AfterId,
    bool HasPreviousClosure,
    bool IsCurrentlySettled);
