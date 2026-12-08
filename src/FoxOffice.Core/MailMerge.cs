using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace FoxOffice.Core;

/// <summary>DOCX mail merge for plain-text template runs. Complex placeholder paragraphs are rejected rather than damaged.</summary>
public static partial class MailMerge
{
    public static IReadOnlyList<string> GenerateDocx(string templatePath, IReadOnlyList<IReadOnlyList<string>> rows, string outputDirectory, string fileNameColumn)
    {
        ArgumentNullException.ThrowIfNull(rows); if (new FileInfo(templatePath).Length > 16 * 1024 * 1024) throw new InvalidDataException("Mail-merge templates are limited to 16 MiB."); if (rows.Count is < 2 or > 1001) throw new ArgumentException("Mail merge requires a header and 1–1000 data rows."); int columns = rows[0].Count; if (columns is < 1 or > 256 || rows[0].Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("Invalid merge headers."); var headers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); for (int i = 0; i < columns; i++) { string header = rows[0][i].Trim(); if (header.Length > 128 || !headers.TryAdd(header, i)) throw new ArgumentException("Headers must be unique and at most 128 characters."); } if (!headers.TryGetValue(fileNameColumn, out int nameIndex)) throw new ArgumentException("File-name column was not found."); if (rows.Any(row => row.Count != columns || row.Any(cell => cell.Length > 1_000_000))) throw new ArgumentException("Every row must match the header width and cell limits.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var outputNames = new List<string>(); foreach (var row in rows.Skip(1)) { string name = SafeName(row[nameIndex]); if (!names.Add(name)) throw new ArgumentException("Duplicate output name: " + name); outputNames.Add(name); } string outputFull = Path.GetFullPath(outputDirectory); Directory.CreateDirectory(outputFull); foreach (string name in outputNames) if (File.Exists(Path.Combine(outputFull, name))) throw new IOException("Mail merge never overwrites an existing output: " + name);
        string stage = outputFull + ".tmp." + Guid.NewGuid().ToString("N"); Directory.CreateDirectory(stage); var generated = new List<string>();
        try
        {
            for (int r = 1; r < rows.Count; r++) { var fields = headers.ToDictionary(pair => pair.Key, pair => rows[r][pair.Value].Replace("\r", " ").Replace('\n', ' '), StringComparer.OrdinalIgnoreCase); string target = Path.Combine(stage, outputNames[r - 1]); File.Copy(templatePath, target); MergeDocument(target, fields); generated.Add(target); }
            foreach (string path in generated) { string final = Path.Combine(outputFull, Path.GetFileName(path)); File.Move(path, final, false); } return generated.Select(path => Path.Combine(outputFull, Path.GetFileName(path))).ToList();
        }
        finally { try { Directory.Delete(stage, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
    private static void MergeDocument(string path, IReadOnlyDictionary<string, string> fields)
    {
        using var document = WordprocessingDocument.Open(path, true); var main = document.MainDocumentPart ?? throw new InvalidDataException("DOCX template has no main part."); var roots = new List<OpenXmlElement> { main.Document }; roots.AddRange(main.HeaderParts.Select(part => part.Header)); roots.AddRange(main.FooterParts.Select(part => part.Footer)); var unknown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var paragraph in roots.SelectMany(root => root.Descendants<W.Paragraph>())) ReplaceParagraph(paragraph, fields, unknown); if (unknown.Count > 0) throw new ArgumentException("Unknown merge fields: " + string.Join(", ", unknown.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))); main.Document.Save(); foreach (var header in main.HeaderParts) header.Header.Save(); foreach (var footer in main.FooterParts) footer.Footer.Save();
    }
    private static void ReplaceParagraph(W.Paragraph paragraph, IReadOnlyDictionary<string, string> fields, HashSet<string> unknown)
    {
        var runs = paragraph.Elements<W.Run>().ToList(); if (runs.Count == 0 || runs.Any(run => run.Parent != paragraph)) return; string source = string.Concat(runs.Select(run => string.Concat(run.Descendants<W.Text>().Select(text => text.Text)))); var matches = PlaceholderRegex().Matches(source); if (matches.Count == 0) return;
        if (paragraph.ChildElements.Any(child => child is not W.ParagraphProperties && child is not W.Run && child is not W.ProofError && child is not W.BookmarkStart && child is not W.BookmarkEnd) || runs.Any(run => run.ChildElements.Any(child => child is not W.RunProperties && child is not W.Text))) throw new NotSupportedException("A merge placeholder is inside a complex paragraph; simplify that paragraph to plain text runs.");
        var offsets = new int[runs.Count + 1]; for (int i = 0; i < runs.Count; i++) offsets[i + 1] = offsets[i] + string.Concat(runs[i].Descendants<W.Text>().Select(text => text.Text)).Length; var segments = new List<(string Text, int Run)>(); int previous = 0;
        void Original(int start, int end) { while (start < end) { int run = RunAt(offsets, start); int finish = Math.Min(end, offsets[run + 1]); if (finish > start) segments.Add((source[start..finish], run)); start = finish; } }
        foreach (Match match in matches)
        {
            Original(previous, match.Index); string key = match.Groups[1].Value.Trim(); if (!fields.TryGetValue(key, out string? value)) { unknown.Add(key); value = match.Value; } if (value.Length > 0) segments.Add((value, RunAt(offsets, match.Index))); previous = match.Index + match.Length;
        }
        Original(previous, source.Length); foreach (var run in runs) run.Remove(); foreach (var segment in segments) { if (segment.Text.Length == 0) continue; var run = new W.Run(); if (runs[segment.Run].RunProperties is not null) run.RunProperties = (W.RunProperties)runs[segment.Run].RunProperties!.CloneNode(true); run.Append(new W.Text(segment.Text) { Space = SpaceProcessingModeValues.Preserve }); paragraph.Append(run); }
    }
    private static int RunAt(int[] offsets, int position) { int run = 0; while (run + 1 < offsets.Length - 1 && offsets[run + 1] <= position) run++; return run; }
    private static string SafeName(string value) { string name = string.Concat(value.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) || char.IsControl(c) || c is '/' or '\\' ? '_' : c)).Trim().TrimEnd('.'); if (name.Length == 0) name = "merge"; if (name is "." or ".." || Regex.IsMatch(name, "^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\\..*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))) name = "_" + name; if (Encoding.UTF8.GetByteCount(name) > 160) { string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..12]; var prefix = new StringBuilder(); int bytes = 0; foreach (var rune in name.EnumerateRunes()) { if (bytes + rune.Utf8SequenceLength > 120) break; prefix.Append(rune.ToString()); bytes += rune.Utf8SequenceLength; } name = prefix + "-" + hash; } return name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) ? name : name + ".docx"; }
    [GeneratedRegex("\\{\\{\\s*([^{}]{1,128}?)\\s*\\}\\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)] private static partial Regex PlaceholderRegex();
}
