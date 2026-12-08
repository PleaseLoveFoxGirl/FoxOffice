using System.IO;
using System.Windows;
using System.Windows.Controls;
using FoxOffice.Core;
using Microsoft.Win32;

namespace FoxOffice.App;

public sealed class PdfStudioWindow : Window
{
    private readonly TextBox input = new() { Margin = new Thickness(4) }, output = new() { Margin = new Thickness(4) }, pages = new() { Text = "1", Margin = new Thickness(4) }, watermark = new() { Margin = new Thickness(4) }, result = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(4) };
    private readonly ComboBox angle = new() { ItemsSource = new[] { 90, 180, 270 }, SelectedIndex = 0, Margin = new Thickness(4) };
    private readonly PasswordBox user = new() { Margin = new Thickness(4) }, owner = new() { Margin = new Thickness(4) }, existing = new() { Margin = new Thickness(4) };
    private readonly ListBox mergeFiles = new() { Height = 80, Margin = new Thickness(4) };
    public PdfStudioWindow()
    {
        Title = "PDF 工作室"; Width = 960; Height = 720; var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); for (int i = 0; i < 10; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition());
        Field(grid, 0, "输入 PDF", input, "浏览", () => Browse(input)); Field(grid, 1, "输出新文件", output, "位置", () => { var d = new SaveFileDialog { Filter = "PDF|*.pdf" }; if (d.ShowDialog() == true) output.Text = d.FileName; }); Field(grid, 2, "页码（如 1,3-5）", pages); Field(grid, 3, "旋转角度", angle); Field(grid, 4, "原 PDF 密码（可选）", existing); Field(grid, 5, "新用户密码", user); Field(grid, 6, "新所有者密码", owner);
        Field(grid, 7, "水印文字", watermark);
        var add = new Button { Content = "添加合并文件", Margin = new Thickness(4) }; add.Click += (_, _) => { var d = new OpenFileDialog { Multiselect = true, Filter = "PDF|*.pdf" }; if (d.ShowDialog() == true) foreach (string file in d.FileNames) mergeFiles.Items.Add(file); }; Ui.Place(grid, add, 8); Ui.Place(grid, mergeFiles, 8, 1);
        var actions = new WrapPanel(); var info = Action(actions, "信息"); var text = Action(actions, "提取文本"); var merge = Action(actions, "合并"); var extract = Action(actions, "抽取页"); var rotate = Action(actions, "旋转页"); var protect = Action(actions, "AES 加密副本"); var stamp = Action(actions, "水印+页码"); var number = Action(actions, "仅页码"); Ui.Place(grid, actions, 9, 1); Ui.Place(grid, result, 10, 1);
        info.Click += async (_, _) => await Ui.RunBusy(info, async () => { string secret = existing.Password; var value = await Task.Run(() => PdfStudio.GetInfo(input.Text, Empty(secret))); result.Text = $"页数：{value.Pages}\n标题：{value.Title}\n作者：{value.Author}\n主题：{value.Subject}\n字节：{value.Bytes:N0}"; });
        text.Click += async (_, _) => await Ui.RunBusy(text, async () => { string secret = existing.Password; result.Text = await Task.Run(() => PdfStudio.ExtractText(input.Text, Empty(secret))); });
        merge.Click += async (_, _) => await Ui.RunBusy(merge, async () => { var paths = mergeFiles.Items.Cast<string>().ToArray(); if (paths.Length == 0) paths = [input.Text]; await Task.Run(() => PdfStudio.Merge(paths, output.Text)); result.Text = "合并完成。"; });
        extract.Click += async (_, _) => await Ui.RunBusy(extract, async () => { string secret = existing.Password; await Task.Run(() => PdfStudio.ExtractPages(input.Text, output.Text, ParsePages(pages.Text), Empty(secret))); result.Text = "页面已抽取到新文件。"; });
        rotate.Click += async (_, _) => await Ui.RunBusy(rotate, async () => { string secret = existing.Password; await Task.Run(() => PdfStudio.Rotate(input.Text, output.Text, ParsePages(pages.Text), (int)angle.SelectedItem, Empty(secret))); result.Text = "页面已旋转到新文件。"; });
        stamp.Click += async (_, _) => await Ui.RunBusy(stamp, async () => { string secret = existing.Password; await Task.Run(() => PdfStamp.Apply(input.Text, output.Text, watermark.Text, true, true, Empty(secret))); result.Text = "水印与页码已追加到新文件。"; });
        number.Click += async (_, _) => await Ui.RunBusy(number, async () => { string secret = existing.Password; await Task.Run(() => PdfStamp.Apply(input.Text, output.Text, "", false, true, Empty(secret))); result.Text = "页码已追加到新文件。"; });
        protect.Click += async (_, _) => await Ui.RunBusy(protect, async () => { string u = user.Password, o = owner.Password, old = existing.Password; try { await Task.Run(() => PdfStudio.Protect(input.Text, output.Text, u, o, Empty(old))); result.Text = "加密副本已创建；源 PDF 未修改。"; } finally { user.Clear(); owner.Clear(); existing.Clear(); } }); Content = grid;
    }
    private static string? Empty(string value) => value.Length == 0 ? null : value;
    private static Button Action(Panel panel, string content) { var button = new Button { Content = content, Margin = new Thickness(4) }; panel.Children.Add(button); return button; }
    private static void Browse(TextBox target) { var d = new OpenFileDialog { Filter = "PDF|*.pdf" }; if (d.ShowDialog() == true) target.Text = d.FileName; }
    private static void Field(Grid grid, int row, string label, Control control, string? buttonText = null, Action? action = null) { Ui.Place(grid, new TextBlock { Text = label, Margin = new Thickness(4) }, row); Ui.Place(grid, control, row, 1); if (buttonText is not null) { var button = new Button { Content = buttonText, Margin = new Thickness(4) }; button.Click += (_, _) => action?.Invoke(); Ui.Place(grid, button, row, 2); } }
    private static IEnumerable<int> ParsePages(string value)
    {
        var selected = new SortedSet<int>(); foreach (string part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) { string[] pair = part.Split('-', 2, StringSplitOptions.TrimEntries); if (!int.TryParse(pair[0], out int first) || first < 1 || pair.Length == 2 && !int.TryParse(pair[1], out _)) throw new ArgumentException("页码格式无效。"); int last = pair.Length == 2 ? int.Parse(pair[1]) : first; if (last < first || last - first > 4096) throw new ArgumentException("页码范围无效。"); for (int page = first; page <= last; page++) selected.Add(page); } return selected;
    }
}
