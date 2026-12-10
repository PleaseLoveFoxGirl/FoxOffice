using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using FoxOffice.Core;
using FoxSuite.App;
using Xunit;

namespace FoxSuite.UiTests;

public sealed class UiTests
{
    [AvaloniaFact]
    public void MainWindowStartsAndCloses()
    {
        var window = new MainWindow();
        window.Show();
        Assert.NotNull(window.Content);
        window.Close();
    }

    [AvaloniaFact]
    public void EveryWorkspacePageCanBeAttached()
    {
        Control[] pages =
        [
            new DashboardPage(_ => { }), new OfficePage(), new PdfPage(), new ContainersPage(),
            new PqSealPage(), new SignaturePage(), new InspectorPage(), new VeraCryFoxPage(),
            new StreamCipherPage(), new RandomPage(), new FontsPage(), new LedgerPage(),
            new MaintenancePage(), new GatePage()
        ];
        var window = new Window { Width = 1200, Height = 800 };
        window.Show();
        try
        {
            foreach (Control page in pages)
            {
                window.Content = page;
                Assert.NotNull(Assert.IsAssignableFrom<ContentControl>(page).Content);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SheetSavePreservesFormulaAndRejectsOverwrite()
    {
        using var temp = new TempDirectory();
        var sheet = new SheetDocumentEditor(null, new[] { new[] { "2", "3", "=A1+B1" } });
        string output = Path.Combine(temp.Path, "formula.xlsx");
        sheet.PrepareSave()(output);
        Assert.Equal("=A1+B1", OpenXmlDocuments.ReadSheet(output)[0][2]);
        byte[] original = File.ReadAllBytes(output);
        Assert.Throws<IOException>(() => sheet.PrepareSave()(output));
        Assert.Equal(original, File.ReadAllBytes(output));
    }

    [AvaloniaFact]
    public void SheetRejectsStaleCalculation()
    {
        var sheet = new SheetDocumentEditor(null, new[] { new[] { "2", "3", "=A1+B1" } });
        var expected = sheet.CaptureFormulas();
        expected[0][0] = "changed";
        Assert.Throws<InvalidOperationException>(() => sheet.ApplyCalculated(sheet.CaptureFormulas(), expected));
    }

    [AvaloniaFact]
    public void TextEditorWritesRealDocx()
    {
        using var temp = new TempDirectory();
        string output = Path.Combine(temp.Path, "document.docx");
        new TextDocumentEditor(null, "第一行\nSecond line").PrepareSave()(output);
        Assert.Contains("第一行", OpenXmlDocuments.ReadWord(output));
        Assert.Contains("Second line", OpenXmlDocuments.ReadWord(output));
    }

    [AvaloniaFact]
    public void PresentationEditorWritesDeckAndPptx()
    {
        using var temp = new TempDirectory();
        var deck = new PresentationDeck();
        deck.Slides[0].Title = "验收标题";
        deck.Slides[0].Body = "真实正文";
        var editor = new PresentationDocumentEditor(null, deck);
        string deckPath = Path.Combine(temp.Path, "deck.fodeck");
        string pptxPath = Path.Combine(temp.Path, "deck.pptx");
        editor.PrepareSave()(deckPath);
        editor.PrepareSave()(pptxPath);
        Assert.Equal("验收标题", PresentationDeck.Load(File.ReadAllText(deckPath)).Slides[0].Title);
        Assert.Equal("真实正文", OpenXmlDocuments.ReadPresentation(pptxPath).Slides[0].Body);
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "FoxSuite.UiTests." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }
        public string Path { get; }
        public void Dispose()
        {
            try { Directory.Delete(Path, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
