using FoxOffice.Core;
using Xunit;

namespace FoxOffice.Tests;

public sealed class FormulaTests
{
    [Fact]
    public void ArithmeticReferencesAndRangesAreCalculated()
    {
        IReadOnlyList<IReadOnlyList<string>> rows = [["Value", "Other", "Result"], ["10", "2", "=A2+B2*3^2"], ["4", "6", "=SUM(A2:B3)+AVERAGE(A2:A3)"]]; var result = FormulaEngine.Recalculate(rows);
        Assert.Equal("28", result[1][2]); Assert.Equal("29", result[2][2]); Assert.Equal("=A2+B2*3^2", rows[1][2]);
    }
    [Fact]
    public void TextLogicAndAbsoluteReferencesWork()
    {
        IReadOnlyList<IReadOnlyList<string>> rows = [["x", "ok", "=IF(B1=\"ok\",UPPER(A1)&\"!\",\"no\")"], ["1", "2", "=ROUND(POWER($A$2,$B$2)/3,2)"]]; var result = FormulaEngine.Recalculate(rows);
        Assert.Equal("X!", result[0][2]); Assert.Equal("0.33", result[1][2]);
    }
    [Fact]
    public void IfDoesNotEvaluateUnusedErrorBranch()
    {
        IReadOnlyList<IReadOnlyList<string>> rows = [["=IF(TRUE,42,1/0)", "=IF(FALSE,1/0,7)"]]; var result = FormulaEngine.Recalculate(rows); Assert.Equal("42", result[0][0]); Assert.Equal("7", result[0][1]);
    }

    [Theory]
    [InlineData("=1/0", "#DIV/0!")]
    [InlineData("=NO_SUCH_FUNCTION(1)", "#NAME?")]
    [InlineData("=SQRT(-1)", "#NUM!")]
    [InlineData("=A2", "#CYCLE!")]
    public void ErrorsAreExplicit(string formula, string error)
    {
        IReadOnlyList<IReadOnlyList<string>> rows = [[formula], ["=A1"]]; var result = FormulaEngine.Recalculate(rows); Assert.Equal(error, result[0][0]);
    }
}

public sealed class PresentationTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "foxppt-" + Guid.NewGuid().ToString("N")); public PresentationTests() => Directory.CreateDirectory(directory);
    [Fact]
    public void PptxRoundTripPreservesSlidesAndLines()
    {
        string path = Path.Combine(directory, "deck.pptx"); var deck = new PresentationDeck(); deck.Slides.Clear(); deck.Slides.Add(new Slide { Title = "封面", Body = "第一行\nSecond line" }); deck.Slides.Add(new Slide { Title = "数据", Body = "A&B <safe>" }); OpenXmlDocuments.WritePresentation(path, deck); var read = OpenXmlDocuments.ReadPresentation(path); Assert.Equal(2, read.Slides.Count); Assert.Equal("封面", read.Slides[0].Title); Assert.Equal("第一行" + Environment.NewLine + "Second line", read.Slides[0].Body); Assert.Contains("A&B", read.Slides[1].Body);
    }
    [Fact]
    public void XlsxFormulaIsPreservedForRecalculation()
    {
        string path = Path.Combine(directory, "formula.xlsx"); OpenXmlDocuments.WriteSheet(path, [["A", "B"], ["2", "=A2*4"]]); var rows = OpenXmlDocuments.ReadSheet(path); Assert.Equal("=A2*4", rows[1][1]); Assert.Equal("8", FormulaEngine.Recalculate(rows)[1][1]);
    }
    public void Dispose() { try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
