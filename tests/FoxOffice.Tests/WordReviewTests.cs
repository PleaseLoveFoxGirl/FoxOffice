using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using FoxOffice.Core;
using Xunit;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace FoxOffice.Tests;

public sealed class WordReviewTests
{
    [Fact]
    public void CommentsAnchorAcrossRunsAndPreserveText()
    {
        var root = TempDirectory(); var input = Path.Combine(root, "input.docx"); var output = Path.Combine(root, "commented.docx");
        using (var doc = WordprocessingDocument.Create(input, WordprocessingDocumentType.Document)) { var main = doc.AddMainDocumentPart(); main.Document = new Document(new Body(new Paragraph(new Run(new RunProperties(new Bold()), new W.Text("Hello br")), new Run(new W.Text("ave world"))))); main.Document.Save(); }
        WordReview.AddComment(input, output, "brave", "Reviewer", "Check wording");
        Assert.Equal("Hello brave world", OpenXmlDocuments.ReadWord(output)); var comments = WordReview.ListComments(output); var comment = Assert.Single(comments); Assert.Equal("Reviewer", comment.Author); Assert.Equal("Check wording", comment.Text);
        using var read = WordprocessingDocument.Open(output, false); var mainPart = read.MainDocumentPart!; Assert.Equal(comment.Id, mainPart.Document.Descendants<W.CommentRangeStart>().Single().Id!.Value); Assert.Equal(comment.Id, mainPart.Document.Descendants<W.CommentRangeEnd>().Single().Id!.Value); var firstRun = mainPart.Document.Descendants<W.Run>().First(); Assert.Equal("Hello ", firstRun.InnerText); Assert.NotNull(firstRun.RunProperties?.Bold);
        Assert.Throws<InvalidDataException>((Action)(() => WordReview.AddComment(output, Path.Combine(root, "second.docx"), "world", "Reviewer", "Nested comments rejected")));
    }

    [Fact]
    public void AcceptAndRejectRunRevisionsProduceDifferentCopies()
    {
        var root = TempDirectory(); var input = Path.Combine(root, "revisions.docx");
        using (var doc = WordprocessingDocument.Create(input, WordprocessingDocumentType.Document)) { var main = doc.AddMainDocumentPart(); var p = new Paragraph(new W.Run(new W.Text("A")), new W.InsertedRun(new W.Run(new W.Text("B"))), new W.DeletedRun(new W.Run(new W.DeletedText("C")))); main.Document = new Document(new Body(p)); main.Document.Save(); }
        var accepted = Path.Combine(root, "accepted.docx"); var rejected = Path.Combine(root, "rejected.docx"); Assert.Equal((1, 1), WordReview.ResolveRevisions(input, accepted, true)); Assert.Equal((1, 1), WordReview.ResolveRevisions(input, rejected, false));
        Assert.Equal("AB", OpenXmlDocuments.ReadWord(accepted)); Assert.Equal("AC", OpenXmlDocuments.ReadWord(rejected)); using var original = WordprocessingDocument.Open(input, false); Assert.Single(original.MainDocumentPart!.Document.Descendants<W.InsertedRun>()); Assert.Single(original.MainDocumentPart.Document.Descendants<W.DeletedRun>());
    }
    private static string TempDirectory() { string path = Path.Combine(Path.GetTempPath(), "foxreview-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(path); return path; }
}
