using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FoxOffice.Core;

public sealed record IndexedDocument(string Path, long Length, DateTimeOffset ModifiedUtc, string Sha256, string Text);
public sealed record SearchHit(string Path, string Snippet, string Sha256);

/// <summary>Portable local full-text index. No background watcher, cloud upload or external database.</summary>
public sealed class SearchIndex
{
    private static readonly JsonSerializerOptions JsonOptions = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, WriteIndented = false };
    private static readonly HashSet<string> Supported = new(StringComparer.OrdinalIgnoreCase) { ".txt", ".md", ".json", ".xml", ".html", ".csv", ".log", ".docx", ".xlsx", ".pptx", ".fodeck", ".pdf" };
    public string Root { get; init; } = "";
    public List<IndexedDocument> Documents { get; init; } = [];
    public static SearchIndex Build(string root, int maximumFiles = 10000)
    {
        string full = Path.GetFullPath(root); if (!Directory.Exists(full)) throw new DirectoryNotFoundException(full); if (maximumFiles is < 1 or > 100000) throw new ArgumentOutOfRangeException(nameof(maximumFiles)); var result = new SearchIndex { Root = full }; long totalText = 0;
        foreach (string path in EnumerateFiles(full))
        {
            if (!Supported.Contains(Path.GetExtension(path))) continue; var info = new FileInfo(path); if (info.Length > 16 * 1024 * 1024) continue; long originalLength = info.Length; DateTimeOffset originalModified = info.LastWriteTimeUtc; string text;
            try { text = ExtractText(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException or JsonException) { continue; }
            if (text.Length > 2 * 1024 * 1024) text = text[..(2 * 1024 * 1024)]; totalText += text.Length; if (totalText > 128 * 1024 * 1024) throw new InvalidDataException("Index text exceeds 128 MiB."); string hash; using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan)) hash = Convert.ToHexString(SHA256.HashData(stream)); info.Refresh(); if (!info.Exists || info.Length != originalLength || info.LastWriteTimeUtc != originalModified) continue; result.Documents.Add(new IndexedDocument(Path.GetRelativePath(full, path).Replace(Path.DirectorySeparatorChar, '/'), originalLength, originalModified, hash, text)); if (result.Documents.Count > maximumFiles) throw new InvalidDataException("Index exceeds the configured file limit.");
        }
        return result;
    }
    public void Save(string path) { Validate(); AtomicFiles.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions)); }
    public static SearchIndex Load(string path)
    {
        var index = JsonSerializer.Deserialize<SearchIndex>(AtomicFiles.ReadAllText(path, 512 * 1024 * 1024), JsonOptions) ?? throw new InvalidDataException("Missing index."); index.Validate(); return index;
    }
    public IReadOnlyList<SearchHit> Search(string query, int maximumResults = 100)
    {
        if (string.IsNullOrWhiteSpace(query)) return []; if (query.Length > 512) throw new ArgumentException("Query is too long."); if (maximumResults is < 1 or > 10000) throw new ArgumentOutOfRangeException(nameof(maximumResults)); string[] terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries); if (terms.Length > 16) throw new ArgumentException("At most 16 search terms are supported."); var hits = new List<SearchHit>();
        foreach (var document in Documents)
        {
            int first = -1; bool matched = true; foreach (string term in terms) { int at = document.Text.IndexOf(term, StringComparison.OrdinalIgnoreCase); if (at < 0) { matched = false; break; } if (first < 0) first = at; }
            if (!matched) continue; int start = Math.Max(0, first - 80), length = Math.Min(document.Text.Length - start, 320); string snippet = document.Text.Substring(start, length).Replace('\r', ' ').Replace('\n', ' '); hits.Add(new SearchHit(document.Path, snippet, document.Sha256)); if (hits.Count >= maximumResults) break;
        }
        return hits;
    }
    public static string ExtractText(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".docx" => OpenXmlDocuments.ReadWord(path), ".xlsx" => string.Join('\n', OpenXmlDocuments.ReadSheet(path).Select(row => string.Join('\t', row))), ".pptx" => DeckText(OpenXmlDocuments.ReadPresentation(path)), ".fodeck" => DeckText(PresentationDeck.Load(AtomicFiles.ReadAllText(path))), ".pdf" => PdfStudio.ExtractText(path), _ => AtomicFiles.ReadAllText(path, 16 * 1024 * 1024)
    };
    private static string DeckText(PresentationDeck deck) => string.Join('\n', deck.Slides.Select(slide => slide.Title + "\n" + slide.Body));
    private static IEnumerable<string> EnumerateFiles(string root)
    {
        var pending = new Stack<string>(); pending.Push(root);
        while (pending.Count > 0)
        {
            string directory = pending.Pop(); IEnumerable<string> directories, files; try { directories = Directory.EnumerateDirectories(directory); files = Directory.EnumerateFiles(directory); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            foreach (string child in directories) { string name = Path.GetFileName(child); if (name is ".git" or "bin" or "obj" or "node_modules") continue; DirectoryInfo info; try { info = new DirectoryInfo(child); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; } if ((info.Attributes & FileAttributes.ReparsePoint) == 0) pending.Push(child); }
            foreach (string file in files) { FileInfo info; try { info = new FileInfo(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; } if ((info.Attributes & FileAttributes.ReparsePoint) == 0) yield return file; }
        }
    }
    private void Validate()
    {
        if (string.IsNullOrWhiteSpace(Root) || !Path.IsPathFullyQualified(Root) || Documents is null || Documents.Count > 100000) throw new InvalidDataException("Invalid search index."); var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var document in Documents) { if (string.IsNullOrWhiteSpace(document.Path) || Path.IsPathRooted(document.Path) || document.Path.Replace('\\', '/').Split('/').Contains("..") || !paths.Add(document.Path) || document.Length < 0 || document.Sha256.Length != 64 || document.Text is null || document.Text.Length > 2 * 1024 * 1024) throw new InvalidDataException("Invalid indexed document."); }
    }
}
