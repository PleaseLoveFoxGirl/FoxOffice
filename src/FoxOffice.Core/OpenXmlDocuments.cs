using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using S = DocumentFormat.OpenXml.Spreadsheet;

namespace FoxOffice.Core;

public static class OpenXmlDocuments
{
    public static string ReadWord(string path)
    {
        using var document = WordprocessingDocument.Open(path, false); var body = document.MainDocumentPart?.Document?.Body ?? throw new InvalidDataException("DOCX 缺少正文。");
        return string.Join(Environment.NewLine, body.Descendants<Paragraph>().Select(p => p.InnerText));
    }
    public static void WriteWord(string path, string text)
    {
        string temporary = path + ".tmp." + Guid.NewGuid().ToString("N"); try { using (var document = WordprocessingDocument.Create(temporary, WordprocessingDocumentType.Document)) { var main = document.AddMainDocumentPart(); main.Document = new Document(new Body(text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(line => new Paragraph(new Run(new Text(line) { Space = SpaceProcessingModeValues.Preserve }))))); main.Document.Save(); } Commit(temporary, path); } finally { TryDelete(temporary); }
    }
    public static List<List<string>> ReadSheet(string path)
    {
        using var document = SpreadsheetDocument.Open(path, false); var workbook = document.WorkbookPart ?? throw new InvalidDataException("XLSX 缺少工作簿。"); var first = workbook.Workbook.Sheets?.Elements<S.Sheet>().FirstOrDefault() ?? throw new InvalidDataException("XLSX 没有工作表。"); var sheet = (WorksheetPart)workbook.GetPartById(first.Id?.Value ?? throw new InvalidDataException("工作表 ID 无效。")); var strings = workbook.SharedStringTablePart?.SharedStringTable;
        var result = new List<List<string>>(); foreach (var row in sheet.Worksheet.Descendants<S.Row>()) { var values = new List<string>(); foreach (var cell in row.Elements<S.Cell>()) { int column = ColumnIndex(cell.CellReference?.Value); while (values.Count < column) values.Add(""); string? raw = cell.CellValue?.Text; string value = cell.DataType?.Value == S.CellValues.SharedString && uint.TryParse(raw, out uint index) && strings is not null && index < strings.Count() ? strings.ElementAt((int)index).InnerText : cell.DataType?.Value == S.CellValues.InlineString ? cell.InlineString?.Text?.Text ?? "" : raw ?? ""; values.Add(value); } result.Add(values); } return result;
    }
    public static void WriteSheet(string path, IEnumerable<IReadOnlyList<string>> rows)
    {
        string temporary = path + ".tmp." + Guid.NewGuid().ToString("N"); try { using (var document = SpreadsheetDocument.Create(temporary, SpreadsheetDocumentType.Workbook)) { var workbook = document.AddWorkbookPart(); workbook.Workbook = new S.Workbook(); var worksheet = workbook.AddNewPart<WorksheetPart>(); var data = new S.SheetData(); worksheet.Worksheet = new S.Worksheet(data); uint rowIndex = 1; foreach (var values in rows) { var row = new S.Row { RowIndex = rowIndex }; for (int i = 0; i < values.Count; i++) row.Append(new S.Cell { CellReference = ColumnName(i + 1) + rowIndex, DataType = S.CellValues.InlineString, InlineString = new S.InlineString(new S.Text(values[i]) { Space = SpaceProcessingModeValues.Preserve }) }); data.Append(row); rowIndex++; } worksheet.Worksheet.Save(); var sheets = workbook.Workbook.AppendChild(new S.Sheets()); sheets.Append(new S.Sheet { Id = workbook.GetIdOfPart(worksheet), SheetId = 1, Name = "Sheet1" }); workbook.Workbook.Save(); } Commit(temporary, path); } finally { TryDelete(temporary); }
    }
    private static int ColumnIndex(string? reference)
    {
        if (string.IsNullOrEmpty(reference)) throw new InvalidDataException("单元格缺少坐标。"); int column = 0, i = 0; while (i < reference.Length && reference[i] is >= 'A' and <= 'Z') { column = checked(column * 26 + reference[i] - 'A' + 1); i++; } if (column == 0 || i == 0 || i == reference.Length || reference[i] is < '1' or > '9') throw new InvalidDataException("单元格坐标无效。"); return column - 1;
    }
    private static string ColumnName(int column) { string name = ""; while (column > 0) { column--; name = (char)('A' + column % 26) + name; column /= 26; } return name; }
    private static void Commit(string temporary, string path) { if (File.Exists(path)) { string backup = path + ".bak"; File.Copy(path, backup, true); File.Move(temporary, path, true); } else File.Move(temporary, path); }
    private static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
