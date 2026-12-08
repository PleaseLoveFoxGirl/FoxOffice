using FoxOffice.Core;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace FoxOffice.Tests;

public sealed class PdfStudioTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "foxpdf-" + Guid.NewGuid().ToString("N")); public PdfStudioTests() => Directory.CreateDirectory(directory);
    private string Pdf(string name, string text)
    {
        string path = Path.Combine(directory, name); var builder = new PdfDocumentBuilder(); var font = builder.AddStandard14Font(Standard14Font.Helvetica); var page = builder.AddPage(PageSize.A4); page.AddText(text, 12, new PdfPoint(50, 750), font); File.WriteAllBytes(path, builder.Build()); return path;
    }
    [Fact]
    public void TextMergeExtractAndRotateArePersistent()
    {
        string first = Pdf("first.pdf", "Hello FoxOffice"), second = Pdf("second.pdf", "Second page"), merged = Path.Combine(directory, "merged.pdf"); PdfStudio.Merge([first, second], merged); Assert.Equal(2, PdfStudio.GetInfo(merged).Pages); string text = PdfStudio.ExtractText(merged); Assert.Contains("Hello FoxOffice", text); Assert.Contains("Second page", text);
        string extracted = Path.Combine(directory, "extracted.pdf"); PdfStudio.ExtractPages(merged, extracted, [2]); Assert.Equal(1, PdfStudio.GetInfo(extracted).Pages); Assert.Contains("Second page", PdfStudio.ExtractText(extracted)); string rotated = Path.Combine(directory, "rotated.pdf"); PdfStudio.Rotate(extracted, rotated, [1], 90); Assert.Equal(1, PdfStudio.GetInfo(rotated).Pages);
    }
    [Fact]
    public void PasswordProtectionRequiresPasswordAndNeverOverwrites()
    {
        string input = Pdf("plain.pdf", "private"), output = Path.Combine(directory, "protected.pdf"); PdfStudio.Protect(input, output, "user-password", "owner-password"); Assert.Contains("private", PdfStudio.ExtractText(output, "user-password")); Assert.ThrowsAny<Exception>(() => PdfStudio.ExtractText(output, "wrong-password")); Assert.Throws<IOException>(() => PdfStudio.Merge([input], output));
    }
    [Fact]
    public void WatermarkAndPageNumbersAppendWithoutRemovingContent()
    {
        string input = Pdf("stamp-input.pdf", "Original body"), output = Path.Combine(directory, "stamped.pdf"); PdfStamp.Apply(input, output, "CONFIDENTIAL", true, true); string text = PdfStudio.ExtractText(output); Assert.Contains("Original body", text); Assert.Contains("CONFIDENTIAL", text); Assert.Contains("1 / 1", text); Assert.Equal(1, PdfStudio.GetInfo(output).Pages); Assert.Throws<IOException>(() => PdfStamp.Apply(input, output, "X", true, false));
    }
    public void Dispose() { try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
