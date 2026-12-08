namespace FoxOffice.Core;

public readonly record struct PixelRegion(int X, int Y, int Width, int Height);
public readonly record struct RgbPixel(byte R, byte G, byte B);
public sealed record SealOverlapReport(int Samples, double RedCoverage, double BlackCoverage, double RedOverBlackRmse, double BlackOverRedRmse, double DensityModelRmse, string Assessment)
{
    public string Disclaimer => "仅为指定取样区域的颜色合成统计，不是印章真伪、签署时间、作者身份或法律效力的鉴定。";
}
public static class SealOverlapAnalyzer
{
    public static SealOverlapReport Analyze(IReadOnlyList<RgbPixel> paper, IReadOnlyList<RgbPixel> red, IReadOnlyList<RgbPixel> black, IReadOnlyList<RgbPixel> overlap)
    {
        if (paper.Count < 16 || red.Count < 16 || black.Count < 16 || overlap.Count < 16) throw new ArgumentException("Each reference region requires at least 16 pixels."); var p = Mean(paper); var r = Mean(red); var b = Mean(black);
        double redCoverage = Clamp(1 - (Ratio(r.G, p.G) + Ratio(r.B, p.B)) / 2), blackCoverage = Clamp(1 - Ratio(Luminance(b), Luminance(p))); if (redCoverage < .05 || blackCoverage < .05) throw new ArgumentException("Reference colors are too close to the paper background.");
        var redInk = Uncomposite(r, p, redCoverage); var blackInk = Uncomposite(b, p, blackCoverage); var redOver = Composite(redInk, b, redCoverage); var blackOver = Composite(blackInk, r, blackCoverage);
        double redError = Rmse(overlap, redOver), blackError = Rmse(overlap, blackOver); var densityPrediction = DensityComposite(p, r, b); double densityError = Rmse(overlap, densityPrediction);
        double ratio = redError / Math.Max(blackError, 1e-12); string assessment = double.IsNaN(ratio) || redError + blackError < 1e-6 || ratio is > 0.8 and < 1.25 ? "无法区分叠印顺序" : ratio <= 0.8 ? "统计上更符合红章覆盖黑字" : "统计上更符合黑字覆盖红章"; return new(overlap.Count, redCoverage, blackCoverage, redError, blackError, densityError, assessment);
    }
    private static (double R, double G, double B) Mean(IEnumerable<RgbPixel> pixels) { double r = 0, g = 0, b = 0; long n = 0; foreach (var p in pixels) { r += Linear(p.R); g += Linear(p.G); b += Linear(p.B); n++; } return (r / n, g / n, b / n); }
    private static (double R, double G, double B) Uncomposite((double R, double G, double B) color, (double R, double G, double B) paper, double alpha) => (Clamp((color.R - (1 - alpha) * paper.R) / alpha), Clamp((color.G - (1 - alpha) * paper.G) / alpha), Clamp((color.B - (1 - alpha) * paper.B) / alpha));
    private static (double R, double G, double B) Composite((double R, double G, double B) foreground, (double R, double G, double B) background, double alpha) => (alpha * foreground.R + (1 - alpha) * background.R, alpha * foreground.G + (1 - alpha) * background.G, alpha * foreground.B + (1 - alpha) * background.B);
    private static (double R, double G, double B) DensityComposite((double R, double G, double B) p, (double R, double G, double B) r, (double R, double G, double B) b) => (DensityChannel(p.R, r.R, b.R), DensityChannel(p.G, r.G, b.G), DensityChannel(p.B, r.B, b.B));
    private static double DensityChannel(double p, double r, double b) { const double floor = 1e-6; double density = -Math.Log(Math.Max(r, floor) / Math.Max(p, floor)) - Math.Log(Math.Max(b, floor) / Math.Max(p, floor)); return p * Math.Exp(-density); }
    private static double Rmse(IReadOnlyList<RgbPixel> observed, (double R, double G, double B) predicted) { double sum = 0; foreach (var p in observed) { sum += Square(Linear(p.R) - predicted.R) + Square(Linear(p.G) - predicted.G) + Square(Linear(p.B) - predicted.B); } return Math.Sqrt(sum / (observed.Count * 3)); }
    private static double Linear(byte value) { double c = value / 255.0; return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4); }
    private static double Luminance((double R, double G, double B) c) => .2126 * c.R + .7152 * c.G + .0722 * c.B;
    private static double Ratio(double value, double baseline) => baseline < 1e-9 ? 1 : value / baseline;
    private static double Clamp(double value) => Math.Clamp(value, 0, 1);
    private static double Square(double value) => value * value;
}
