using ClosedXML.Excel;
using PermissionApp.Application.Common;

namespace PermissionApp.Infrastructure.Reports;

/// <summary>Excel workbooks with ClosedXML: a bold, frozen header row and sized columns.</summary>
public sealed class ClosedXmlSpreadsheetWriter : ISpreadsheetWriter
{
    public byte[] Write(string sheetName, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object?>> rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(sheetName);

        for (var c = 0; c < headers.Count; c++)
        {
            sheet.Cell(1, c + 1).Value = headers[c];
        }
        var header = sheet.Row(1);
        header.Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);

        var r = 2;
        foreach (var row in rows)
        {
            for (var c = 0; c < row.Count; c++)
            {
                var cell = sheet.Cell(r, c + 1);
                switch (row[c])
                {
                    case null:
                        break;
                    case DateTime date:
                        cell.Value = date;
                        cell.Style.DateFormat.Format = "yyyy-mm-dd hh:mm";
                        break;
                    case decimal amount:
                        cell.Value = amount;
                        cell.Style.NumberFormat.Format = "#,##0.00";
                        break;
                    case int or long:
                        cell.Value = Convert.ToDouble(row[c]);
                        break;
                    // Text as text, so IDs like card numbers and RRNs keep their leading zeros
                    case var other:
                        cell.Value = other.ToString();
                        break;
                }
            }
            r++;
        }

        sheet.Columns(1, headers.Count).AdjustToContents(1, Math.Min(r, 500), 8, 60);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
