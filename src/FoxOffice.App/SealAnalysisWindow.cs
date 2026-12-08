using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using FoxOffice.Core;

namespace FoxOffice.App;

public sealed class SealAnalysisWindow : Window
{
    public SealAnalysisWindow()
    {
        Title = "印章 / 文字叠印统计"; Width = 850; Height = 480; var form = Ui.Form(8); var image = Ui.Field(form, 0, "扫描图片"); var paper = Ui.Field(form, 1, "纸张 ROI：x,y,w,h", "0,0,32,32", false); var red = Ui.Field(form, 2, "纯红章 ROI", "40,0,32,32", false); var black = Ui.Field(form, 3, "纯黑字 ROI", "80,0,32,32", false); var overlap = Ui.Field(form, 4, "叠印 ROI", "120,0,32,32", false);
        Ui.Place(form, new TextBlock { Text = "ROI 是像素坐标矩形。四区应来自同一扫描件，分别代表纸张、只有红章、只有黑字和待分析叠印区域。", Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap }, 5); var result = new TextBox { Margin = new Thickness(4), IsReadOnly = true, Height = 105, TextWrapping = TextWrapping.Wrap }; Ui.Place(form, result, 6); var analyze = new Button { Content = "比较颜色合成模型", HorizontalAlignment = HorizontalAlignment.Right }; Ui.Place(form, analyze, 7);
        analyze.Click += async (_, _) => await Ui.RunBusy(analyze, async () => { var p = Parse(paper.Text); var r = Parse(red.Text); var b = Parse(black.Text); var o = Parse(overlap.Text); var report = await Task.Run(() => SealImageAnalyzer.Analyze(image.Text, p, r, b, o)); result.Text = $"{report.Assessment}\n红覆盖率={report.RedCoverage:F3}，黑覆盖率={report.BlackCoverage:F3}\n红盖黑 RMSE={report.RedOverBlackRmse:F5}\n黑盖红 RMSE={report.BlackOverRedRmse:F5}\n光密度叠合 RMSE={report.DensityModelRmse:F5}\n\n{report.Disclaimer}"; }); Content = form;
    }
    private static PixelRegion Parse(string text)
    {
        string[] parts = text.Split(','); if (parts.Length != 4) throw new FormatException("ROI 格式必须为 x,y,w,h。"); int[] v = parts.Select(p => int.Parse(p.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture)).ToArray(); return new(v[0], v[1], v[2], v[3]);
    }
}
