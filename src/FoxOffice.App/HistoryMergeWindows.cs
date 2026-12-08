using System.IO;
using System.Windows;
using System.Windows.Controls;
using FoxOffice.Core;
using Microsoft.Win32;

namespace FoxOffice.App;

public sealed class HistoryWindow : Window
{
    private readonly TextBox input = new() { Margin = new Thickness(4) }, history = new() { Margin = new Thickness(4) }, comment = new() { Margin = new Thickness(4) }; private readonly ListBox versions = new() { Margin = new Thickness(4) };
    public HistoryWindow(string? source = null)
    {
        Title = "版本历史"; Width = 900; Height = 580; if (source is not null) { input.Text = source; history.Text = DocumentHistory.DefaultDirectory(source); }
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition()); for (int i = 0; i < 4; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition());
        Field(grid, 0, "源文件", input); Field(grid, 1, "历史目录（留空自动）", history); Field(grid, 2, "版本说明", comment); Button capture = new Button { Content = "捕获当前版本", Margin = new Thickness(4) }, refresh = new Button { Content = "列出并验证", Margin = new Thickness(4) }, restore = new Button { Content = "恢复选中版本到新文件", Margin = new Thickness(4) }; var actions = new StackPanel { Orientation = Orientation.Horizontal }; actions.Children.Add(capture); actions.Children.Add(refresh); actions.Children.Add(restore); Ui.Place(grid, actions, 3, 1); Ui.Place(grid, versions, 4, 1);
        capture.Click += async (_, _) => await Ui.RunBusy(capture, async () => { string dir = DirectoryName(); await Task.Run(() => DocumentHistory.Capture(input.Text, dir, comment.Text)); await Load(dir); }); refresh.Click += async (_, _) => await Ui.RunBusy(refresh, async () => await Load(DirectoryName())); restore.Click += async (_, _) => await Ui.RunBusy(restore, async () => { if (versions.SelectedItem is not DocumentVersion version) throw new InvalidOperationException("请选择一个版本。"); var dialog = new SaveFileDialog { FileName = Path.GetFileNameWithoutExtension(version.SourcePath) + "-restored" + Path.GetExtension(version.SourcePath) }; if (dialog.ShowDialog() != true) return; await Task.Run(() => DocumentHistory.Restore(DirectoryName(), version.Id, dialog.FileName)); MessageBox.Show(this, "已恢复为新文件；未覆盖源文件。"); }); Content = grid;
    }
    private string DirectoryName() => string.IsNullOrWhiteSpace(history.Text) ? DocumentHistory.DefaultDirectory(input.Text) : history.Text;
    private async Task Load(string directory) { var data = await Task.Run(() => (Versions: DocumentHistory.List(directory), Valid: DocumentHistory.Verify(directory))); versions.Items.Clear(); foreach (var version in data.Versions) versions.Items.Add(version); versions.Items.Add($"完整链验证：{(data.Valid ? "通过" : "失败")}"); }
    private static void Field(Grid grid, int row, string label, Control control) { Ui.Place(grid, new TextBlock { Text = label, Margin = new Thickness(4) }, row); Ui.Place(grid, control, row, 1); }
}

public sealed class PrivacyWindow : Window
{
    public PrivacyWindow(string? source = null)
    {
        Title = "文档隐私清理"; Width = 800; Height = 400; var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition()); for (int i = 0; i < 4; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition()); var input = Ui.Field(grid, 0, "DOCX/XLSX/PPTX/PDF", source ?? "", true); var output = Ui.Field(grid, 1, "输出副本（不覆盖）", "", false); var report = new TextBox { Margin = new Thickness(4), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Button inspect = new() { Content = "检查元数据", Margin = new Thickness(4) }, scrub = new() { Content = "清理到新副本", Margin = new Thickness(4) }; var buttons = new StackPanel { Orientation = Orientation.Horizontal }; buttons.Children.Add(inspect); buttons.Children.Add(scrub); Ui.Place(grid, buttons, 2, 1); Ui.Place(grid, new TextBlock { Text = "仅清理标准元数据；不识别或遮盖正文、图片中的可见敏感内容。", Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap }, 3, 1); Ui.Place(grid, report, 4, 1);
        inspect.Click += async (_, _) => await Ui.RunBusy(inspect, async () => report.Text = (await Task.Run(() => Inspect(input.Text))).ToString()); scrub.Click += async (_, _) => await Ui.RunBusy(scrub, async () => { string ext = Path.GetExtension(input.Text).ToLowerInvariant(); PrivacyReport result = await Task.Run(() => ext switch { ".docx" => PrivacyScrubber.ScrubOpenXml(input.Text, output.Text), ".xlsx" => PrivacyScrubber.ScrubSpreadsheet(input.Text, output.Text), ".pptx" => PrivacyScrubber.ScrubPresentation(input.Text, output.Text), ".pdf" => PrivacyScrubber.ScrubPdf(input.Text, output.Text), _ => throw new NotSupportedException("仅支持 DOCX/XLSX/PPTX/PDF。") }); report.Text = "已清理到新副本。\n" + result; }); Content = grid;
        static PrivacyReport Inspect(string path) => Path.GetExtension(path).ToLowerInvariant() switch { ".docx" => PrivacyScrubber.InspectOpenXml(path), ".xlsx" => PrivacyScrubber.InspectSpreadsheet(path), ".pptx" => PrivacyScrubber.InspectPresentation(path), ".pdf" => PrivacyScrubber.InspectPdf(path), _ => throw new NotSupportedException("仅支持 DOCX/XLSX/PPTX/PDF。") };
    }
}

