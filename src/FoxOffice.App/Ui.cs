using System.IO;
using System.Windows;
using System.Windows.Controls;
using FoxOffice.Core;
using Microsoft.Win32;

namespace FoxOffice.App;

public static class Ui
{
    public static string ToolsDirectory => Environment.GetEnvironmentVariable("FOXOFFICE_TOOLS") ?? Path.Combine(AppContext.BaseDirectory, "tools");
    public static string PqSeal => Path.Combine(ToolsDirectory, "pqseal.exe");
    public static string FoxLedger => Path.Combine(ToolsDirectory, "foxledger.exe");
    public static Grid Form(int rows) { var grid = new Grid { Margin = new Thickness(18) }; grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) }); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); for (int i = 0; i < rows; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); return grid; }
    public static TextBox Field(Grid grid, int row, string label, string value = "", bool browse = true)
    {
        var caption = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) }; grid.Children.Add(caption); Grid.SetRow(caption, row);
        var box = new TextBox { Text = value, Margin = new Thickness(4), MinWidth = 450, VerticalContentAlignment = VerticalAlignment.Center }; grid.Children.Add(box); Grid.SetRow(box, row); Grid.SetColumn(box, 1);
        if (browse) { var button = new Button { Content = "浏览" }; button.Click += (_, _) => { var dialog = new OpenFileDialog(); if (dialog.ShowDialog() == true) box.Text = dialog.FileName; }; grid.Children.Add(button); Grid.SetRow(button, row); Grid.SetColumn(button, 2); }
        return box;
    }
    public static void Place(Grid grid, UIElement element, int row, int column = 1) { grid.Children.Add(element); Grid.SetRow(element, row); Grid.SetColumn(element, column); }
    public static void Error(Window owner, Exception ex) => MessageBox.Show(owner, ex.Message, "操作失败", MessageBoxButton.OK, MessageBoxImage.Error);
    public static async Task RunBusy(Button button, Func<Task> action) { button.IsEnabled = false; try { await action(); } catch (Exception ex) { Error(Window.GetWindow(button)!, ex); } finally { button.IsEnabled = true; } }
}
