using System.Text.Json;
using Avalonia.Controls;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class MaintenancePage : WorkspacePage
{
    private readonly TextBox privacyInput = Ui.Field("DOCX／XLSX／PPTX／PDF");
    private readonly TextBox privacyOutput = Ui.Field("清理后的新副本");
    private readonly TextBox historySource = Ui.Field("历史来源文件");
    private readonly TextBox historyDirectory = Ui.Field("历史目录（留空自动派生）");
    private readonly TextBox comment = Ui.Field("版本备注");
    private readonly ListBox versions = new() { MinHeight = 130 };
    private IReadOnlyList<DocumentVersion> versionItems = [];
    private readonly TextBox indexRoot = Ui.Field("全文索引根目录");
    private readonly TextBox indexPath = Ui.Field(".foxindex 文件");
    private readonly TextBox query = Ui.Field("空格分词，AND 查询");
    private readonly TextBox result = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 180, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public MaintenancePage()
    {
        var privacy = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(privacyInput, Ui.Button("选择", ChoosePrivacy)), Ui.Fields(privacyOutput),
                Ui.Actions(Ui.Button("检查元数据", InspectPrivacy), Ui.Button("清理到新副本", ScrubPrivacy, true)),
                Ui.Text("只清理标准元数据、OOXML 自定义属性与 Word 批注、PDF Info／XMP；不清除正文、图片或任意嵌入内容。", 12, true)
            }
        };
        var history = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(historySource, Ui.Button("来源", ChooseHistory)), Ui.Fields(historyDirectory), Ui.Fields(comment),
                Ui.Actions(Ui.Button("捕获快照", Capture, true), Ui.Button("列出版本", List), Ui.Button("验证哈希链", Verify), Ui.Button("恢复选中版本", Restore)), versions
            }
        };
        var index = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(indexRoot, Ui.Button("根目录", async () => indexRoot.Text = await PickFolder("索引根目录") ?? indexRoot.Text)),
                Ui.Fields(indexPath, Ui.Button("索引文件", async () => indexPath.Text = await PickFile("索引文件", "*.foxindex") ?? indexPath.Text)),
                Ui.Fields(query), Ui.Actions(Ui.Button("构建并保存新索引", BuildIndex), Ui.Button("载入并搜索", Search, true)),
                Ui.Text("纯本地索引；不跟随 reparse point，无云上传、外部数据库或后台监视。", 12, true)
            }
        };
        InitializePage("隐私、历史与检索", "元数据清理、Brotli 哈希链快照和本地全文索引；历史哈希链本身不是数字签名。", Ui.Scroll(new StackPanel
        {
            Children = { Ui.Card("隐私清理", privacy), Ui.Card("版本历史", history), Ui.Card("本地全文检索", index), Ui.Card("结果", result) }
        }));
    }

    private async Task ChoosePrivacy()
    {
        string? path = await PickFile("选择文档", "*.docx", "*.xlsx", "*.pptx", "*.pdf");
        if (path is null) return;
        privacyInput.Text = path; privacyOutput.Text = Ui.NewPath(path, ".clean");
    }

    private async Task ChooseHistory()
    {
        string? path = await PickFile("历史来源文件");
        if (path is null) return;
        historySource.Text = path; historyDirectory.Text = DocumentHistory.DefaultDirectory(path);
    }

    private static PrivacyReport Inspect(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".docx" => PrivacyScrubber.InspectOpenXml(path), ".xlsx" => PrivacyScrubber.InspectSpreadsheet(path),
        ".pptx" => PrivacyScrubber.InspectPresentation(path), ".pdf" => PrivacyScrubber.InspectPdf(path),
        _ => throw new NotSupportedException("仅支持 DOCX、XLSX、PPTX 和 PDF。")
    };

    private static PrivacyReport Scrub(string path, string output) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".docx" => PrivacyScrubber.ScrubOpenXml(path, output), ".xlsx" => PrivacyScrubber.ScrubSpreadsheet(path, output),
        ".pptx" => PrivacyScrubber.ScrubPresentation(path, output), ".pdf" => PrivacyScrubber.ScrubPdf(path, output),
        _ => throw new NotSupportedException("仅支持 DOCX、XLSX、PPTX 和 PDF。")
    };

    private static string Format(PrivacyReport report) => $"格式：{report.Format}\n创建者：{report.Creator}\n最后修改者：{report.LastModifiedBy}\n标题：{report.Title}\n自定义属性：{report.CustomProperties}\n批注：{report.Comments}\nPDF 元数据：{report.PdfMetadata}";

    private async Task InspectPrivacy()
    {
        string path = Required(privacyInput, "文档路径");
        await Execute("正在检查元数据…", async token =>
        {
            var report = await RunBackground(_ => Inspect(path), token);
            result.Text = Format(report); return "元数据检查完成；未修改文件。";
        });
    }

    private async Task ScrubPrivacy()
    {
        string path = Required(privacyInput, "文档路径"), output = Required(privacyOutput, "输出路径");
        await Execute("正在写出清理副本…", async token =>
        {
            var report = await RunBackground(_ => Scrub(path, output), token);
            result.Text = Format(report); return "清理副本已写出：" + output;
        });
    }

    private string HistoryPath() => historyDirectory.Text?.Trim() is { Length: > 0 } path ? path : DocumentHistory.DefaultDirectory(Required(historySource, "来源文件"));

    private async Task Capture()
    {
        string source = Required(historySource, "来源文件"), directory = HistoryPath(), note = comment.Text ?? "";
        await Execute("正在验证旧历史并捕获快照…", async token =>
        {
            var version = await RunBackground(_ => DocumentHistory.Capture(source, directory, note), token);
            result.Text = version.ToString(); return "快照已捕获：" + version.Id;
        });
    }

    private async Task List()
    {
        string directory = HistoryPath();
        await Execute("正在读取历史…", async token =>
        {
            var items = await RunBackground(_ => DocumentHistory.List(directory), token);
            versionItems = items; versions.Items.Clear();
            foreach (var item in items) versions.Items.Add(item.ToString());
            result.Text = $"{items.Count} 个版本"; return "历史列表已刷新。";
        });
    }

    private async Task Verify()
    {
        string directory = HistoryPath();
        await Execute("正在逐版验证哈希与内容…", async token =>
        {
            bool valid = await RunBackground(_ => DocumentHistory.Verify(directory), token);
            result.Text = valid ? "历史哈希链与全部快照有效。" : "历史验证失败。";
            return valid ? "历史验证通过；这不等于签名身份验证。" : "历史验证失败。";
        });
    }

    private async Task Restore()
    {
        if (versions.SelectedIndex < 0 || versions.SelectedIndex >= versionItems.Count) { Status.Text = "请先列出并选择一个版本。"; return; }
        string id = versionItems[versions.SelectedIndex].Id, directory = HistoryPath();
        string? output = await PickSave("恢复为新文件", "restored-" + versionItems[versions.SelectedIndex].Id);
        if (output is null) return;
        await Execute("正在重新验证并恢复…", async token =>
        {
            await RunBackground(_ => { DocumentHistory.Restore(directory, id, output); return 0; }, token);
            return "已恢复为新文件：" + output;
        });
    }

    private async Task BuildIndex()
    {
        string root = Required(indexRoot, "根目录"), path = Required(indexPath, "索引输出路径");
        await Execute("正在构建本地索引…", async token =>
        {
            int count = await RunBackground(_ =>
            {
                var index = SearchIndex.Build(root);
                AtomicFiles.WriteAllText(path, JsonSerializer.Serialize(index), false, false);
                return index.Documents.Count;
            }, token);
            result.Text = $"已索引 {count} 个文件。"; return "索引已保存：" + path;
        });
    }

    private async Task Search()
    {
        string path = Required(indexPath, "索引路径"), text = Required(query, "查询");
        await Execute("正在查询本地索引…", async token =>
        {
            var hits = await RunBackground(_ => SearchIndex.Load(path).Search(text), token);
            result.Text = string.Join(Environment.NewLine + Environment.NewLine, hits.Select(x => $"{x.Path}\n{x.Snippet}\n{x.Sha256}"));
            return $"找到 {hits.Count} 条结果。";
        });
    }
}
