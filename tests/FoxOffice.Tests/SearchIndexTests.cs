using FoxOffice.Core;
using Xunit;

namespace FoxOffice.Tests;

public sealed class SearchIndexTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "foxsearch-" + Guid.NewGuid().ToString("N")); public SearchIndexTests() => Directory.CreateDirectory(directory);
    [Fact]
    public void OfficeFilesAreIndexedAndAllTermsMustMatch()
    {
        File.WriteAllText(Path.Combine(directory, "note.txt"), "Alpha beta gamma"); OpenXmlDocuments.WriteWord(Path.Combine(directory, "word.docx"), "Confidential fox project"); var index = SearchIndex.Build(directory); Assert.Equal(2, index.Documents.Count); Assert.Single(index.Search("fox confidential")); Assert.Empty(index.Search("fox missing")); Assert.Contains("fox", index.Search("fox")[0].Snippet, StringComparison.OrdinalIgnoreCase);
        string file = Path.Combine(directory, "index.foxindex"); index.Save(file); var loaded = SearchIndex.Load(file); Assert.Single(loaded.Search("alpha beta"));
    }
    [Fact]
    public void SymlinkDirectoriesAreNotFollowed()
    {
        string root = Path.Combine(directory, "root"), outside = Path.Combine(directory, "outside"); Directory.CreateDirectory(root); Directory.CreateDirectory(outside); File.WriteAllText(Path.Combine(outside, "secret.txt"), "outside"); try { Directory.CreateSymbolicLink(Path.Combine(root, "link"), outside); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return; } var index = SearchIndex.Build(root); Assert.Empty(index.Documents);
    }
    public void Dispose() { try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
