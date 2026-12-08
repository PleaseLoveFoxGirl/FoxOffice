using FoxOffice.Core;
using Xunit;

namespace FoxOffice.Tests;

public sealed class CoreTests
{
    [Fact]
    public void CsvRoundTripIncludesQuotesUnicodeAndMultiline()
    {
        List<List<string>> rows = [["名称", "说明", "值"], ["狐, 一号", "第一行\n第二行", "\"安全\""]];
        string encoded = Csv.Serialize(rows); var decoded = Csv.Parse(encoded); Assert.Equal(rows, decoded);
    }
    [Theory]
    [InlineData("\"unterminated")]
    [InlineData("\"closed\"junk")]
    [InlineData("a\"b")]
    public void CsvRejectsMalformedQuotes(string value) => Assert.Throws<FormatException>(() => Csv.Parse(value));
    [Fact]
    public void AtomicWriteCreatesBackupAndNeverLeavesTemporaryFile()
    {
        string dir = Directory.CreateTempSubdirectory("foxoffice-test-").FullName; try { string path = Path.Combine(dir, "document.txt"); AtomicFiles.WriteAllText(path, "first"); AtomicFiles.WriteAllText(path, "second"); Assert.Equal("second", File.ReadAllText(path)); Assert.Equal("first", File.ReadAllText(path + ".bak")); Assert.Empty(Directory.GetFiles(dir, "*.tmp.*")); } finally { Directory.Delete(dir, true); }
    }
    [Fact]
    public void PresentationRoundTripAndSizeValidation()
    {
        var deck = new PresentationDeck(); deck.Slides[0].Title = "发布计划"; deck.Slides[0].Body = "加密与审计"; var copy = PresentationDeck.Load(deck.Serialize()); Assert.Equal(deck.Slides[0].Title, copy.Slides[0].Title); copy.Version = 99; Assert.Throws<FormatException>(() => PresentationDeck.Load(copy.Serialize()));
    }
    [Fact]
    public void WordAndExcelRoundTrip()
    {
        string dir = Directory.CreateTempSubdirectory("foxoffice-ooxml-").FullName; try { string word = Path.Combine(dir, "test.docx"), sheet = Path.Combine(dir, "test.xlsx"); OpenXmlDocuments.WriteWord(word, "标题\n含  Unicode 与  空格"); Assert.Equal("标题" + Environment.NewLine + "含  Unicode 与  空格", OpenXmlDocuments.ReadWord(word)); List<IReadOnlyList<string>> rows = [["A", "B"], ["逗号, 值", "多行\n文本"]]; OpenXmlDocuments.WriteSheet(sheet, rows); Assert.Equal(rows.Select(r => r.ToList()).ToList(), OpenXmlDocuments.ReadSheet(sheet)); } finally { Directory.Delete(dir, true); }
    }
    [Fact]
    public void SigningHashMetadataAndDiffWork()
    {
        string dir = Directory.CreateTempSubdirectory("foxoffice-security-").FullName; try { string file = Path.Combine(dir, "data.txt"), prefix = Path.Combine(dir, "key"), sig = Path.Combine(dir, "data.sig"); File.WriteAllText(file, "important"); DocumentSecurity.GenerateSigningKeys(prefix, "correct horse battery staple"); DocumentSecurity.SignFile(file, File.ReadAllText(prefix + ".private.pem"), "correct horse battery staple", sig); Assert.True(DocumentSecurity.VerifyFile(file, File.ReadAllText(prefix + ".public.pem"), sig)); File.AppendAllText(file, "changed"); Assert.False(DocumentSecurity.VerifyFile(file, File.ReadAllText(prefix + ".public.pem"), sig)); Assert.Equal(64, DocumentSecurity.HashFile(file, System.Security.Cryptography.HashAlgorithmName.SHA256).Length); Assert.Throws<IOException>(() => DocumentSecurity.SignFile(file, File.ReadAllText(prefix + ".private.pem"), "correct horse battery staple", sig)); var diff = TextDiffer.Compare("a\nb", "a\nc"); Assert.Contains(diff, d => d.Kind == DiffKind.Removed && d.Text == "b"); Assert.Contains(diff, d => d.Kind == DiffKind.Added && d.Text == "c"); } finally { Directory.Delete(dir, true); }
    }
    [Fact]
    public void MetadataCleaningCreatesIndependentCopy()
    {
        string dir = Directory.CreateTempSubdirectory("foxoffice-metadata-").FullName; try { string source = Path.Combine(dir, "source.docx"), clean = Path.Combine(dir, "clean.docx"); OpenXmlDocuments.WriteWord(source, "content"); using (var doc = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(source, true)) doc.PackageProperties.Creator = "private user"; DocumentSecurity.CleanMetadata(source, clean); using var cleaned = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(clean, false); Assert.Null(cleaned.PackageProperties.Creator); Assert.Equal("content", OpenXmlDocuments.ReadWord(source)); Assert.Throws<IOException>(() => DocumentSecurity.CleanMetadata(source, clean)); } finally { Directory.Delete(dir, true); }
    }
    [Fact]
    public async Task MissingToolFailsBeforeStarting() => await Assert.ThrowsAsync<FileNotFoundException>(() => ToolRunner.RunAsync("/definitely/missing/tool", []));
}
