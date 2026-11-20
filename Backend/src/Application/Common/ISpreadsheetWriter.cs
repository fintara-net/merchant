namespace PermissionApp.Application.Common;

/// <summary>Writes rows to an Excel workbook (.xlsx).</summary>
public interface ISpreadsheetWriter
{
    /// <param name="rows">Cell values: text, numbers (decimal/long/int) or DateTime.</param>
    byte[] Write(string sheetName, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object?>> rows);
}
