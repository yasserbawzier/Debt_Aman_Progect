namespace DebtAman.Logic.Models;

/// <summary>
/// يمثّل ملف PDF مستقلًا بالكامل (بحد أقصى 180 عميلًا) مع إجماليه الخاص في آخر صفحة،
/// سواء للعملاء الذين عليهم ديون أو للعملاء الذين لهم فلوس.
/// </summary>
public class AllDebtsReportPart
{
    public int PartNumber { get; set; }
    public int TotalParts { get; set; }
    public bool IsCreditSection { get; set; }
    public bool IsSupplierSection { get; set; }
    public int CustomerCount { get; set; }
    public string DisplayTitle { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string SuggestedFileName { get; set; } = string.Empty;
    public List<string> HtmlBatches { get; set; } = new();
    public string FullHtml { get; set; } = string.Empty;
}
