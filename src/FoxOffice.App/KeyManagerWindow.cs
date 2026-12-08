using System.Windows;
using System.Windows.Controls;
using FoxOffice.Core;
using Microsoft.Win32;

namespace FoxOffice.App;

public sealed class KeyManagerWindow : Window
{
    public KeyManagerWindow()
    {
        Title = "密钥管理"; Width = 720; Height = 280; ResizeMode = ResizeMode.NoResize; var form = Ui.Form(5);
        var prefix = Ui.Field(form, 0, "密钥文件前缀", browse: false); var browse = new Button { Content = "选择位置" }; browse.Click += (_, _) => { var d = new SaveFileDialog { FileName = "foxoffice-key", Filter = "密钥前缀|*." }; if (d.ShowDialog() == true) prefix.Text = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(d.FileName)!, System.IO.Path.GetFileNameWithoutExtension(d.FileName)); }; Ui.Place(form, browse, 0, 2);
        var pass = new PasswordBox { Margin = new Thickness(4) }; var confirm = new PasswordBox { Margin = new Thickness(4) }; Ui.Place(form, new TextBlock { Text = "密码（至少12位）", Margin = new Thickness(4) }, 1, 0); Ui.Place(form, pass, 1); Ui.Place(form, new TextBlock { Text = "确认密码", Margin = new Thickness(4) }, 2, 0); Ui.Place(form, confirm, 2);
        var note = new TextBlock { Text = "公钥可分享；.sec 私钥必须离线备份。遗忘密码无法恢复。", Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap }; Ui.Place(form, note, 3);
        var generate = new Button { Content = "生成混合后量子密钥对", HorizontalAlignment = HorizontalAlignment.Right }; Ui.Place(form, generate, 4);
        generate.Click += async (_, _) => await Ui.RunBusy(generate, async () => { if (pass.Password != confirm.Password) throw new InvalidOperationException("两次密码不一致。"); var result = await ToolRunner.RunAsync(Ui.PqSeal, ["keygen", "--out-prefix", prefix.Text, "--passphrase-fd", "0"], pass.Password + "\n"); pass.Clear(); confirm.Clear(); result.EnsureSuccess(); MessageBox.Show(this, "密钥已生成。请立即备份私钥。", "FoxOffice"); }); Content = form;
    }
}
