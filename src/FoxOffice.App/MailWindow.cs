using System.IO;
using System.Windows;
using System.Windows.Controls;
using FoxOffice.Core;
using Microsoft.Win32;

namespace FoxOffice.App;

public sealed class MailWindow : Window
{
    private readonly TextBox host = new(), port = new(), username = new(), from = new(), to = new(), cc = new(), bcc = new(), subject = new(); private readonly PasswordBox password = new(); private readonly ComboBox security = new(); private readonly TextBox body = new() { Height = 120, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; private readonly ListBox attachments = new() { Height = 100 }; private readonly string settingsPath = SmtpSettingsStore.DefaultPath;
    public MailWindow(string? attachment = null)
    {
        Title = "邮件发送"; Width = 850; Height = 800; var settings = SmtpSettingsStore.Load(settingsPath); host.Text = settings.Host; port.Text = settings.Port.ToString(); username.Text = settings.Username; from.Text = settings.From; security.ItemsSource = new[] { "starttls", "ssl", "starttlswhenavailable", "auto" }; security.Text = settings.Security; if (attachment is not null && File.Exists(attachment)) attachments.Items.Add(attachment);
        var grid = new Grid { Margin = new Thickness(8) }; grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition()); for (int i = 0; i < 14; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition());
        Field(grid, 0, "SMTP 主机", host); Field(grid, 1, "端口", port); Field(grid, 2, "安全", security); Field(grid, 3, "账号", username); Field(grid, 4, "密码（不保存）", password); Field(grid, 5, "发件人", from); Field(grid, 6, "收件人", to); Field(grid, 7, "抄送", cc); Field(grid, 8, "密送", bcc); Field(grid, 9, "主题", subject); Field(grid, 10, "正文", body); Field(grid, 11, "附件", attachments);
        var fileButtons = new StackPanel { Orientation = Orientation.Horizontal }; Button add = new() { Content = "添加附件", Margin = new Thickness(4) }, remove = new() { Content = "移除选中", Margin = new Thickness(4) }; fileButtons.Children.Add(add); fileButtons.Children.Add(remove); Ui.Place(grid, fileButtons, 12, 1); add.Click += (_, _) => { var dialog = new OpenFileDialog { Multiselect = true }; if (dialog.ShowDialog(this) == true) foreach (string path in dialog.FileNames) if (!attachments.Items.Contains(path)) attachments.Items.Add(path); }; remove.Click += (_, _) => { foreach (var item in attachments.SelectedItems.Cast<object>().ToArray()) attachments.Items.Remove(item); };
        Button save = new() { Content = "保存非密码配置", Margin = new Thickness(4) }, send = new() { Content = "发送", Margin = new Thickness(4) }; var actions = new StackPanel { Orientation = Orientation.Horizontal }; actions.Children.Add(save); actions.Children.Add(send); Ui.Place(grid, actions, 13, 1); var note = new TextBlock { Text = "默认强制 TLS 和系统证书校验；密码仅用于本次发送。单附件 64 MiB，总计 128 MiB。", Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap }; Ui.Place(grid, note, 14, 1);
        save.Click += (_, _) => { try { SmtpSettingsStore.Save(settingsPath, Settings()); MessageBox.Show(this, "已保存主机、端口、账号和发件人；未保存密码。"); } catch (Exception ex) { Ui.Error(this, ex); } }; send.Click += async (_, _) => await Ui.RunBusy(send, async () => { var draft = new EmailDraft(to.Text, cc.Text, bcc.Text, subject.Text, body.Text, attachments.Items.Cast<string>().ToArray()); var result = await MailSender.SendAsync(Settings(), draft, password.Password); MessageBox.Show(this, $"服务器接受 {result.Accepted} 个收件人；拒绝 {result.RejectedRecipients.Count} 个。\n{string.Join("\n", result.RejectedRecipients)}"); }); Content = new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
    private SmtpSettings Settings() => new(host.Text.Trim(), int.Parse(port.Text), security.Text, username.Text.Trim(), from.Text.Trim(), 60, false);
    private static void Field(Grid grid, int row, string label, Control control) { control.Margin = new Thickness(4); Ui.Place(grid, new TextBlock { Text = label, Margin = new Thickness(4), VerticalAlignment = VerticalAlignment.Top }, row); Ui.Place(grid, control, row, 1); }
}
