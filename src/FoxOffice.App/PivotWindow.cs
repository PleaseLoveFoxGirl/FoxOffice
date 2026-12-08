using System.IO;
using System.Windows;
using System.Windows.Controls;
using FoxOffice.Core;

namespace FoxOffice.App;

public sealed class PivotWindow : Window
{
    public PivotWindow(string? source = null)
    {
        Title = "数据透视汇总"; Width = 760; Height = 390; var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition()); for (int i = 0; i < 6; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); var input = Ui.Field(grid, 0, "CSV/XLSX 输入", source ?? "", true); var output = Ui.Field(grid, 1, "CSV/XLSX 输出（不覆盖）", "", false); ComboBox group = new ComboBox { IsEditable = true, Margin = new Thickness(4) }, value = new ComboBox { IsEditable = true, Margin = new Thickness(4) }, aggregate = new ComboBox { Margin = new Thickness(4), ItemsSource = Enum.GetNames<PivotAggregate>(), Text = "Sum" }; Ui.Place(grid, new TextBlock { Text = "分组列", Margin = new Thickness(4) }, 2); Ui.Place(grid, group, 2, 1); Ui.Place(grid, new TextBlock { Text = "值列", Margin = new Thickness(4) }, 3); Ui.Place(grid, value, 3, 1); Ui.Place(grid, new TextBlock { Text = "聚合", Margin = new Thickness(4) }, 4); Ui.Place(grid, aggregate, 4, 1);
        Button headers = new() { Content = "读取表头", Margin = new Thickness(4) }, build = new() { Content = "生成透视表", Margin = new Thickness(4) }; var buttons = new StackPanel { Orientation = Orientation.Horizontal }; buttons.Children.Add(headers); buttons.Children.Add(build); Ui.Place(grid, buttons, 5, 1); Ui.Place(grid, new TextBlock { Text = "空白值跳过；数值聚合拒绝非数值；输出以 ' 中和公式注入。", Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap }, 6, 1);
        headers.Click += async (_, _) => await Ui.RunBusy(headers, async () => { var rows = await Task.Run(() => PivotTable.Read(input.Text)); if (rows.Count == 0) throw new InvalidDataException("输入没有表头。"); group.ItemsSource = rows[0]; value.ItemsSource = rows[0]; group.Text = rows[0].FirstOrDefault() ?? ""; value.Text = rows[0].Skip(1).FirstOrDefault() ?? rows[0].FirstOrDefault() ?? ""; }); build.Click += async (_, _) => await Ui.RunBusy(build, async () => { var result = await Task.Run(() => { var rows = PivotTable.Read(input.Text); var data = PivotTable.Build(rows, group.Text, value.Text, Enum.Parse<PivotAggregate>(aggregate.Text)); PivotTable.Write(output.Text, data); return data.Count - 1; }); MessageBox.Show(this, $"已生成 {result} 个分组。"); }); Content = grid;
    }
}
