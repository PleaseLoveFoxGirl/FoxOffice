using System.Text.Json;
using Avalonia.Controls;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class InspectorPage : WorkspacePage
{
    private readonly TextBox input = Ui.Field("任意本地文件");
    private readonly TextBox result = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 430, FontFamily = new Avalonia.Media.FontFamily("monospace"), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly ProgressBar scanProgress = new() { Minimum = 0, Maximum = 100, ShowProgressText = true };
    private BinaryInspection? current;

    public InspectorPage()
    {
        var controls = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(input, Ui.Button("选择文件", Choose)),
                Ui.Actions(Ui.Button("开始静态检查", Scan, true), Ui.Button("导出 JSON 报告", Export)),
                scanProgress
            }
        };
        var body = new Grid
        {
            RowDefinitions = new Avalonia.Controls.RowDefinitions("Auto,*"),
            Children = { controls, new Border { Classes = { "card" }, Child = new ScrollViewer { Content = result }, Margin = new Avalonia.Thickness(0, 14, 0, 0) } }
        };
        Grid.SetRow(body.Children[1], 1);
        InitializePage("二进制检查", "单遍流式摘要与熵、文件头和限量字符串；不把高熵、签名或文件扩展名当作安全结论。", body);
        Status.Text = BinaryInspection.Boundary;
    }

    private async Task Choose()
    {
        string? path = await PickFile("检查文件");
        if (path is not null) input.Text = path;
    }

    private async Task Scan()
    {
        string path = Required(input, "文件路径");
        current = null; result.Text = ""; scanProgress.Value = 0;
        await Execute("正在单遍扫描…", async token =>
        {
            long length = new FileInfo(path).Length;
            var progress = new Progress<long>(read => scanProgress.Value = length == 0 ? 100 : Math.Min(100, read * 100d / length));
            var report = await BinaryInspector.InspectAsync(path, progress, token);
            current = report;
            result.Text = Format(report);
            scanProgress.Value = 100;
            return $"扫描完成：{report.Length:N0} 字节，{report.Format}。";
        });
    }

    private static string Format(BinaryInspection report) =>
        $"长度：{report.Length:N0} 字节\nSHA-256：{report.Sha256}\nSHA-512：{report.Sha512}\n" +
        $"Shannon 熵：{report.ShannonEntropy:F6} bit/byte\n格式：{report.Format}\n架构：{report.Architecture}\n字节序：{report.Endianness}\n{report.Details}\n\n" +
        $"ASCII 字符串（最多 128 条）：\n{string.Join(Environment.NewLine, report.AsciiStrings)}\n\n" +
        $"UTF-16LE 字符串（最多 128 条）：\n{string.Join(Environment.NewLine, report.Utf16Strings)}\n\n" +
        $"字符串已截断：{report.StringsTruncated}\n{BinaryInspection.Boundary}";

    private async Task Export()
    {
        if (current is not { } report) { Status.Text = "请先完成一次扫描。"; return; }
        string? path = await PickSave("导出检查报告", "binary-inspection.json", "json");
        if (path is null) return;
        await Execute("正在导出报告…", async token =>
        {
            string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            await RunBackground(_ => { AtomicFiles.WriteAllText(path, json, false, false); return 0; }, token);
            return "报告已导出：" + path;
        });
    }
}
