using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using FoxOffice.Core;
using Microsoft.Win32;

namespace FoxOffice.App;

public sealed class VaultWindow : Window
{
    private readonly TextBox path = new() { Margin = new Thickness(4) }, label = new() { Text = "vault", Margin = new Thickness(4) }, openPath = new() { Margin = new Thickness(4) };
    private readonly PasswordBox password = new() { Margin = new Thickness(4) }, confirmation = new() { Margin = new Thickness(4) }, decoy = new() { Margin = new Thickness(4) }, openPassword = new() { Margin = new Thickness(4) };
    private readonly ComboBox bucket = new() { ItemsSource = new[] { 1, 4, 16 }, SelectedIndex = 0, Margin = new Thickness(4) };
    private readonly ListBox files = new() { MinHeight = 90, Margin = new Thickness(4) }, entries = new() { Margin = new Thickness(4) };
    private readonly DispatcherTimer lockTimer = new() { Interval = TimeSpan.FromMinutes(5) };
    private FoxVault? current;
    public VaultWindow()
    {
        Title = "FoxVault 加密保险库"; Width = 900; Height = 690; var tabs = new TabControl(); tabs.Items.Add(new TabItem { Header = "创建保险库", Content = CreateTab() }); tabs.Items.Add(new TabItem { Header = "解锁与文件管理", Content = OpenTab() }); Content = tabs; lockTimer.Tick += (_, _) => Lock(); Closed += (_, _) => { lockTimer.Stop(); current?.Dispose(); current = null; };
    }
    private UIElement CreateTab()
    {
        var root = new Grid(); root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); root.ColumnDefinitions.Add(new ColumnDefinition()); root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); for (int i = 0; i < 8; i++) root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Field(root, 0, "输出 .foxvault", path, new Button { Content = "位置", Margin = new Thickness(4) }, () => { var d = new SaveFileDialog { Filter = "FoxVault|*.foxvault" }; if (d.ShowDialog() == true) path.Text = d.FileName; }); Field(root, 1, "标签", label); Field(root, 2, "每区大小 MiB", bucket); Field(root, 3, "主密码", password); Field(root, 4, "确认主密码", confirmation); Field(root, 5, "应急诱饵密码（可选）", decoy);
        var add = new Button { Content = "添加文件", Margin = new Thickness(4) }; add.Click += (_, _) => { var d = new OpenFileDialog { Multiselect = true }; if (d.ShowDialog() == true) foreach (string file in d.FileNames) files.Items.Add(file); }; Ui.Place(root, add, 6); Ui.Place(root, files, 6, 1); var create = new Button { Content = "创建双区域保险库（不覆盖）", Margin = new Thickness(4), HorizontalAlignment = HorizontalAlignment.Right }; Ui.Place(root, create, 7, 1);
        create.Click += async (_, _) => await Ui.RunBusy(create, async () => { if (password.Password != confirmation.Password) throw new InvalidOperationException("两次主密码不一致。"); var selected = files.Items.Cast<string>().ToArray(); if (selected.Length == 0) throw new InvalidOperationException("请至少添加一个文件。"); string main = password.Password, alternate = decoy.Password; await Task.Run(() => { var buffers = new List<byte[]>(); try { foreach (string file in selected) buffers.Add(File.ReadAllBytes(file)); var inputs = selected.Select((file, i) => new FoxBlockInput(Path.GetFileName(file), "binary", buffers[i])).ToList(); FoxVault.Create(path.Text, (int)bucket.SelectedItem * 1048576, new FoxVaultProfile(label.Text, main, inputs), alternate.Length == 0 ? null : new FoxVaultProfile("decoy", alternate, [])); } finally { foreach (var buffer in buffers) CryptographicOperations.ZeroMemory(buffer); } }); ClearPasswords(); MessageBox.Show(this, "保险库已创建。两个密码对应独立加密区域；未使用区域同样以随机密文填充。"); }); return root;
    }
    private UIElement OpenTab()
    {
        var root = new Grid { Margin = new Thickness(4) }; root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); root.ColumnDefinitions.Add(new ColumnDefinition()); for (int i = 0; i < 3; i++) root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Field(root, 0, "保险库路径", openPath); Field(root, 1, "解锁密码", openPassword); Button open = new Button { Content = "解锁", Margin = new Thickness(4) }, add = new Button { Content = "加入 / 替换文件", Margin = new Thickness(4) }, export = new Button { Content = "导出明文副本", Margin = new Thickness(4) }, lockNow = new Button { Content = "立即锁定", Margin = new Thickness(4) }; var actions = new StackPanel { Orientation = Orientation.Horizontal }; actions.Children.Add(open); actions.Children.Add(add); actions.Children.Add(export); actions.Children.Add(lockNow); Ui.Place(root, actions, 2, 1); Ui.Place(root, entries, 3, 1); var note = new TextBlock { Text = "解锁后 5 分钟无操作自动锁定；操作会重置计时。此容器不是驱动器挂载，也不提供对存在性的绝对否认。", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) }; Ui.Place(root, note, 4, 1);
        open.Click += async (_, _) => await Ui.RunBusy(open, async () => { string secret = openPassword.Password, file = openPath.Text; Lock(); var next = await Task.Run(() => FoxVault.Open(file, secret)); current = next; Refresh(); openPassword.Clear(); lockTimer.Start(); });
        add.Click += async (_, _) => await Ui.RunBusy(add, async () => { var vault = current ?? throw new InvalidOperationException("请先解锁。"); var d = new OpenFileDialog { Multiselect = true }; if (d.ShowDialog() != true) return; await Task.Run(() => { var list = vault.Entries.Select(entry => new FoxBlockInput(entry.Name, entry.Kind, vault.ReadEntry(entry.Name).ToArray())).ToList(); foreach (string file in d.FileNames) { string name = Path.GetFileName(file); list.RemoveAll(entry => entry.Name == name); list.Add(new FoxBlockInput(name, "binary", File.ReadAllBytes(file))); } vault.ReplaceEntries(vault.Label, list); }); Refresh(); lockTimer.Start(); });
        export.Click += async (_, _) => await Ui.RunBusy(export, async () => { var vault = current ?? throw new InvalidOperationException("请先解锁。"); var d = new OpenFolderDialog(); if (d.ShowDialog() != true) return; await Task.Run(() => { int i = 0; foreach (var entry in vault.Entries) { string safe = string.Concat(Path.GetFileName(entry.Name).Select(c => Path.GetInvalidFileNameChars().Contains(c) || char.IsControl(c) ? '_' : c)); AtomicFiles.WriteAllBytes(Path.Combine(d.FolderName, $"{i++:D3}-{safe}"), vault.ReadEntry(entry.Name).ToArray(), false, false); } }); lockTimer.Start(); MessageBox.Show(this, "明文副本已导出；请自行安全清理。"); }); lockNow.Click += (_, _) => Lock(); return root;
    }
    private void Refresh() { entries.Items.Clear(); if (current is not null) foreach (var entry in current.Entries) entries.Items.Add($"{entry.Name}  |  {entry.Length:N0} bytes  |  {entry.Sha256}"); }
    private void Lock() { lockTimer.Stop(); current?.Dispose(); current = null; entries.Items.Clear(); password.Clear(); confirmation.Clear(); decoy.Clear(); openPassword.Clear(); }
    private void ClearPasswords() { password.Clear(); confirmation.Clear(); decoy.Clear(); }
    private static void Field(Grid grid, int row, string name, Control control, Button? button = null, Action? action = null) { Ui.Place(grid, new TextBlock { Text = name, Margin = new Thickness(4) }, row); Ui.Place(grid, control, row, 1); if (button is not null && action is not null) { button.Click += (_, _) => action(); Ui.Place(grid, button, row, 2); } }
}

