using System.IO.Compression;
using System.Xml.Linq;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace FoxOffice.Core;

public sealed record PrivacyReport(string Format, string Creator, string LastModifiedBy, string Title, int CustomProperties, int Comments, string PdfMetadata);

/// <summary>Removes standard package/PDF metadata. It is not a redaction engine for visible content or arbitrary embedded data.</summary>
public static class PrivacyScrubber
{
    private const int MaxBytes = 128 * 1024 * 1024;
    public static PrivacyReport InspectOpenXml(string path) => InspectPackage(path);
    public static PrivacyReport InspectSpreadsheet(string path) => InspectPackage(path);
    public static PrivacyReport InspectPresentation(string path) => InspectPackage(path);
    public static PrivacyReport ScrubOpenXml(string input, string output) => ScrubPackageCopy(input, output, true);
    public static PrivacyReport ScrubSpreadsheet(string input, string output) => ScrubPackageCopy(input, output, false);
    public static PrivacyReport ScrubPresentation(string input, string output) => ScrubPackageCopy(input, output, false);
    public static PrivacyReport InspectPdf(string path)
    {
        Check(path); using var doc = OpenPdf(path, PdfDocumentOpenMode.Import); var info = doc.Info; string metadata = string.Join(" | ", new[] { info.Title, info.Author, info.Subject, info.Keywords, info.Creator }.Where(x => !string.IsNullOrEmpty(x))); return new PrivacyReport("PDF", info.Author ?? "", "", info.Title ?? "", 0, 0, metadata);
    }
    public static PrivacyReport ScrubPdf(string input, string output)
    {
        var before = InspectPdf(input); EditCopy(input, output, temp => { string cleaned = temp + ".clean"; try { using (var source = OpenPdf(temp, PdfDocumentOpenMode.Import)) using (var doc = new PdfDocument()) { foreach (var page in source.Pages) doc.AddPage(page); var info = doc.Info; info.Title = info.Author = info.Subject = info.Keywords = info.Creator = ""; doc.Save(cleaned); } File.Move(cleaned, temp, true); } finally { if (File.Exists(cleaned)) File.Delete(cleaned); } }); return before;
    }
    private static PrivacyReport InspectPackage(string path)
    {
        Check(path); using var zip = ZipFile.OpenRead(path); var core = ReadXml(zip.GetEntry("docProps/core.xml")); string Value(string name) => core?.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value ?? ""; var custom = ReadXml(zip.GetEntry("docProps/custom.xml")); var comments = ReadXml(zip.GetEntry("word/comments.xml")); return new PrivacyReport("OOXML", Value("creator"), Value("lastModifiedBy"), Value("title"), custom?.Root?.Elements().Count() ?? 0, comments?.Root?.Elements().Count(e => e.Name.LocalName == "comment") ?? 0, "");
    }
    private static PrivacyReport ScrubPackageCopy(string input, string output, bool word)
    {
        var before = InspectPackage(input); EditCopy(input, output, temp => ScrubPackage(temp, word)); return before;
    }
    private static void ScrubPackage(string path, bool word)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Update);
        UpdateXml(zip, "docProps/core.xml", xml => xml.Root?.RemoveNodes());
        UpdateXml(zip, "docProps/app.xml", xml => xml.Root?.Elements().Where(e => e.Name.LocalName is "Company" or "Manager" or "Template" or "HyperlinkBase" or "TotalTime").Remove());
        bool custom = zip.GetEntry("docProps/custom.xml") is not null;
        if (custom) { RemoveEntry(zip, "docProps/custom.xml"); UpdateXml(zip, "_rels/.rels", xml => xml.Root?.Elements().Where(e => ((string?)e.Attribute("Type"))?.EndsWith("/custom-properties", StringComparison.OrdinalIgnoreCase) == true || string.Equals((string?)e.Attribute("Target"), "docProps/custom.xml", StringComparison.OrdinalIgnoreCase)).Remove()); }
        string[] commentParts = ["word/comments.xml", "word/commentsExtended.xml", "word/commentsIds.xml", "word/commentsExtensible.xml", "word/people.xml", "word/person.xml"]; bool comments = word && commentParts.Any(part => zip.GetEntry(part) is not null);
        if (comments)
        {
            foreach (string part in commentParts) RemoveEntry(zip, part);
            foreach (string document in new[] { "word/document.xml", "word/footnotes.xml", "word/endnotes.xml" }) UpdateXml(zip, document, xml => xml.Descendants().Where(e => e.Name.LocalName is "commentRangeStart" or "commentRangeEnd" or "commentReference").Remove());
            UpdateXml(zip, "word/_rels/document.xml.rels", xml => xml.Root?.Elements().Where(e => { string target = (string?)e.Attribute("Target") ?? ""; string type = (string?)e.Attribute("Type") ?? ""; return IsCommentTarget(target, commentParts) || type.Contains("comments", StringComparison.OrdinalIgnoreCase) || type.EndsWith("/people", StringComparison.OrdinalIgnoreCase) || type.EndsWith("/person", StringComparison.OrdinalIgnoreCase); }).Remove());
        }
        UpdateXml(zip, "[Content_Types].xml", xml => xml.Root?.Elements().Where(e => { string part = (string?)e.Attribute("PartName") ?? ""; return custom && part.Equals("/docProps/custom.xml", StringComparison.OrdinalIgnoreCase) || comments && commentParts.Any(p => string.Equals("/" + p, part, StringComparison.OrdinalIgnoreCase)); }).Remove());
    }
    private static bool IsCommentTarget(string target, string[] commentParts) { if (string.IsNullOrWhiteSpace(target)) return false; try { string combined = target.StartsWith('/') ? target : "word/" + target; var uri = new Uri("http://package/" + combined.TrimStart('/'), UriKind.Absolute); string path = Uri.UnescapeDataString(uri.AbsolutePath).TrimStart('/'); return commentParts.Any(part => path.Equals(part, StringComparison.OrdinalIgnoreCase)); } catch (UriFormatException) { return false; } }
    private static XDocument? ReadXml(ZipArchiveEntry? entry) { if (entry is null) return null; using var stream = entry.Open(); using var memory = new MemoryStream(); var buffer = new byte[81920]; int read; long total = 0; while ((read = stream.Read(buffer, 0, buffer.Length)) > 0) { total += read; if (total > MaxBytes) throw new InvalidDataException("XML metadata exceeds the safety limit."); memory.Write(buffer, 0, read); } memory.Position = 0; return XDocument.Load(memory, LoadOptions.PreserveWhitespace); }
    private static void UpdateXml(ZipArchive zip, string name, Action<XDocument> update) { var entry = zip.GetEntry(name); if (entry is null) return; var xml = ReadXml(entry)!; update(xml); entry.Delete(); var replacement = zip.CreateEntry(name, CompressionLevel.Optimal); using var stream = replacement.Open(); xml.Save(stream, SaveOptions.DisableFormatting); }
    private static void RemoveEntry(ZipArchive zip, string name) => zip.GetEntry(name)?.Delete();
    private static void EditCopy(string input, string output, Action<string> edit) { string full = Path.GetFullPath(output); Directory.CreateDirectory(Path.GetDirectoryName(full)!); string temp = Path.Combine(Path.GetDirectoryName(full)!, "." + Guid.NewGuid().ToString("N") + ".tmp"); try { File.Copy(input, temp); edit(temp); File.Move(temp, full, false); } finally { if (File.Exists(temp)) File.Delete(temp); } }
    private static PdfDocument OpenPdf(string path, PdfDocumentOpenMode mode) { var doc = PdfReader.Open(path, mode); if (doc.PageCount > 4096) { doc.Dispose(); throw new InvalidDataException("PDF exceeds 4096 pages."); } return doc; }
    private static void Check(string path) { var file = new FileInfo(path); if (!file.Exists || file.Length > MaxBytes) throw new InvalidDataException("Document missing or exceeds 128 MiB."); }
}
