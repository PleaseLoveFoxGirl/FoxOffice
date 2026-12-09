using FoxOffice.Core;
using Xunit;

namespace FoxOffice.Tests;

public sealed class NoOverwriteTests
{
    [Fact]
    public void OpenXmlNoOverwriteModePreservesExistingOutputs()
    {
        string dir = Directory.CreateTempSubdirectory("fox-no-overwrite-").FullName;
        try
        {
            string word = Path.Combine(dir, "document.docx");
            string sheet = Path.Combine(dir, "sheet.xlsx");
            string deck = Path.Combine(dir, "deck.pptx");
            OpenXmlDocuments.WriteWord(word, "original");
            OpenXmlDocuments.WriteSheet(sheet, new IReadOnlyList<string>[] { new[] { "original" } });
            var presentation = new PresentationDeck();
            presentation.Slides[0].Title = "original";
            OpenXmlDocuments.WritePresentation(deck, presentation);
            Assert.Throws<IOException>(() => OpenXmlDocuments.WriteWord(word, "changed", false));
            Assert.Throws<IOException>(() => OpenXmlDocuments.WriteSheet(sheet, new IReadOnlyList<string>[] { new[] { "changed" } }, false));
            presentation.Slides[0].Title = "changed";
            Assert.Throws<IOException>(() => OpenXmlDocuments.WritePresentation(deck, presentation, false));
            Assert.Equal("original", OpenXmlDocuments.ReadWord(word));
            Assert.Equal("original", OpenXmlDocuments.ReadSheet(sheet)[0][0]);
            Assert.Equal("original", OpenXmlDocuments.ReadPresentation(deck).Slides[0].Title);
            Assert.Empty(Directory.GetFiles(dir, "*.tmp.*"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
