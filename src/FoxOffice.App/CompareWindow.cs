using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FoxOffice.Core;

namespace FoxOffice.App;

public sealed class CompareWindow : Window
{
    public CompareWindow()
    {
        Title = "文档对比"; Width = 1100; Height = 720; var root = new Grid { Margin = new Thickness(12) }; root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition());
        var form = Ui.Form(2); var left = Ui.Field(form, 0, "原始 TXT/DOCX"); var right = Ui.Field(form, 1, "对比 TXT/DOCX"); root.Children.Add(form); var compare = new Button { Content = "开始对比", HorizontalAlignment = HorizontalAlignment.Right }; Ui.Place(form, compare, 1, 2);
        var panes = new Grid(); panes.ColumnDefinitions.Add(new ColumnDefinition()); panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) }); panes.ColumnDefinitions.Add(new ColumnDefinition()); var leftList = new ListBox { FontFamily = new FontFamily("Consolas") }; var rightList = new ListBox { FontFamily = new FontFamily("Consolas") }; Grid.SetColumn(rightList, 2); var splitter = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Center }; Grid.SetColumn(splitter, 1); panes.Children.Add(leftList); panes.Children.Add(splitter); panes.Children.Add(rightList); Grid.SetRow(panes, 1); root.Children.Add(panes);
        compare.Click += async (_, _) => await Ui.RunBusy(compare, async () => { var diff = await Task.Run(() => TextDiffer.Compare(Read(left.Text), Read(right.Text))); leftList.Items.Clear(); rightList.Items.Clear(); foreach (var line in diff) { if (line.Kind != DiffKind.Added) leftList.Items.Add(Item(line)); if (line.Kind != DiffKind.Removed) rightList.Items.Add(Item(line)); } }); Content = root;
    }
    private static TextBlock Item(DiffLine line) => new() { Text = (line.Kind == DiffKind.Added ? "+ " : line.Kind == DiffKind.Removed ? "− " : "  ") + line.Text, Background = line.Kind == DiffKind.Same ? Brushes.Transparent : line.Kind == DiffKind.Added ? new SolidColorBrush(Color.FromRgb(220, 245, 225)) : new SolidColorBrush(Color.FromRgb(252, 225, 225)), Foreground = Brushes.Black, TextWrapping = TextWrapping.Wrap };
    private static string Read(string path) => System.IO.Path.GetExtension(path).Equals(".docx", StringComparison.OrdinalIgnoreCase) ? OpenXmlDocuments.ReadWord(path) : AtomicFiles.ReadAllText(path);
}
