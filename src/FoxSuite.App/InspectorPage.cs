using System.Text.Json;
using Avalonia.Controls;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class InspectorPage : WorkspacePage
{
    private readonly TextBox input = Ui.Field("任意本地文件");
    private readonly CheckBox clamAv = new() { Content = "调用本机 ClamAV（clamscan；缺失时明确标记 Unavailable）" };
    private readonly TextBox result = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 470, FontFamily = new Avalonia.Media.FontFamily("monospace"), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private DeepScanReport? current;

    public InspectorPage()
    {
        var controls = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(input, Ui.Button("选择文件", Choose)), clamAv,
                Ui.Actions(Ui.Button("开始 XYZ 三向扫描", Scan, true), Ui.Button("导出 JSON 报告", Export)),
                Ui.Text(DeepScanReport.Boundary, 12, true)
            }
        };
        var body = new Grid
        {
            RowDefinitions = new Avalonia.Controls.RowDefinitions("Auto,*"),
            Children = { controls, new Border { Classes = { "card" }, Child = new ScrollViewer { Content = result }, Margin = new Avalonia.Thickness(0, 14, 0, 0) } }
        };
        Grid.SetRow(body.Children[1], 1);
        InitializePage("二进制与二进制流 XYZ", "X：字节/指令与 shellcode 启发式；Y：OOXML、ZIP 嵌套、外部关系、宏与历史层；Z：Authenticode 与可选 ClamAV。", body);
        Status.Text = DeepScanReport.Boundary;
    }

    private async Task Choose()
    {
        string? path = await PickFile("检查文件");
        if (path is not null) input.Text = path;
    }

    private async Task Scan()
    {
        string path = Required(input, "文件路径"); bool useAv = clamAv.IsChecked == true;
        current = null; result.Text = "";
        await Execute("正在执行 XYZ 深度扫描…", async token =>
        {
            var report = await BinaryDeepScanner.ScanFileAsync(path, useAv, token);
            current = report; result.Text = Format(report);
            return $"扫描完成：{report.Basic.Length:N0} 字节，{report.Findings.Count} 条观察，{report.DocumentLayers} 个文档层。";
        });
    }

    private static string Format(DeepScanReport report)
    {
        var basic = report.Basic;
        return $"长度：{basic.Length:N0} 字节\nSHA-256：{basic.Sha256}\nSHA-512：{basic.Sha512}\nShannon 熵：{basic.ShannonEntropy:F6} bit/byte\n" +
               $"格式：{basic.Format}\n架构：{basic.Architecture}\n字节序：{basic.Endianness}\n{basic.Details}\n样本：{report.SampledBytes:N0} 字节；截断：{report.SampleTruncated}\n\n" +
               $"【XYZ 观察】\n{string.Join(Environment.NewLine, report.Findings.Select(x => $"[{x.Axis}/{x.Severity}] {x.Code}：{x.Detail}"))}\n\n" +
               $"【Z / ClamAV】{report.Antivirus.Status}（退出码 {report.Antivirus.ExitCode?.ToString() ?? "未运行"}）\n{report.Antivirus.Detail}\n\n" +
               $"【Z / Authenticode】{report.Authenticode.Status}\n签名者：{report.Authenticode.Signer}\n{report.Authenticode.Detail}\n\n" +
               $"【基础字符串】\n{string.Join(Environment.NewLine, basic.AsciiStrings.Take(64))}\n\n{DeepScanReport.Boundary}";
    }

    private async Task Export()
    {
        if (current is not { } report) { Status.Text = "请先完成一次扫描。"; return; }
        string? path = await PickSave("导出 XYZ 检查报告", "binary-xyz-report.json", "json");
        if (path is null) return;
        await Execute("正在导出报告…", async token =>
        {
            string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            await RunBackground(_ => { AtomicFiles.WriteAllText(path, json, false, false); return 0; }, token);
            return "报告已导出：" + path;
        });
    }
}
