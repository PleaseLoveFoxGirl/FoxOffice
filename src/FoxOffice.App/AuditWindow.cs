using System.Windows;
using System.Windows.Controls;
using FoxOffice.Core;

namespace FoxOffice.App;

public sealed class AuditWindow : Window
{
    public AuditWindow()
    {
        Title = "FoxLedger 可验证审计"; Width = 800; Height = 390; ResizeMode = ResizeMode.NoResize; var form = Ui.Form(7);
        var dir = Ui.Field(form, 0, "日志目录", browse: false); var pub = Ui.Field(form, 1, "可信公钥"); var sec = Ui.Field(form, 2, "签名私钥"); var message = Ui.Field(form, 3, "审计事件", browse: false);
        var pass = new PasswordBox { Margin = new Thickness(4) }; Ui.Place(form, new TextBlock { Text = "私钥密码", Margin = new Thickness(4) }, 4, 0); Ui.Place(form, pass, 4);
        var status = new TextBox { Margin = new Thickness(4), IsReadOnly = true, Height = 65, TextWrapping = TextWrapping.Wrap }; Ui.Place(form, status, 5);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; var init = new Button { Content = "初始化" }; var append = new Button { Content = "签名追加" }; var verify = new Button { Content = "验证" }; buttons.Children.Add(init); buttons.Children.Add(append); buttons.Children.Add(verify); Ui.Place(form, buttons, 6);
        init.Click += async (_, _) => await Ui.RunBusy(init, async () => { var r = await ToolRunner.RunAsync(Ui.FoxLedger, ["init", "--dir", dir.Text, "--public", pub.Text]); r.EnsureSuccess(); status.Text = "日志已初始化。"; });
        append.Click += async (_, _) => await Ui.RunBusy(append, async () => { var r = await ToolRunner.RunAsync(Ui.FoxLedger, ["append", "--dir", dir.Text, "--private", sec.Text, "--payload", message.Text, "--passphrase-fd", "0"], pass.Password + "\n"); pass.Clear(); r.EnsureSuccess(); status.Text = "事件已写入并生成签名检查点。"; });
        verify.Click += async (_, _) => await Ui.RunBusy(verify, async () => { var r = await ToolRunner.RunAsync(Ui.FoxLedger, ["verify", "--dir", dir.Text, "--public", pub.Text]); r.EnsureSuccess(); status.Text = r.StandardOutput.Trim(); }); Content = form;
    }
}
