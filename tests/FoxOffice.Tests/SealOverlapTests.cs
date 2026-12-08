using FoxOffice.Core;
using Xunit;

namespace FoxOffice.Tests;

public sealed class SealOverlapTests
{
    [Fact]
    public void AnalyzerComparesModelsWithoutClaimingAuthenticity()
    {
        var paper = Repeat(new RgbPixel(255, 255, 255)); var red = Repeat(new RgbPixel(210, 30, 40)); var black = Repeat(new RgbPixel(25, 25, 25)); var report = SealOverlapAnalyzer.Analyze(paper, red, black, red); Assert.True(report.RedOverBlackRmse < report.BlackOverRedRmse); Assert.Contains("红章", report.Assessment); Assert.Contains("不是", report.Disclaimer);
    }
    [Fact]
    public void AnalyzerRejectsTinySamples() => Assert.Throws<ArgumentException>(() => SealOverlapAnalyzer.Analyze([], [], [], []));
    private static List<RgbPixel> Repeat(RgbPixel value) => Enumerable.Repeat(value, 64).ToList();
}
