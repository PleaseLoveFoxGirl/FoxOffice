using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using S = DocumentFormat.OpenXml.Spreadsheet;
using P = DocumentFormat.OpenXml.Presentation;
using A = DocumentFormat.OpenXml.Drawing;

namespace FoxOffice.Core;

public static class OpenXmlDocuments
{
    public static string ReadWord(string path)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is ".doc" or ".dot") return LegacyOfficeConverter.ReadLegacyWord(path);
        if (extension is not (".docx" or ".dotx")) throw new NotSupportedException("Word reading supports DOC/DOT through LibreOffice and native DOCX/DOTX.");
        using var document = WordprocessingDocument.Open(path, false); var body = document.MainDocumentPart?.Document?.Body ?? throw new InvalidDataException("DOCX/DOTX 缺少正文。");
        return string.Join(Environment.NewLine, body.Descendants<Paragraph>().Select(p => p.InnerText));
    }
    public static void WriteWord(string path, string text, bool overwrite = true, string? fontFamily = null)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is ".doc" or ".dot") { LegacyOfficeConverter.WriteLegacyWord(path, text, fontFamily, overwrite); return; }
        if (extension is not (".docx" or ".dotx")) throw new NotSupportedException("Word output must be DOC, DOT, DOCX or DOTX.");
        ValidateFontFamily(ref fontFamily);
        string temporary = path + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            using (var document = WordprocessingDocument.Create(temporary, extension == ".dotx" ? WordprocessingDocumentType.Template : WordprocessingDocumentType.Document))
            {
                var main = document.AddMainDocumentPart();
                main.Document = new Document(new Body(text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(line => new Paragraph(CreateWordRun(line, fontFamily)))));
                main.Document.Save();
            }
            Commit(temporary, path, overwrite);
        }
        finally { TryDelete(temporary); }
    }
    public static List<List<string>> ReadSheet(string path)
    {
        using var document = SpreadsheetDocument.Open(path, false); var workbook = document.WorkbookPart ?? throw new InvalidDataException("XLSX 缺少工作簿。"); var first = workbook.Workbook.Sheets?.Elements<S.Sheet>().FirstOrDefault() ?? throw new InvalidDataException("XLSX 没有工作表。"); var sheet = (WorksheetPart)workbook.GetPartById(first.Id?.Value ?? throw new InvalidDataException("工作表 ID 无效。")); var strings = workbook.SharedStringTablePart?.SharedStringTable;
        var result = new List<List<string>>(); foreach (var row in sheet.Worksheet.Descendants<S.Row>()) { var values = new List<string>(); foreach (var cell in row.Elements<S.Cell>()) { int column = ColumnIndex(cell.CellReference?.Value); while (values.Count < column) values.Add(""); string? raw = cell.CellValue?.Text; string value = cell.CellFormula is { } formula && !string.IsNullOrWhiteSpace(formula.Text) ? "=" + formula.Text : cell.DataType?.Value == S.CellValues.SharedString && uint.TryParse(raw, out uint index) && strings is not null && index < strings.Count() ? strings.ElementAt((int)index).InnerText : cell.DataType?.Value == S.CellValues.InlineString ? cell.InlineString?.Text?.Text ?? "" : raw ?? ""; values.Add(value); } result.Add(values); } return result;
    }
    public static void WriteSheet(string path, IEnumerable<IReadOnlyList<string>> rows, bool overwrite = true)
    {
        string temporary = path + ".tmp." + Guid.NewGuid().ToString("N"); try { using (var document = SpreadsheetDocument.Create(temporary, SpreadsheetDocumentType.Workbook)) { var workbook = document.AddWorkbookPart(); workbook.Workbook = new S.Workbook(); var worksheet = workbook.AddNewPart<WorksheetPart>(); var data = new S.SheetData(); worksheet.Worksheet = new S.Worksheet(data); uint rowIndex = 1; foreach (var values in rows) { var row = new S.Row { RowIndex = rowIndex }; for (int i = 0; i < values.Count; i++) { string value = values[i] ?? ""; var cell = new S.Cell { CellReference = ColumnName(i + 1) + rowIndex }; if (value.Length > 1 && value[0] == '=' && !value.StartsWith("==", StringComparison.Ordinal)) cell.CellFormula = new S.CellFormula(value[1..]); else { cell.DataType = S.CellValues.InlineString; cell.InlineString = new S.InlineString(new S.Text(value) { Space = SpaceProcessingModeValues.Preserve }); } row.Append(cell); } data.Append(row); rowIndex++; } worksheet.Worksheet.Save(); var sheets = workbook.Workbook.AppendChild(new S.Sheets()); sheets.Append(new S.Sheet { Id = workbook.GetIdOfPart(worksheet), SheetId = 1, Name = "Sheet1" }); workbook.Workbook.CalculationProperties = new S.CalculationProperties { CalculationMode = S.CalculateModeValues.Auto, FullCalculationOnLoad = true, ForceFullCalculation = true }; workbook.Workbook.Save(); } Commit(temporary, path, overwrite); } finally { TryDelete(temporary); }
    }
    public static PresentationDeck ReadPresentation(string path)
    {
        using var document = PresentationDocument.Open(path, false); var part = document.PresentationPart ?? throw new InvalidDataException("PPTX 缺少演示部件。"); var deck = new PresentationDeck(); deck.Slides.Clear();
        foreach (var slideId in part.Presentation.SlideIdList?.Elements<P.SlideId>() ?? Enumerable.Empty<P.SlideId>())
        {
            if (part.GetPartById(slideId.RelationshipId?.Value ?? throw new InvalidDataException("幻灯片关系无效。")) is not SlidePart slidePart) throw new InvalidDataException("幻灯片部件无效。");
            var texts = slidePart.Slide.Descendants<P.Shape>().Select(shape => shape.TextBody is null ? shape.InnerText : string.Join(Environment.NewLine, shape.TextBody.Elements<A.Paragraph>().Select(paragraph => paragraph.InnerText))).Where(text => !string.IsNullOrWhiteSpace(text)).ToList(); deck.Slides.Add(new Slide { Title = texts.FirstOrDefault() ?? $"幻灯片 {deck.Slides.Count + 1}", Body = string.Join(Environment.NewLine, texts.Skip(1)) });
        }
        if (deck.Slides.Count == 0) deck.Slides.Add(new Slide()); return deck;
    }
    public static void WritePresentation(string path, PresentationDeck deck, bool overwrite = true, string? fontFamily = null)
    {
        ArgumentNullException.ThrowIfNull(deck); if (deck.Slides.Count is 0 or > 4096) throw new ArgumentException("PPTX must contain 1–4096 slides."); ValidateFontFamily(ref fontFamily); string temporary = path + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            using (var document = PresentationDocument.Create(temporary, PresentationDocumentType.Presentation))
            {
                var presentation = document.AddPresentationPart(); presentation.Presentation = new P.Presentation(); var master = presentation.AddNewPart<SlideMasterPart>(); var layout = master.AddNewPart<SlideLayoutPart>();
                layout.SlideLayout = new P.SlideLayout(new P.CommonSlideData(EmptyTree()), new P.ColorMapOverride(new A.MasterColorMapping())) { Type = P.SlideLayoutValues.Object, Preserve = true };
                master.SlideMaster = new P.SlideMaster(new P.CommonSlideData(EmptyTree()), new P.ColorMap { Background1 = A.ColorSchemeIndexValues.Light1, Text1 = A.ColorSchemeIndexValues.Dark1, Background2 = A.ColorSchemeIndexValues.Light2, Text2 = A.ColorSchemeIndexValues.Dark2, Accent1 = A.ColorSchemeIndexValues.Accent1, Accent2 = A.ColorSchemeIndexValues.Accent2, Accent3 = A.ColorSchemeIndexValues.Accent3, Accent4 = A.ColorSchemeIndexValues.Accent4, Accent5 = A.ColorSchemeIndexValues.Accent5, Accent6 = A.ColorSchemeIndexValues.Accent6, Hyperlink = A.ColorSchemeIndexValues.Hyperlink, FollowedHyperlink = A.ColorSchemeIndexValues.FollowedHyperlink }, new P.SlideLayoutIdList(new P.SlideLayoutId { Id = 1, RelationshipId = master.GetIdOfPart(layout) }), new P.TextStyles(new P.TitleStyle(new A.Level1ParagraphProperties(new A.DefaultRunProperties { FontSize = 3200 })), new P.BodyStyle(new A.Level1ParagraphProperties(new A.DefaultRunProperties { FontSize = 1800 })), new P.OtherStyle(new A.DefaultParagraphProperties())));
                var masterIds = presentation.Presentation.AppendChild(new P.SlideMasterIdList()); masterIds.Append(new P.SlideMasterId { Id = 2147483648U, RelationshipId = presentation.GetIdOfPart(master) }); var slideIds = presentation.Presentation.AppendChild(new P.SlideIdList()); uint id = 256;
                foreach (var item in deck.Slides)
                {
                    var slidePart = presentation.AddNewPart<SlidePart>(); slidePart.AddPart(layout); var tree = EmptyTree(); uint shapeId = 2; tree.Append(TextShape(shapeId++, item.Title, 685800, 457200, 10858500, 914400, 3200, true, fontFamily)); tree.Append(TextShape(shapeId++, item.Body, 685800, 1828800, 10858500, 4114800, 1800, false, fontFamily)); slidePart.Slide = new P.Slide(new P.CommonSlideData(tree), new P.ColorMapOverride(new A.MasterColorMapping())); slidePart.Slide.Save(); slideIds.Append(new P.SlideId { Id = id++, RelationshipId = presentation.GetIdOfPart(slidePart) });
                }
                presentation.Presentation.Append(new P.SlideSize { Cx = 12192000, Cy = 6858000, Type = P.SlideSizeValues.Screen16x9 }, new P.NotesSize { Cx = 6858000, Cy = 9144000 }); presentation.Presentation.Save();
            }
            Commit(temporary, path, overwrite);
        }
        finally { TryDelete(temporary); }
    }
    private static P.ShapeTree EmptyTree() => new(new P.NonVisualGroupShapeProperties(new P.NonVisualDrawingProperties { Id = 1, Name = "" }, new P.NonVisualGroupShapeDrawingProperties(), new P.ApplicationNonVisualDrawingProperties()), new P.GroupShapeProperties(new A.TransformGroup(new A.Offset { X = 0, Y = 0 }, new A.Extents { Cx = 0, Cy = 0 }, new A.ChildOffset { X = 0, Y = 0 }, new A.ChildExtents { Cx = 0, Cy = 0 })));
    private static P.Shape TextShape(uint id, string text, long x, long y, long cx, long cy, int fontSize, bool title, string? fontFamily)
    {
        var body = new P.TextBody(new A.BodyProperties { Wrap = A.TextWrappingValues.Square }, new A.ListStyle()); string normalized = (text ?? "").Replace("\r\n", "\n", StringComparison.Ordinal);
        foreach (string line in normalized.Split('\n'))
        {
            var properties = new A.RunProperties { Language = "zh-CN", FontSize = fontSize, Bold = title, Dirty = false };
            if (fontFamily is not null) properties.Append(new A.LatinFont { Typeface = fontFamily }, new A.EastAsianFont { Typeface = fontFamily });
            body.Append(new A.Paragraph(new A.Run(properties, new A.Text(line)), new A.EndParagraphRunProperties { Language = "zh-CN", FontSize = fontSize }));
        }
        return new P.Shape(new P.NonVisualShapeProperties(new P.NonVisualDrawingProperties { Id = id, Name = title ? "Title" : "Body" }, new P.NonVisualShapeDrawingProperties(new A.ShapeLocks { NoGrouping = true }), new P.ApplicationNonVisualDrawingProperties()), new P.ShapeProperties(new A.Transform2D(new A.Offset { X = x, Y = y }, new A.Extents { Cx = cx, Cy = cy }), new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle }, new A.NoFill()), body);
    }
    private static Run CreateWordRun(string line, string? fontFamily)
    {
        var run = new Run(new Text(line) { Space = SpaceProcessingModeValues.Preserve });
        if (fontFamily is not null) run.RunProperties = new RunProperties(new RunFonts { Ascii = fontFamily, HighAnsi = fontFamily, EastAsia = fontFamily, ComplexScript = fontFamily });
        return run;
    }
    private static void ValidateFontFamily(ref string? fontFamily)
    {
        fontFamily = string.IsNullOrWhiteSpace(fontFamily) ? null : fontFamily.Trim();
        if (fontFamily is { Length: > 256 } || fontFamily?.Any(char.IsControl) == true) throw new ArgumentException("Invalid font family name.");
    }
    private static int ColumnIndex(string? reference)
    {
        if (string.IsNullOrEmpty(reference)) throw new InvalidDataException("单元格缺少坐标。"); int column = 0, i = 0; while (i < reference.Length && reference[i] is >= 'A' and <= 'Z') { column = checked(column * 26 + reference[i] - 'A' + 1); i++; } if (column == 0 || i == 0 || i == reference.Length || reference[i] is < '1' or > '9') throw new InvalidDataException("单元格坐标无效。"); return column - 1;
    }
    private static string ColumnName(int column) { string name = ""; while (column > 0) { column--; name = (char)('A' + column % 26) + name; column /= 26; } return name; }
    private static void Commit(string temporary, string path, bool overwrite) { if (File.Exists(path)) { if (!overwrite) throw new IOException("Output already exists."); string backup = path + ".bak"; File.Copy(path, backup, true); File.Move(temporary, path, true); } else File.Move(temporary, path, false); }
    private static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
