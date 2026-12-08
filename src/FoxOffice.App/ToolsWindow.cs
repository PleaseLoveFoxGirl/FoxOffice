using System.Windows;
using System.Windows.Controls;
using FoxOffice.Core;
using Microsoft.Win32;

namespace FoxOffice.App;

public sealed class ToolsWindow : Window
{
    public ToolsWindow(int selected = 0)
    {
        Title = "文档工具中心"; Width = 850; Height = 440; var tabs = new TabControl(); tabs.Items.Add(new TabItem { Header = "数字签名", Content = SignatureTab() }); tabs.Items.Add(new TabItem { Header = "完整性校验", Content = HashTab() }); tabs.Items.Add(new TabItem { Header = "元数据清理", Content = MetadataTab() }); tabs.Items.Add(new TabItem { Header = "格式转换", Content = ConvertTab() }); tabs.SelectedIndex = selected; Content = tabs;
    }
    private static Button Action(StackPanel panel, string text) { var b = new Button { Content = text }; panel.Children.Add(b); return b; }
    private UIElement SignatureTab()
    {
        var f = Ui.Form(7); var input = Ui.Field(f, 0, "文件"); var pub = Ui.Field(f, 1, "公钥 PEM"); var priv = Ui.Field(f, 2, "私钥 PEM"); var sig = Ui.Field(f, 3, "签名文件"); var prefix = Ui.Field(f, 4, "新密钥前缀", browse: false); var pass = new PasswordBox { Margin = new Thickness(4) }; Ui.Place(f, new TextBlock { Text = "私钥密码", Margin = new Thickness(4) }, 5, 0); Ui.Place(f, pass, 5); var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; Ui.Place(f, actions, 6);
        var generate = Action(actions, "生成 RSA-3072 密钥"); var sign = Action(actions, "签名"); var verify = Action(actions, "验证");
        generate.Click += async (_, _) => await Ui.RunBusy(generate, async () => { await Task.Run(() => DocumentSecurity.GenerateSigningKeys(prefix.Text, pass.Password)); pass.Clear(); MessageBox.Show(this, "签名密钥已生成。"); });
        sign.Click += async (_, _) => await Ui.RunBusy(sign, async () => { await Task.Run(() => DocumentSecurity.SignFile(input.Text, System.IO.File.ReadAllText(priv.Text), pass.Password, sig.Text)); pass.Clear(); MessageBox.Show(this, "签名完成。"); });
        verify.Click += async (_, _) => await Ui.RunBusy(verify, async () => { bool valid = await Task.Run(() => DocumentSecurity.VerifyFile(input.Text, System.IO.File.ReadAllText(pub.Text), sig.Text)); MessageBox.Show(this, valid ? "签名有效，文件与公钥匹配。" : "签名无效或文件已改变。", "验证结果", MessageBoxButton.OK, valid ? MessageBoxImage.Information : MessageBoxImage.Warning); }); return f;
    }
    private UIElement HashTab()
    {
        var f = Ui.Form(5); var input = Ui.Field(f, 0, "文件"); var algorithm = new ComboBox { Margin = new Thickness(4), ItemsSource = new[] { "SHA-256", "SHA-512" }, SelectedIndex = 0 }; Ui.Place(f, new TextBlock { Text = "算法", Margin = new Thickness(4) }, 1, 0); Ui.Place(f, algorithm, 1); var actual = Ui.Field(f, 2, "计算结果", browse: false); var expected = Ui.Field(f, 3, "期望校验值", browse: false); var compute = new Button { Content = "计算并校验", HorizontalAlignment = HorizontalAlignment.Right }; Ui.Place(f, compute, 4);
        compute.Click += async (_, _) => await Ui.RunBusy(compute, async () => { var name = algorithm.SelectedIndex == 0 ? System.Security.Cryptography.HashAlgorithmName.SHA256 : System.Security.Cryptography.HashAlgorithmName.SHA512; string hash = await Task.Run(() => DocumentSecurity.HashFile(input.Text, name)); actual.Text = hash; if (!string.IsNullOrWhiteSpace(expected.Text)) MessageBox.Show(this, string.Equals(hash, expected.Text.Trim(), StringComparison.OrdinalIgnoreCase) ? "校验一致。" : "校验不一致。", "文件校验"); }); return f;
    }
    private UIElement MetadataTab()
    {
        var f = Ui.Form(4); var input = Ui.Field(f, 0, "DOCX/XLSX/PPTX"); var output = Ui.Field(f, 1, "清理后文件", browse: false); Ui.Place(f, new TextBlock { Text = "移除包属性与自定义属性；不会承诺清除图片、批注或修订中的全部隐私。", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) }, 2); var clean = new Button { Content = "创建清理副本", HorizontalAlignment = HorizontalAlignment.Right }; Ui.Place(f, clean, 3); clean.Click += async (_, _) => await Ui.RunBusy(clean, async () => { await Task.Run(() => DocumentSecurity.CleanMetadata(input.Text, output.Text)); MessageBox.Show(this, "清理副本已创建。"); }); return f;
    }
    private UIElement ConvertTab()
    {
        var f = Ui.Form(4); var input = Ui.Field(f, 0, "输入文件"); var output = Ui.Field(f, 1, "输出文件", browse: false); Ui.Place(f, new TextBlock { Text = "支持 TXT ↔ DOCX、CSV ↔ XLSX。转换只保留文本与单元格值，不保留复杂排版或公式。", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) }, 2); var convert = new Button { Content = "转换", HorizontalAlignment = HorizontalAlignment.Right }; Ui.Place(f, convert, 3); convert.Click += async (_, _) => await Ui.RunBusy(convert, async () => { await Task.Run(() => Convert(input.Text, output.Text)); MessageBox.Show(this, "转换完成。"); }); return f;
    }
    private static void Convert(string input, string output)
    {
        string source = System.IO.Path.GetExtension(input).ToLowerInvariant(), target = System.IO.Path.GetExtension(output).ToLowerInvariant();
        if (source is ".txt" or ".md" && target == ".docx") OpenXmlDocuments.WriteWord(output, AtomicFiles.ReadAllText(input)); else if (source == ".docx" && target == ".txt") AtomicFiles.WriteAllText(output, OpenXmlDocuments.ReadWord(input)); else if (source == ".csv" && target == ".xlsx") OpenXmlDocuments.WriteSheet(output, Csv.Parse(AtomicFiles.ReadAllText(input)).Select(r => (IReadOnlyList<string>)r)); else if (source == ".xlsx" && target == ".csv") AtomicFiles.WriteAllText(output, Csv.Serialize(OpenXmlDocuments.ReadSheet(input))); else throw new NotSupportedException("不支持的转换组合。");
    }
}
