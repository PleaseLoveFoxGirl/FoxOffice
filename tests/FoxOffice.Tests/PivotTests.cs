using FoxOffice.Core;
using Xunit;

namespace FoxOffice.Tests;

public sealed class PivotTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "foxpivot-" + Guid.NewGuid().ToString("N")); public PivotTests() => Directory.CreateDirectory(directory);
    [Fact]
    public void AggregatesAreDeterministicAndValidateNumbers()
    {
        IReadOnlyList<IReadOnlyList<string>> rows = [["Region", "Amount", "Item"], ["B", "20", "x"], ["A", "10", "x"], ["A", "5", "y"], ["A", "", "y"], ["B", "-5", "z"]]; var sum = PivotTable.Build(rows, "Region", "Amount", PivotAggregate.Sum); Assert.Equal(new[] { "A", "15" }, sum[1]); Assert.Equal(new[] { "B", "15" }, sum[2]); Assert.Equal("2", PivotTable.Build(rows, "Region", "Amount", PivotAggregate.Count)[1][1]); Assert.Equal("2", PivotTable.Build(rows, "Region", "Item", PivotAggregate.CountDistinct)[1][1]); Assert.Equal("7.5", PivotTable.Build(rows, "Region", "Amount", PivotAggregate.Average)[1][1]); Assert.Equal("-5", PivotTable.Build(rows, "Region", "Amount", PivotAggregate.Min)[2][1]); Assert.Throws<ArgumentException>(() => PivotTable.Build(rows, "Region", "Item", PivotAggregate.Sum));
    }
    [Fact]
    public void CsvAndXlsxOutputsRefuseOverwriteAndNeutralizeFormulas()
    {
        string input = Path.Combine(directory, "input.csv"), csv = Path.Combine(directory, "out.csv"), xlsx = Path.Combine(directory, "out.xlsx"); File.WriteAllText(input, "Group,Value\n=2+2,4\n"); var pivot = PivotTable.Build(PivotTable.Read(input), "Group", "Value", PivotAggregate.Sum); PivotTable.Write(csv, pivot); PivotTable.Write(xlsx, pivot); Assert.Contains("'=2+2", File.ReadAllText(csv)); Assert.Equal("'=2+2", OpenXmlDocuments.ReadSheet(xlsx)[1][0]); Assert.Throws<IOException>(() => PivotTable.Write(xlsx, pivot));
    }
    public void Dispose() { try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
