using System.Windows;
using System.Windows.Controls;
using FoxOffice.Core;

namespace FoxOffice.App;

public sealed class CryptoWindow : Window
{
    private readonly TextBox publicKey, secretKey, input, output; private readonly PasswordBox password;
    public CryptoWindow()
    {
        Title = "PQSeal 加密 / 解密"; Width = 760; Height = 330; ResizeMode = ResizeMode.NoResize;
        var form = Ui.Form(6); publicKey = Ui.Field(form, 0, "接收者公钥"); secretKey = Ui.Field(form, 1, "私钥（解密）"); input = Ui.Field(form, 2, "输入文件"); output = Ui.Field(form, 3, "输出文件", browse: false);
        password = new PasswordBox { Margin = new Thickness(4) }; password.PasswordChar = '●'; Ui.Place(form, password, 4); Ui.Place(form, new TextBlock { Text = "私钥密码", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) }, 4, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; var encrypt = new Button { Content = "加密" }; var decrypt = new Button { Content = "解密" }; buttons.Children.Add(encrypt); buttons.Children.Add(decrypt); Ui.Place(form, buttons, 5);
        encrypt.Click += async (_, _) => await Ui.RunBusy(encrypt, async () => { var result = await ToolRunner.RunAsync(Ui.PqSeal, ["seal", "--recipient", publicKey.Text, input.Text, output.Text]); result.EnsureSuccess(); MessageBox.Show(this, "加密完成。", "FoxOffice"); });
        decrypt.Click += async (_, _) => await Ui.RunBusy(decrypt, async () => { var result = await ToolRunner.RunAsync(Ui.PqSeal, ["open", "--identity", secretKey.Text, "--passphrase-fd", "0", input.Text, output.Text], password.Password + "\n"); result.EnsureSuccess(); password.Clear(); MessageBox.Show(this, "解密完成。", "FoxOffice"); });
        Content = form;
    }
}
