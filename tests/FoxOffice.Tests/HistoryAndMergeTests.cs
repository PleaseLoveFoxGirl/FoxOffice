using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using FoxOffice.Core;
using Merge = FoxOffice.Core.MailMerge;
using Xunit;

namespace FoxOffice.Tests;

public sealed class HistoryAndMergeTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "foxhistory-" + Guid.NewGuid().ToString("N")); public HistoryAndMergeTests() => Directory.CreateDirectory(directory);
    [Fact]
    public void HistoryRoundTripDetectsTamperingAndRestoresCopy()
    {
        string source = Path.Combine(directory, "source.txt"), history = Path.Combine(directory, "history"); File.WriteAllText(source, "version one"); var first = DocumentHistory.Capture(source, history, "initial"); File.WriteAllText(source, "version two"); var second = DocumentHistory.Capture(source, history, "edit"); Assert.Equal(first.RecordSha256, second.PreviousSha256); Assert.True(DocumentHistory.Verify(history)); Assert.Equal(2, DocumentHistory.List(history).Count); string restored = Path.Combine(directory, "restored.txt"); DocumentHistory.Restore(history, first.Id, restored); Assert.Equal("version one", File.ReadAllText(restored)); File.WriteAllText(Path.Combine(history, first.Id + ".br"), "tampered"); Assert.False(DocumentHistory.Verify(history)); Assert.Throws<InvalidDataException>(() => DocumentHistory.Capture(source, history));
    }
    [Fact]
    public void MailMergeHandlesSplitRunsAndPreservesRunFormatting()
    {
        string template = Path.Combine(directory, "template.docx"); using (var document = WordprocessingDocument.Create(template, WordprocessingDocumentType.Document)) { var main = document.AddMainDocumentPart(); main.Document = new Document(new Body(new Paragraph(new Run(new RunProperties(new Bold()), new Text("Dear {{Na")), new Run(new Text("me}}"))), new Paragraph(new Run(new Text("Plan: {{Plan}}"))))); main.Document.Save(); }
        var outputs = Merge.GenerateDocx(template, [["Name", "Plan"], ["Alice", "Premium"]], Path.Combine(directory, "out"), "Name"); Assert.Single(outputs); using var merged = WordprocessingDocument.Open(outputs[0], false); var paragraphs = merged.MainDocumentPart!.Document.Body!.Elements<Paragraph>().ToArray(); Assert.Equal("Dear Alice", paragraphs[0].InnerText); Assert.Equal("Plan: Premium", paragraphs[1].InnerText); var firstRun = paragraphs[0].Elements<Run>().First(); Assert.NotNull(firstRun.RunProperties?.Bold); Assert.True(firstRun.RunProperties!.Bold!.Val ?? true); Assert.Throws<IOException>(() => Merge.GenerateDocx(template, [["Name", "Plan"], ["Alice", "Basic"]], Path.Combine(directory, "out"), "Name"));
    }
    [Fact]
    public void UnknownFieldsFailWithoutPublishingOutputs()
    {
        string template = Path.Combine(directory, "unknown.docx"); OpenXmlDocuments.WriteWord(template, "{{Missing}}"); string output = Path.Combine(directory, "unknown-out"); Assert.Throws<ArgumentException>(() => Merge.GenerateDocx(template, [["Name"], ["Alice"]], output, "Name")); Assert.False(File.Exists(Path.Combine(output, "Alice.docx")));
    }
    public void Dispose() { try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
