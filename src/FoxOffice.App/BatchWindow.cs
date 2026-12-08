using System.IO;
using System.Windows;
using System.Windows.Controls;
using FoxOffice.Core;
using Microsoft.Win32;

namespace FoxOffice.App;

public sealed class BatchWindow : Window
{
    private readonly ListBox files = new(); private readonly TextBox output, publicKey; private readonly ProgressBar progress;
    public BatchWindow()
    {
        Title = "批量加密"; Width = 820; Height = 520; var root = new Grid { Margin = new Thickness(16) }; root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var form = Ui.Form(2); publicKey = Ui.Field(form, 0, "接收者公钥"); output = Ui.Field(form, 1, "输出目录", browse: false); var folder = new Button { Content = "选择目录" }; folder.Click += (_, _) => { var d = new OpenFolderDialog(); if (d.ShowDialog() == true) output.Text = d.FolderName; }; Ui.Place(form, folder, 1, 2); root.Children.Add(form);
        files.Margin = new Thickness(4); Grid.SetRow(files, 1); root.Children.Add(files); var add = new Button { Content = "添加文件" }; add.Click += (_, _) => { var d = new OpenFileDialog { Multiselect = true }; if (d.ShowDialog() == true) foreach (string f in d.FileNames) if (!files.Items.Contains(f)) files.Items.Add(f); }; Grid.SetRow(add, 2); root.Children.Add(add);
        progress = new ProgressBar { Height = 8, Margin = new Thickness(4) }; var run = new Button { Content = "开始批量加密" }; var bottom = new DockPanel(); DockPanel.SetDock(progress, Dock.Bottom); bottom.Children.Add(progress); bottom.Children.Add(run); Grid.SetRow(bottom, 3); root.Children.Add(bottom);
        run.Click += async (_, _) => await Ui.RunBusy(run, async () => { Directory.CreateDirectory(output.Text); progress.Maximum = files.Items.Count; progress.Value = 0; foreach (string path in files.Items.Cast<string>()) { string target = Path.Combine(output.Text, Path.GetFileName(path) + ".pqs"); var r = await ToolRunner.RunAsync(Ui.PqSeal, ["seal", "--recipient", publicKey.Text, path, target]); r.EnsureSuccess(); progress.Value++; } MessageBox.Show(this, "批处理完成。", "FoxOffice"); }); Content = root;
    }
}
