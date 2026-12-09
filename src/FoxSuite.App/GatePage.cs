using Avalonia.Controls;

namespace FoxSuite.App;

public sealed class GatePage : WorkspacePage
{
    private readonly TextBox program = Ui.Field("需要隔离的程序绝对路径", Environment.ProcessPath ?? "");
    private readonly TextBox preview = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 300, FontFamily = new Avalonia.Media.FontFamily("monospace"), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock dependencies = Ui.Text("", 12, true);

    public GatePage()
    {
        program.TextChanged += (_, _) => UpdatePreview();
        var panel = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                Ui.Fields(program), dependencies, preview,
                Ui.Actions(Ui.Button("刷新命令预览", () => { UpdatePreview(); return Task.CompletedTask; }, true), Ui.Button("复制预览", Copy)),
                Ui.Text("此页面不执行安装、移除或断网。首次实机验证必须有带外恢复能力；不要把远程生产机作为首次测试对象。", 13, true)
            }
        };
        InitializePage("网络边界", "FoxGate：Windows WFP／Linux cgroup v2 eBPF。当前仅提供静态诊断与命令预览。", Ui.Scroll(Ui.Card("只读预览", panel)));
        RefreshDependencies(); UpdatePreview();
    }

    private void UpdatePreview()
    {
        string path = program.Text?.Trim() ?? "";
        preview.Text = OperatingSystem.IsWindows()
            ? $"# 只读状态\npowershell -NoProfile -ExecutionPolicy Bypass -File .\\components\\FoxGate\\windows\\FoxGate.ps1 -Action Status -Program '{path}'\n\n# 安装预演（-WhatIf，不写规则）\npowershell -NoProfile -ExecutionPolicy Bypass -File .\\components\\FoxGate\\windows\\FoxGate.ps1 -Action Install -Program '{path}' -WhatIf"
            : $"# 构建／静态检查，不安装规则\ncd components/FoxGate/linux\nmake check\n\n# 安装后只读状态（此处不会执行）\nsudo /usr/local/sbin/foxgate status\n\n# 隔离运行前必须先确认带外恢复；先进入 cgroup 再 exec：\n# sudo /usr/local/sbin/foxgate run {path} --help";
        Status.Text = "仅预览，未更改任何网络规则。";
    }

    private void RefreshDependencies()
    {
        dependencies.Text = OperatingSystem.IsWindows()
            ? $"PowerShell：{FindOnPath("powershell") ?? FindOnPath("powershell.exe") ?? "未在 PATH 找到"}\nWindows 实机 WFP 状态尚未由当前环境验证。"
            : $"clang：{FindOnPath("clang") ?? "缺失"}\nbpftool：{FindOnPath("bpftool") ?? "缺失"}\n当前 Linux 环境未安装任何 FoxGate 规则。";
    }

    private async Task Copy()
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null) { Status.Text = "当前平台无法访问剪贴板。"; return; }
        await clipboard.SetTextAsync(preview.Text ?? "");
        Status.Text = "命令预览已复制；不会自动执行。";
    }

    private static string? FindOnPath(string name)
    {
        string? paths = Environment.GetEnvironmentVariable("PATH");
        if (paths is null) return null;
        return paths.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => Path.Combine(path, name)).FirstOrDefault(File.Exists);
    }
}
