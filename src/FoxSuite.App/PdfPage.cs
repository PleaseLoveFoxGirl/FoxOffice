using Avalonia;
using Avalonia.Controls;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class PdfPage : WorkspacePage
{
    private readonly TextBox input = Ui.Field("输入 PDF");
    private readonly TextBox output = Ui.Field("新输出路径（默认不覆盖）");
    private readonly TextBox pages = Ui.Field("页码，例如 1,3-5", "1");
    private readonly TextBox angle = Ui.Field("旋转角度", "90");
    private readonly TextBox sourcePassword = Ui.Field("输入 PDF 密码（可选）", password: true);
    private readonly TextBox userPassword = Ui.Field("新用户密码（保护时）", password: true);
    private readonly TextBox ownerPassword = Ui.Field("新所有者密码（保护时）", password: true);
    private readonly TextBox watermark = Ui.Field("水印文本", "FOXSUITE");
    private readonly CheckBox addWatermark = new() { Content = "添加水印", IsChecked = true };
    private readonly CheckBox addNumbers = new() { Content = "添加页码", IsChecked = true };
    private readonly TextBox result = new() { AcceptsReturn = true, IsReadOnly = true, MinHeight = 220, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public PdfPage()
    {
        var filePanel = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(input, Ui.Button("选择", ChooseInput)),
                Ui.Fields(output, Ui.Button("另选输出", ChooseOutput)),
                Ui.Fields(sourcePassword, pages, angle)
            }
        };
        var actions = Ui.Actions(
            Ui.Button("信息", () => Operate("info")),
            Ui.Button("提取文本", () => Operate("text"), true),
            Ui.Button("抽取页面", () => Operate("extract")),
            Ui.Button("旋转页面", () => Operate("rotate")),
            Ui.Button("合并 PDF", Merge),
            Ui.Button("水印／页码", () => Operate("stamp")),
            Ui.Button("密码保护副本", () => Operate("protect")));
        var protectPanel = new StackPanel { Spacing = 10, Children = { Ui.Fields(userPassword, ownerPassword), Ui.Fields(watermark, addWatermark, addNumbers) } };
        var outputPanel = new StackPanel { Spacing = 8, Children = { result, Ui.Actions(Ui.Button("将文本结果保存为 TXT", SaveText)) } };
        InitializePage("PDF 工作室", "信息、文本、合并、抽页、旋转、水印、页码与密码保护；所有写出均为新副本。", Ui.Scroll(new StackPanel
        {
            Children = { Ui.Card("文件与操作", new StackPanel { Children = { filePanel, actions } }), Ui.Card("保护与水印", protectPanel), Ui.Card("结果", outputPanel) }
        }));
    }

    private async Task ChooseInput()
    {
        string? path = await PickFile("选择 PDF", "*.pdf");
        if (path is null) return;
        input.Text = path;
        output.Text = Ui.NewPath(path, ".processed", ".pdf");
    }

    private async Task ChooseOutput()
    {
        string? path = await PickSave("选择新输出", "output.pdf", "pdf");
        if (path is not null) output.Text = path;
    }

    private async Task Operate(string operation)
    {
        try
        {
            string source = Required(input, "输入 PDF");
            string target = operation is "info" or "text" ? "" : Required(output, "输出路径");
            string? password = string.IsNullOrEmpty(sourcePassword.Text) ? null : sourcePassword.Text;
            IReadOnlyList<int> selected = operation is "extract" or "rotate" ? ParsePages(Required(pages, "页码")) : [];
            int degrees = operation == "rotate" ? int.Parse(Required(angle, "旋转角度")) : 0;
            string stamp = watermark.Text ?? "";
            bool useWatermark = addWatermark.IsChecked == true, useNumbers = addNumbers.IsChecked == true;
            string user = operation == "protect" ? Required(userPassword, "新用户密码") : "";
            string owner = operation == "protect" ? Required(ownerPassword, "新所有者密码") : "";
            await Execute("正在处理 PDF…", async token =>
            {
                string message = await RunBackground(_ =>
                {
                    token.ThrowIfCancellationRequested();
                    switch (operation)
                    {
                        case "info":
                        {
                            var info = PdfStudio.GetInfo(source, password);
                            return $"页数：{info.Pages}\n大小：{info.Bytes:N0} 字节\n标题：{info.Title}\n作者：{info.Author}\n主题：{info.Subject}";
                        }
                        case "text": return PdfStudio.ExtractText(source, password);
                        case "extract":
                            PdfStudio.ExtractPages(source, target, selected, password);
                            return "已写出抽页副本：" + target;
                        case "rotate":
                            PdfStudio.Rotate(source, target, selected, degrees, password);
                            return "已写出旋转副本：" + target;
                        case "stamp":
                            PdfStamp.Apply(source, target, stamp, useWatermark, useNumbers, password);
                            return "已写出标记副本：" + target;
                        case "protect":
                            PdfStudio.Protect(source, target, user, owner, password);
                            return "已写出密码保护副本：" + target;
                        default: throw new InvalidOperationException("未知 PDF 操作。");
                    }
                }, token);
                result.Text = message;
                return operation is "info" or "text" ? "操作完成。" : message;
            });
        }
        finally
        {
            ClearSecrets(sourcePassword);
            if (operation == "protect") ClearSecrets(userPassword, ownerPassword);
        }
    }

    private async Task Merge()
    {
        var files = await PickFiles("选择要按顺序合并的 PDF", "*.pdf");
        if (files.Count == 0) return;
        string? target = await PickSave("合并输出", "merged.pdf", "pdf");
        if (target is null) return;
        await Execute("正在合并 PDF…", async token =>
        {
            await RunBackground(_ => { PdfStudio.Merge(files, target); return 0; }, token);
            result.Text = string.Join(Environment.NewLine, files);
            return $"已合并 {files.Count} 个文件：{target}";
        });
    }

    private async Task SaveText()
    {
        if (string.IsNullOrEmpty(result.Text)) { Status.Text = "没有可保存的文本结果。"; return; }
        string? path = await PickSave("保存文本", "pdf-text.txt", "txt");
        if (path is null) return;
        string content = result.Text;
        await Execute("正在保存文本…", async token =>
        {
            await RunBackground(_ => { AtomicFiles.WriteAllText(path, content, false, false); return 0; }, token);
            return "已保存：" + path;
        });
    }

    internal static IReadOnlyList<int> ParsePages(string value)
    {
        var selected = new List<int>();
        foreach (string part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] range = part.Split('-', StringSplitOptions.TrimEntries);
            if (range.Length is < 1 or > 2 || !int.TryParse(range[0], out int first) || first < 1 ||
                range.Length == 2 && (!int.TryParse(range[1], out _))) throw new ArgumentException("页码格式无效。");
            int last = range.Length == 1 ? first : int.Parse(range[1]);
            if (last < first || last - first > 4096) throw new ArgumentException("页码范围无效。");
            for (int page = first; page <= last; page++) selected.Add(page);
            if (selected.Count > 4096) throw new ArgumentException("一次最多选择 4096 页。");
        }
        return selected.Count == 0 ? throw new ArgumentException("请选择页面。") : selected;
    }
}
