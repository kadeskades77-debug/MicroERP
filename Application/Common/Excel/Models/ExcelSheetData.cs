using MicroERP.Domin.Enums;

namespace MicroERP.Application.Common.Excel.Models;

public class ExcelSheetData
{
    public string SheetName { get; set; } = "Sheet1";

    public int? BoldRowIndex { get; set; }

    public IReadOnlyList<IReadOnlyList<object?>> TopRows { get; set; }
        = Array.Empty<IReadOnlyList<object?>>();

    public string? SectionTitle { get; set; }

    /// <summary>
    /// Optional report title rendered as the first (merged) row of the
    /// worksheet. Null/whitespace (the default) renders no title row,
    /// keeping every existing export byte-identical.
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// Optional Excel number formats for data rows, keyed by zero-based
    /// column index (same indexing as <see cref="Headers"/> and
    /// <see cref="ExcelSheetRow.Values"/>). Null/empty (the default)
    /// applies no number formats, keeping every existing export
    /// byte-identical. The format only changes display; the underlying
    /// numeric value is never rounded or converted to text.
    /// </summary>
    public IReadOnlyDictionary<int, string>? ColumnNumberFormats { get; set; }

    public IReadOnlyList<string> Headers { get; set; }
        = Array.Empty<string>();

    public List<ExcelSheetRow> Rows { get; set; } = [];
}