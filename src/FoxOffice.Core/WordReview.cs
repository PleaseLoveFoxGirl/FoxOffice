using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace FoxOffice.Core;

public sealed record WordComment(string Id, string Author, DateTimeOffset? Date, string Text);

/// <summary>Run-level Word comments and revisions. Complex anchors and move revisions are rejected rather than rewritten destructively.</summary>
public static class WordReview
{
    private const int MaxDocumentBytes = 64 * 1024 * 1024;
    public static IReadOnlyList<WordComment> ListComments(string path)
    {
        Check(path); using var doc = WordprocessingDocument.Open(path, false); var comments = doc.MainDocumentPart?.WordprocessingCommentsPart?.Comments;
        if (comments is null) return [];
        return comments.Elements<W.Comment>().Select(c => new WordComment(c.Id?.Value ?? "", c.Author?.Value ?? "", c.Date?.Value, c.InnerText)).ToArray();
    }
    public static void AddComment(string input, string output, string anchor, string author, string comment, int occurrence = 1)
    {
        Check(input); if (string.IsNullOrEmpty(anchor) || anchor.Length > 4096 || occurrence < 1) throw new ArgumentException("Anchor and positive occurrence are required."); if (string.IsNullOrWhiteSpace(author) || author.Length > 128 || comment.Length > 65536) throw new ArgumentException("Author/comment limits exceeded.");
        EditCopy(input, output, path => AddCommentToCopy(path, anchor, author, comment, occurrence));
    }
    public static (int Insertions, int Deletions) ResolveRevisions(string input, string output, bool accept)
    {
        Check(input); (int, int) result = (0, 0); EditCopy(input, output, path => result = ResolveCopy(path, accept)); return result;
    }
    private static void AddCommentToCopy(string output, string anchor, string author, string comment, int occurrence)
    {
        using var doc = WordprocessingDocument.Open(output, true); var main = doc.MainDocumentPart ?? throw new InvalidDataException("Missing document part."); main.Document ??= new Document(new Body());
        var commentsPart = main.WordprocessingCommentsPart ?? main.AddNewPart<WordprocessingCommentsPart>(); commentsPart.Comments ??= new W.Comments();
        var used = new HashSet<string>(commentsPart.Comments.Elements<W.Comment>().Select(c => c.Id?.Value ?? ""), StringComparer.Ordinal); int id = 1; while (used.Contains(id.ToString(CultureInfo.InvariantCulture))) { if (id == int.MaxValue) throw new InvalidDataException("Comment ID space exhausted."); id++; }
        int seen = 0; Paragraph? selected = null; int start = -1; string? source = null;
        foreach (var p in main.Document.Descendants<Paragraph>()) { var text = PlainText(p); if (text is null) continue; int at = 0; while ((at = text.IndexOf(anchor, at, StringComparison.Ordinal)) >= 0) { seen++; if (seen == occurrence) { selected = p; source = text; start = at; break; } at += anchor.Length; } if (selected is not null) break; }
        if (selected is null || source is null || start < 0) throw new InvalidDataException("Anchor occurrence not found in a supported plain-text paragraph.");
        var runs = selected.Elements<W.Run>().Where(r => r.ChildElements.All(c => c is RunProperties or W.Text)).ToList(); var offsets = new int[runs.Count + 1]; for (int i = 0; i < runs.Count; i++) offsets[i + 1] = offsets[i] + runs[i].InnerText.Length;
        var segments = new List<(string Text, int Run)>(); void Original(int a, int b) { while (a < b) { int r = RunAt(offsets, a); int end = Math.Min(b, offsets[r + 1]); if (end > a) segments.Add((source[a..end], r)); a = end; } }
        Original(0, start); int firstAnchor = segments.Count; Original(start, start + anchor.Length); int lastAnchor = segments.Count - 1; Original(start + anchor.Length, offsets[^1]);
        var newRuns = segments.Select(s => MakeRun(runs[s.Run], s.Text)).ToArray(); var insertionPoint = runs[0]; foreach (var run in newRuns) selected.InsertBefore(run, insertionPoint); foreach (var run in runs) run.Remove();
        selected.InsertBefore(new W.CommentRangeStart { Id = id.ToString(CultureInfo.InvariantCulture) }, newRuns[firstAnchor]); var end = new W.CommentRangeEnd { Id = id.ToString(CultureInfo.InvariantCulture) }; selected.InsertAfter(end, newRuns[lastAnchor]); selected.InsertAfter(new W.Run(new RunProperties(new RunStyle { Val = "CommentReference" }), new W.CommentReference { Id = id.ToString(CultureInfo.InvariantCulture) }), end);
        commentsPart.Comments.Append(new W.Comment(new Paragraph(new W.Run(new W.Text(comment)))) { Id = id.ToString(CultureInfo.InvariantCulture), Author = author, Date = DateTime.UtcNow }); main.Document.Save(); commentsPart.Comments.Save();
    }
    private static (int Insertions, int Deletions) ResolveCopy(string path, bool accept)
    {
        using var doc = WordprocessingDocument.Open(path, true); var root = doc.MainDocumentPart?.Document ?? throw new InvalidDataException("Missing document.");
        if (root.Descendants().Any(e => e.LocalName is "moveFrom" or "moveTo")) throw new NotSupportedException("Move revisions require manual review in Word.");
        var insertions = root.Descendants<W.InsertedRun>().ToArray(); var deletions = root.Descendants<W.DeletedRun>().ToArray();
        foreach (var revision in insertions) { if (accept) Unwrap(revision); else revision.Remove(); }
        foreach (var revision in deletions) { if (accept) revision.Remove(); else { foreach (var text in revision.Descendants<W.DeletedText>().ToArray()) { var restored = new W.Text(text.Text) { Space = text.Space }; text.InsertBeforeSelf(restored); text.Remove(); } Unwrap(revision); } }
        root.Save(); return (insertions.Length, deletions.Length);
    }
    private static void EditCopy(string input, string output, Action<string> edit)
    {
        string full = Path.GetFullPath(output); Directory.CreateDirectory(Path.GetDirectoryName(full)!); string temp = Path.Combine(Path.GetDirectoryName(full)!, "." + Guid.NewGuid().ToString("N") + ".tmp");
        try { File.Copy(input, temp, false); edit(temp); File.Move(temp, full, false); } finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    private static void Unwrap(OpenXmlElement element) { var parent = element.Parent ?? throw new InvalidDataException("Detached revision."); foreach (var child in element.ChildElements.ToArray()) { child.Remove(); parent.InsertBefore(child, element); } element.Remove(); }
    private static string? PlainText(Paragraph p) { if (p.ChildElements.Any(c => c is W.Hyperlink or W.SimpleField or W.CommentRangeStart or W.CommentRangeEnd or W.InsertedRun or W.DeletedRun)) return null; foreach (var run in p.Elements<W.Run>()) if (run.ChildElements.Any(c => c is not RunProperties and not W.Text)) return null; return string.Concat(p.Elements<W.Run>().Select(r => r.InnerText)); }
    private static int RunAt(int[] offsets, int position) { int run = 0; while (run + 1 < offsets.Length - 1 && offsets[run + 1] <= position) run++; return run; }
    private static W.Run MakeRun(W.Run original, string text) { var run = new W.Run(); if (original.RunProperties is not null) run.Append(original.RunProperties.CloneNode(true)); run.Append(new W.Text(text) { Space = SpaceProcessingModeValues.Preserve }); return run; }
    private static void Check(string path) { var file = new FileInfo(path); if (!file.Exists || file.Length > MaxDocumentBytes) throw new InvalidDataException("DOCX missing or exceeds 64 MiB."); }
}