public sealed class SearchWindow : Window
{
    private readonly TextBox root = new() { Margin = new Thickness(4) }, query = new() { Margin = new Thickness(4) }, indexPath = new() { Margin = new Thickness(4) }; private readonly ListBox results = new() { Margin = new Thickness(4) };
    public SearchWindow()
    {
        Title = "本地全文检索"; Width = 900; Height = 600; var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition());
        Ui.Place(grid, new TextBlock { Text = "目录", Margin = new Thickness(4) }, 0); Ui.Place(grid, root, 0, 1); Ui.Place(grid, new TextBlock { Text = "查询（空格为 AND）", Margin = new Thickness(4) }, 1); Ui.Place(grid, query, 1, 1); Ui.Place(grid, new TextBlock { Text = "索引文件", Margin = new Thickness(4) }, 2); Ui.Place(grid, indexPath, 2, 1);
        Button search = new Button { Content = "直接检索", Margin = new Thickness(4) }, build = new Button { Content = "建立并保存索引", Margin = new Thickness(4) }, load = new Button { Content = "加载索引检索", Margin = new Thickness(4) }; var actions = new StackPanel { Orientation = Orientation.Horizontal }; actions.Children.Add(search); actions.Children.Add(build); actions.Children.Add(load); Ui.Place(grid, actions, 3, 1); Ui.Place(grid, results, 4, 1);
        search.Click += async (_, _) => await Ui.RunBusy(search, async () => Show(await Task.Run(() => SearchIndex.Build(root.Text).Search(query.Text)))); build.Click += async (_, _) => await Ui.RunBusy(build, async () => { var index = await Task.Run(() => SearchIndex.Build(root.Text)); index.Save(indexPath.Text); Show(index.Search(query.Text)); }); load.Click += async (_, _) => await Ui.RunBusy(load, async () => Show(await Task.Run(() => SearchIndex.Load(indexPath.Text).Search(query.Text)))); Content = grid;
    }
    private void Show(IReadOnlyList<SearchHit> hits) { results.Items.Clear(); foreach (var hit in hits) results.Items.Add(new TextBlock { Text = $"{hit.Path}\n{hit.Snippet}\nSHA-256 {hit.Sha256}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) }); if (hits.Count == 0) results.Items.Add("无匹配结果"); }
}