public sealed class ReviewWindow : Window
{
    public ReviewWindow(string? source = null)
    {
        Title = "批注与修订"; Width = 920; Height = 620; var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition()); for (int i = 0; i < 7; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition());
        var input = Ui.Field(grid, 0, "DOCX 文件", source ?? "", true); var output = Ui.Field(grid, 1, "输出副本（不覆盖）", "", false); var author = Ui.Field(grid, 2, "批注作者", Environment.UserName, false); var anchor = Ui.Field(grid, 3, "锚定原文", "", false); var comment = Ui.Field(grid, 4, "批注内容", "", false); var occurrence = Ui.Field(grid, 5, "第几处匹配", "1", false); var comments = new ListBox { Margin = new Thickness(4) };
        Button list = new() { Content = "列出批注", Margin = new Thickness(4) }, add = new() { Content = "添加批注到副本", Margin = new Thickness(4) }, accept = new() { Content = "接受插入/删除", Margin = new Thickness(4) }, reject = new() { Content = "拒绝插入/删除", Margin = new Thickness(4) }; var buttons = new StackPanel { Orientation = Orientation.Horizontal }; buttons.Children.Add(list); buttons.Children.Add(add); buttons.Children.Add(accept); buttons.Children.Add(reject); Ui.Place(grid, buttons, 6, 1); Ui.Place(grid, comments, 7, 1);
        list.Click += async (_, _) => await Ui.RunBusy(list, async () => { var items = await Task.Run(() => WordReview.ListComments(input.Text)); comments.Items.Clear(); foreach (var item in items) comments.Items.Add($"{item.Id}  {item.Author}  {item.Date:u}\n{item.Text}"); }); add.Click += async (_, _) => await Ui.RunBusy(add, async () => { await Task.Run(() => WordReview.AddComment(input.Text, output.Text, anchor.Text, author.Text, comment.Text, int.Parse(occurrence.Text))); MessageBox.Show(this, "批注已写入新副本。"); }); accept.Click += async (_, _) => await Resolve(true, accept); reject.Click += async (_, _) => await Resolve(false, reject); Content = grid;
        async Task Resolve(bool apply, Button button) => await Ui.RunBusy(button, async () => { var result = await Task.Run(() => WordReview.ResolveRevisions(input.Text, output.Text, apply)); MessageBox.Show(this, $"已处理 {result.Insertions} 处插入、{result.Deletions} 处删除；移动修订会被拒绝。"); });
    }
}

public sealed class MailMergeWindow : Window
{
    public MailMergeWindow()
    {
        Title = "邮件合并"; Width = 850; Height = 350; var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); for (int i = 0; i < 5; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); var template = Ui.Field(grid, 0, "DOCX 模板（{{字段}}）"); var csv = Ui.Field(grid, 1, "CSV 数据（首行字段名）"); var output = Ui.Field(grid, 2, "输出目录", browse: false); var name = Ui.Field(grid, 3, "文件名所在列", "Name", false); var merge = new Button { Content = "生成合并文档（不覆盖）", Margin = new Thickness(4), HorizontalAlignment = HorizontalAlignment.Right }; Ui.Place(grid, merge, 4, 1); merge.Click += async (_, _) => await Ui.RunBusy(merge, async () => { var outputs = await Task.Run(() => MailMerge.GenerateDocx(template.Text, Csv.Parse(AtomicFiles.ReadAllText(csv.Text)), output.Text, name.Text)); MessageBox.Show(this, $"已生成 {outputs.Count} 份文档。复杂占位段落会被拒绝，不会静默丢失对象。"); }); Content = grid;
    }
}
