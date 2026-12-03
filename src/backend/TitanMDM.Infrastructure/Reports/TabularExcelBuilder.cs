using System.Globalization;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace TitanMDM.Infrastructure.Reports;

/// <summary>
/// Excel de una tabla simple (encabezado + filas de texto) con una hoja
/// "Resumen". Lo usan las exportaciones de entregas y devoluciones de
/// Inventario (también las que pide Titan).
/// </summary>
public static class TabularExcelBuilder
{
    private const uint StyleHeader = 1;

    public static byte[] Build(
        string sheetName,
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string?>> rows,
        IReadOnlyList<KeyValuePair<string, string>> summary)
    {
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);

        using var stream = new MemoryStream();

        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook, true))
        {
            var workbook = document.AddWorkbookPart();
            workbook.Workbook = new Workbook();

            var styles = workbook.AddNewPart<WorkbookStylesPart>();
            styles.Stylesheet = Stylesheet();
            styles.Stylesheet.Save();

            var sheets = workbook.Workbook.AppendChild(new Sheets());

            var dataPart = workbook.AddNewPart<WorksheetPart>();
            dataPart.Worksheet = DataSheet(headers, rows);
            sheets.Append(new Sheet { Id = workbook.GetIdOfPart(dataPart), SheetId = 1, Name = SafeSheetName(sheetName) });

            var summaryPart = workbook.AddNewPart<WorksheetPart>();
            summaryPart.Worksheet = SummarySheet(summary);
            sheets.Append(new Sheet { Id = workbook.GetIdOfPart(summaryPart), SheetId = 2, Name = "Resumen" });

            workbook.Workbook.Save();
        }

        return stream.ToArray();
    }

    private static Worksheet DataSheet(
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string?>> rows)
    {
        var data = new SheetData();

        var header = new Row { RowIndex = 1 };
        foreach (var title in headers)
        {
            header.Append(Text(title, StyleHeader));
        }
        data.Append(header);

        uint index = 2;
        foreach (var values in rows)
        {
            var row = new Row { RowIndex = index++ };
            for (var column = 0; column < headers.Count; column++)
            {
                row.Append(Text(column < values.Count ? values[column] : null));
            }
            data.Append(row);
        }

        var lastColumn = ColumnName(Math.Max(1, headers.Count));
        var lastRow = Math.Max(1, rows.Count + 1);

        return new Worksheet(
            new SheetViews(new SheetView(
                new Pane
                {
                    VerticalSplit = 1,
                    TopLeftCell = "A2",
                    ActivePane = PaneValues.BottomLeft,
                    State = PaneStateValues.Frozen,
                })
            { WorkbookViewId = 0 }),
            new Columns(new Column { Min = 1, Max = (uint)Math.Max(1, headers.Count), Width = 24, CustomWidth = true }),
            data,
            new AutoFilter { Reference = $"A1:{lastColumn}{lastRow}" });
    }

    private static Worksheet SummarySheet(IReadOnlyList<KeyValuePair<string, string>> summary)
    {
        var data = new SheetData();
        uint index = 1;

        foreach (var (label, value) in summary)
        {
            var row = new Row { RowIndex = index++ };
            row.Append(Text(label, StyleHeader), Text(value));
            data.Append(row);
        }

        return new Worksheet(
            new Columns(
                new Column { Min = 1, Max = 1, Width = 24, CustomWidth = true },
                new Column { Min = 2, Max = 2, Width = 60, CustomWidth = true }),
            data);
    }

    private static Cell Text(string? value, uint style = 0)
    {
        var cell = new Cell
        {
            DataType = CellValues.InlineString,
            InlineString = new InlineString(new DocumentFormat.OpenXml.Spreadsheet.Text(Clean(value))
            {
                Space = SpaceProcessingModeValues.Preserve,
            }),
        };

        if (style != 0)
        {
            cell.StyleIndex = style;
        }

        return cell;
    }

    /// <summary>
    /// Evita inyección de fórmulas al abrir el archivo (=, +, -, @) y
    /// quita caracteres de control que invalidan el XML.
    /// </summary>
    internal static string Clean(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var text = new string(value.Where(c => !char.IsControl(c) || c is '\t' or '\n' or '\r').ToArray());

        return text.Length > 0 && text[0] is '=' or '+' or '-' or '@'
            ? "'" + text
            : text;
    }

    private static string SafeSheetName(string name)
    {
        var invalid = new[] { ':', '\\', '/', '?', '*', '[', ']' };
        var clean = new string((name ?? "Datos").Where(c => !invalid.Contains(c)).ToArray()).Trim();

        return clean.Length == 0 ? "Datos" : clean[..Math.Min(31, clean.Length)];
    }

    private static string ColumnName(int index)
    {
        var name = string.Empty;

        while (index > 0)
        {
            var remainder = (index - 1) % 26;
            name = (char)('A' + remainder) + name;
            index = (index - 1) / 26;
        }

        return name;
    }

    private static Stylesheet Stylesheet() =>
        new(
            new Fonts(
                new Font(),
                new Font(new Bold(), new Color { Rgb = "FFFFFFFF" })),
            new Fills(
                new Fill(new PatternFill { PatternType = PatternValues.None }),
                new Fill(new PatternFill { PatternType = PatternValues.Gray125 }),
                new Fill(new PatternFill(new ForegroundColor { Rgb = "FF1F3A5F" }) { PatternType = PatternValues.Solid })),
            new Borders(new Border()),
            new CellFormats(
                new CellFormat(),
                new CellFormat { FontId = 1, FillId = 2, ApplyFont = true, ApplyFill = true }));

    public static string FormatDate(string? value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
            ? date.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : value ?? string.Empty;
}
