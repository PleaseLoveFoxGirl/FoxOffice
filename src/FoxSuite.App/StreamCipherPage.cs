using Avalonia.Controls;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class StreamCipherPage : WorkspacePage
{
    private readonly TextBox input = Ui.Field("输入文件");
    private readonly TextBox output = Ui.Field("新输出文件（拒绝覆盖）");
    private readonly TextBox password = Ui.Field("密码（12–1024 UTF-8 字节）", password: true);
    private readonly TextBox confirm = Ui.Field("加密时确认密码", password: true);
    private readonly ComboBox chunk = new() { Items = { "64 KiB", "1 MiB（默认）", "4 MiB", "16 MiB" }, SelectedIndex = 1 };
    private readonly ProgressBar progress = new() { Minimum = 0, Maximum = 100, ShowProgressText = true };
    private readonly TextBox result = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 130, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public StreamCipherPage()
    {
        var body = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                Ui.Fields(input, Ui.Button("选择输入", async () => input.Text = await PickFile("输入文件") ?? input.Text)),
                Ui.Fields(output, Ui.Button("选择输出", async () => output.Text = await PickSave("FOXENC2 输出", "data.foxenc2") ?? output.Text)),
                Ui.Fields(password, confirm), chunk,
                Ui.Actions(Ui.Button("流式加密", Encrypt, true), Ui.Button("流式解密并验证", Decrypt)), progress, result,
                Ui.Text("FOXENC2：固定 64 字节头、PBKDF2-HMAC-SHA256 600k、AES-256-GCM 分块。每个块认证完整头、序号、结束标志和明文长度；解密验证全部完成前不提交输出。", 12, true)
            }
        };
        InitializePage("流式加解密", "面向大文件的认证加密二进制流；默认不覆盖，密码不进入命令行或日志。", Ui.Card("FOXENC2", body));
    }

    private async Task Encrypt()
    {
        string secret = password.Text ?? "", check = confirm.Text ?? "";
        try
        {
            if (secret != check) { Status.Text = "两次密码不一致。"; return; }
            string source = Required(input, "输入文件"), target = Required(output, "输出文件");
            int size = new[] { 64 * 1024, 1024 * 1024, 4 * 1024 * 1024, 16 * 1024 * 1024 }[Math.Max(0, chunk.SelectedIndex)];
            progress.Value = 0;
            await Execute("正在分块加密…", async token =>
            {
                long length = new FileInfo(source).Length;
                var reporter = new Progress<long>(done => progress.Value = length == 0 ? 100 : Math.Min(100, done * 100d / length));
                await FoxStreamCipher.EncryptFileAsync(source, target, secret, size, reporter, token);
                result.Text = "密文：" + target;
                progress.Value = 100;
                return "FOXENC2 加密完成。";
            });
        }
        finally { ClearSecrets(password, confirm); }
    }

    private async Task Decrypt()
    {
        string secret = password.Text ?? "";
        try
        {
            string source = Required(input, "输入文件"), target = Required(output, "输出文件");
            progress.Value = 0;
            await Execute("正在验证并解密…", async token =>
            {
                progress.IsIndeterminate = true;
                try { await FoxStreamCipher.DecryptFileAsync(source, target, secret, null, token); }
                finally { progress.IsIndeterminate = false; }
                result.Text = "已验证明文：" + target;
                progress.Value = 100;
                return "全部密文块、结束标志和尾部布局验证通过。";
            });
        }
        finally { ClearSecrets(password, confirm); }
    }
}
