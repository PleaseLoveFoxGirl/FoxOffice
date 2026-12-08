using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using FoxOffice.Core;
using Microsoft.Win32;

namespace FoxOffice.App;

public sealed class BlockWindow : Window
{
    private readonly ListBox files = new() { DisplayMemberPath = "Display" }; private readonly Func<EditorTab?>? currentEditor; private FoxBlockDocument? current; private readonly List<byte[]> transientBuffers = [];
    public BlockWindow(IEnumerable<(string Name, string Kind, byte[] Data)> prepared) : this((Func<EditorTab?>?)null) { foreach (var item in prepared) { transientBuffers.Add(item.Data); files.Items.Add(new BlockSource("内存快照：" + item.Name, item.Name, item.Kind, () => item.Data)); } }
    public BlockWindow(Func<EditorTab?>? currentEditor = null)
    {
        this.currentEditor = currentEditor;
        Title = "FoxBlock 泛格式安全块"; Width = 900; Height = 610; var tabs = new TabControl(); tabs.Items.Add(new TabItem { Header = "创建固定尺寸块", Content = CreateTab() }); tabs.Items.Add(new TabItem { Header = "打开 / 验签 / 导出", Content = OpenTab() }); Content = tabs; Closed += (_, _) => { current?.Dispose(); foreach (byte[] buffer in transientBuffers) CryptographicOperations.ZeroMemory(buffer); };
    }
    private UIElement CreateTab()
    {
        var root = new Grid { Margin = new Thickness(12) }; root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Grid.SetRow(files, 0); files.MinHeight = 100; root.Children.Add(files);
        var form = Ui.Form(7); Grid.SetRow(form, 1); root.Children.Add(form); var output = Ui.Field(form, 0, "输出 .foxblock", browse: false); var kind = new ComboBox { Margin = new Thickness(4), ItemsSource = new[] { "unspecified", "word", "spreadsheet", "presentation", "pdf", "binary" }, SelectedIndex = 0 }; Ui.Place(form, new TextBlock { Text = "迟绑定类型提示", Margin = new Thickness(4) }, 1, 0); Ui.Place(form, kind, 1);
        var buckets = new ComboBox { Margin = new Thickness(4), ItemsSource = new[] { 1, 4, 16, 64, 256 }, SelectedIndex = 1 }; Ui.Place(form, new TextBlock { Text = "固定文件大小 MiB", Margin = new Thickness(4) }, 2, 0); Ui.Place(form, buckets, 2); var password = new PasswordBox { Margin = new Thickness(4) }; Ui.Place(form, new TextBlock { Text = "块密码", Margin = new Thickness(4) }, 3, 0); Ui.Place(form, password, 3); var signer = Ui.Field(form, 4, "布局签名私钥（可选）"); var signerPassword = new PasswordBox { Margin = new Thickness(4) }; Ui.Place(form, new TextBlock { Text = "签名私钥密码", Margin = new Thickness(4) }, 5, 0); Ui.Place(form, signerPassword, 5);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; var add = new Button { Content = "添加文件" }; var addCurrent = new Button { Content = "添加当前编辑标签", IsEnabled = currentEditor is not null }; var create = new Button { Content = "加密并落定格式" }; buttons.Children.Add(add); buttons.Children.Add(addCurrent); buttons.Children.Add(create); Ui.Place(form, buttons, 6);
        add.Click += (_, _) => { var d = new OpenFileDialog { Multiselect = true }; if (d.ShowDialog() == true) foreach (string path in d.FileNames) if (!files.Items.Cast<BlockSource>().Any(item => item.Display == path)) files.Items.Add(new BlockSource(path, Path.GetFileName(path), InferKind(path), () => File.ReadAllBytes(path))); };
        addCurrent.Click += (_, _) => { var editor = currentEditor?.Invoke(); if (editor is null) return; string name = editor.Title.EndsWith(" *", StringComparison.Ordinal) ? editor.Title[..^2] : editor.Title; if (!Path.HasExtension(name)) name += editor.Kind switch { EditorKind.Spreadsheet => ".csv", EditorKind.Presentation => ".fodeck", _ => ".txt" }; byte[] content = Encoding.UTF8.GetBytes(editor.GetContent()); files.Items.Add(new BlockSource("内存：" + name, name, editor.Kind.ToString().ToLowerInvariant(), () => content)); };
        create.Click += async (_, _) => await Ui.RunBusy(create, async () => { var selected = files.Items.Cast<BlockSource>().ToArray(); files.Items.Clear(); string blockPassword = password.Password, signingPassword = signerPassword.Password; await Task.Run(() => { RSA? rsa = null; try { if (!string.IsNullOrWhiteSpace(signer.Text)) { rsa = RSA.Create(); rsa.ImportFromEncryptedPem(File.ReadAllText(signer.Text), signingPassword); } var buffers = selected.Select(source => source.Read()).ToList(); try { var inputs = buffers.Select((data, i) => new FoxBlockInput(selected[i].Name, selected[i].Kind, data)).ToList(); FoxBlockDocument.Create(output.Text, blockPassword, (int)buckets.SelectedItem * 1048576, (string)kind.SelectedItem, inputs, rsa); } finally { foreach (byte[] buffer in buffers) CryptographicOperations.ZeroMemory(buffer); } } finally { rsa?.Dispose(); } }); password.Clear(); signerPassword.Clear(); MessageBox.Show(this, "安全块已生成。类型、数量、名称和有效载荷均位于认证加密区域内。"); }); return root;
    }
    private UIElement OpenTab()
    {
        var form = Ui.Form(6); var input = Ui.Field(form, 0, "输入 .foxblock"); var password = new PasswordBox { Margin = new Thickness(4) }; Ui.Place(form, new TextBlock { Text = "块密码", Margin = new Thickness(4) }, 1, 0); Ui.Place(form, password, 1); var publicKey = Ui.Field(form, 2, "布局验签公钥（可选）"); var result = new TextBox { Margin = new Thickness(4), Height = 170, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; Ui.Place(form, result, 3);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; var open = new Button { Content = "解密并检查" }; var export = new Button { Content = "导出全部明文副本" }; buttons.Children.Add(open); buttons.Children.Add(export); Ui.Place(form, buttons, 4); Ui.Place(form, new TextBlock { Text = "布局签名绑定桶大小、相对偏移、4096 对齐、类型提示与内容哈希；不绑定 ASLR 地址或随机填充。", Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap }, 5);
        open.Click += async (_, _) => await Ui.RunBusy(open, async () => { string blockPassword = password.Password; var next = await Task.Run(() => FoxBlockDocument.Open(input.Text, blockPassword)); current?.Dispose(); current = next; string signature = "未提供公钥"; if (!string.IsNullOrWhiteSpace(publicKey.Text)) { using var rsa = RSA.Create(); rsa.ImportFromPem(File.ReadAllText(publicKey.Text)); signature = next.VerifyLayoutSignature(rsa) switch { true => "有效", false => "无效", null => "无布局签名" }; } result.Text = $"固定大小：{next.BucketSize / 1048576} MiB\n迟绑定类型：{next.KindHint}\n布局签名：{signature}\n条目数：{next.Entries.Count}\n\n" + string.Join("\n", next.Entries.Select(e => $"{e.Name} | {e.Kind} | {e.Length} bytes | +0x{e.Offset:X}")); password.Clear(); });
        export.Click += async (_, _) => await Ui.RunBusy(export, async () => { var document = current ?? throw new InvalidOperationException("请先打开安全块。"); var d = new OpenFolderDialog(); if (d.ShowDialog() != true) return; await Task.Run(() => { int index = 0; foreach (var entry in document.Entries) { string safe = string.Concat(Path.GetFileName(entry.Name).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)); AtomicFiles.WriteAllBytes(Path.Combine(d.FolderName, $"{index++:D3}-{safe}"), document.ReadEntry(entry.Name).ToArray(), false, false); } }); MessageBox.Show(this, "明文副本已导出。"); }); return form;
    }
    private sealed record BlockSource(string Display, string Name, string Kind, Func<byte[]> Read);
    private static string InferKind(string path) => Path.GetExtension(path).ToLowerInvariant() switch { ".docx" or ".txt" or ".md" => "word", ".xlsx" or ".csv" => "spreadsheet", ".pptx" or ".fodeck" => "presentation", ".pdf" => "pdf", _ => "binary" };
}
