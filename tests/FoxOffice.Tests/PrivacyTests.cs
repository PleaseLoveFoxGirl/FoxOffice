using System.IO.Compression;
using System.Xml.Linq;
using FoxOffice.Core;
using PdfSharp.Pdf.IO;
using Xunit;

namespace FoxOffice.Tests;

public sealed class PrivacyTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "foxprivacy-" + Guid.NewGuid().ToString("N")); public PrivacyTests() => Directory.CreateDirectory(directory);
    [Fact]
    public void WordScrubRemovesMetadataCommentsAndPreservesText()
    {
        string plain = Path.Combine(directory, "plain.docx"), input = Path.Combine(directory, "input.docx"), output = Path.Combine(directory, "clean.docx"); OpenXmlDocuments.WriteWord(plain, "Visible content stays"); WordReview.AddComment(plain, input, "content", "Secret Author", "Private note"); AddMetadata(input); AddCommentRelatives(input);
        var before = PrivacyScrubber.InspectOpenXml(input); Assert.Equal("Secret Person", before.Creator); Assert.Equal(1, before.CustomProperties); Assert.Equal(1, before.Comments); var reported = PrivacyScrubber.ScrubOpenXml(input, output); Assert.Equal(before, reported);
        var after = PrivacyScrubber.InspectOpenXml(output); Assert.Equal("", after.Creator); Assert.Equal(0, after.CustomProperties); Assert.Equal(0, after.Comments); Assert.Equal("Visible content stays", OpenXmlDocuments.ReadWord(output)); Assert.Equal("Secret Person", PrivacyScrubber.InspectOpenXml(input).Creator);
        using var zip = ZipFile.OpenRead(output); Assert.Null(zip.GetEntry("word/comments.xml")); Assert.Null(zip.GetEntry("word/commentsExtended.xml")); Assert.Null(zip.GetEntry("word/people.xml")); Assert.Null(zip.GetEntry("docProps/custom.xml"));
    }
    [Fact]
    public void SheetAndPresentationUseSameCoreScrubber()
    {
        string sheet = Path.Combine(directory, "sheet.xlsx"), deck = Path.Combine(directory, "deck.pptx"); OpenXmlDocuments.WriteSheet(sheet, [["A", "1"]]); OpenXmlDocuments.WritePresentation(deck, new PresentationDeck { Slides = [new Slide { Title = "Title", Body = "Body" }] }); AddMetadata(sheet); AddMetadata(deck); string cleanSheet = Path.Combine(directory, "clean.xlsx"), cleanDeck = Path.Combine(directory, "clean.pptx"); PrivacyScrubber.ScrubSpreadsheet(sheet, cleanSheet); PrivacyScrubber.ScrubPresentation(deck, cleanDeck); Assert.Equal("", PrivacyScrubber.InspectSpreadsheet(cleanSheet).Creator); Assert.Equal("", PrivacyScrubber.InspectPresentation(cleanDeck).Creator); Assert.Equal("A", OpenXmlDocuments.ReadSheet(cleanSheet)[0][0]); var cleanSlides = OpenXmlDocuments.ReadPresentation(cleanDeck).Slides; Assert.Contains("Title", cleanSlides[0].Body + cleanSlides[0].Title);
    }
    [Fact]
    public void PdfMetadataIsRemovedFromNewCopy()
    {
        string input = Path.Combine(directory, "input.pdf"), output = Path.Combine(directory, "clean.pdf"); string simple = Path.Combine(directory, "simple.pdf"); OpenXmlDocuments.WriteWord(Path.Combine(directory, "unused.docx"), "unused"); PdfStudio.Merge([CreatePdf(simple)], input); string updated = Path.Combine(directory, "metadata.pdf"); using (var doc = PdfReader.Open(input, PdfDocumentOpenMode.Modify)) { doc.Info.Author = "Secret Person"; doc.Info.Title = "Secret Title"; doc.Save(updated); } File.Move(updated, input, true);
        Assert.Equal("Secret Person", PrivacyScrubber.InspectPdf(input).Creator); PrivacyScrubber.ScrubPdf(input, output); Assert.Equal("", PrivacyScrubber.InspectPdf(output).Creator); Assert.Equal("", PrivacyScrubber.InspectPdf(output).Title); Assert.Contains("PDF body", PdfStudio.ExtractText(output));
    }
    private static string CreatePdf(string path) { var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder(); var font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica); var page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4); page.AddText("PDF body", 12, new UglyToad.PdfPig.Core.PdfPoint(50, 750), font); File.WriteAllBytes(path, builder.Build()); return path; }
    private static void AddCommentRelatives(string path) { using var zip = ZipFile.Open(path, ZipArchiveMode.Update); Add(zip, "word/commentsExtended.xml", "<commentsExtensible/>"); Add(zip, "word/people.xml", "<people/>"); var entry = zip.GetEntry("word/_rels/document.xml.rels")!; XDocument xml; using (var stream = entry.Open()) xml = XDocument.Load(stream); var ns = xml.Root!.Name.Namespace; xml.Root.Add(new XElement(ns + "Relationship", new XAttribute("Id", "foxCommentRelative"), new XAttribute("Type", "urn:test"), new XAttribute("Target", "../word/commentsExtended.xml")), new XElement(ns + "Relationship", new XAttribute("Id", "foxPeopleRelative"), new XAttribute("Type", "urn:test"), new XAttribute("Target", "../word/people.xml"))); entry.Delete(); var replacement = zip.CreateEntry("word/_rels/document.xml.rels"); using (var stream = replacement.Open()) xml.Save(stream); }
    private static void AddMetadata(string path) { using var zip = ZipFile.Open(path, ZipArchiveMode.Update); Add(zip, "docProps/core.xml", "<cp:coreProperties xmlns:cp='http://schemas.openxmlformats.org/package/2006/metadata/core-properties' xmlns:dc='http://purl.org/dc/elements/1.1/'><dc:creator>Secret Person</dc:creator><cp:lastModifiedBy>Secret Editor</cp:lastModifiedBy><dc:title>Secret Title</dc:title></cp:coreProperties>"); Add(zip, "docProps/app.xml", "<Properties><Company>Secret Company</Company><Manager>Secret Manager</Manager></Properties>"); Add(zip, "docProps/custom.xml", "<Properties><property name='Secret'>value</property></Properties>"); }
    private static void Add(ZipArchive zip, string name, string text) { zip.GetEntry(name)?.Delete(); using var writer = new StreamWriter(zip.CreateEntry(name).Open()); writer.Write(text); }
    public void Dispose() { try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
