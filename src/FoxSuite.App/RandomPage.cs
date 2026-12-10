using Avalonia.Controls;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class RandomPage : WorkspacePage
{
    private readonly TextBox byteCount = Ui.Field("随机字节数（1–1048576）", "32");
    private readonly ComboBox encoding = new() { Items = { "Hex", "Base32", "Base64", "Base64Url", "Base128（FOX-B128/7 的 HEX）" }, SelectedIndex = 1 };
    private readonly TextBox passwordLength = Ui.Field("密码长度", "20");
    private readonly ComboBox profile = new() { Items = { "可读且排除易混字符", "完整 ASCII 可打印字符", "纯数字 PIN" }, SelectedIndex = 0 };
    private readonly TextBox output = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 145, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBox keyPrefix = Ui.Field("新密钥文件前缀");
    private readonly ComboBox keyAlgorithm = new() { Items = { "RSA-3072", "ECDSA P-256", "ECDSA P-384", "Ed25519", "Twofish-256（对称密钥）" }, SelectedIndex = 0 };
    private readonly TextBox keyPassword = Ui.Field("私钥密码（12–1024 UTF-8 字节）", password: true);
    private readonly TextBox keyConfirm = Ui.Field("确认私钥密码", password: true);

    public RandomPage()
    {
        var random = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Text(PhysicalEntropy.DescribeSource() + "。RDRAND 只与 OS CSPRNG 混合，不单独作为密钥来源，也不冒充物理熵认证。", 12, true),
                Ui.Fields(byteCount, encoding), Ui.Fields(passwordLength, profile),
                Ui.Actions(Ui.Button("生成随机数据／密钥块", GenerateBytes, true), Ui.Button("生成随机密码", GeneratePassword), Ui.Button("生成 UUID v4", GenerateUuid), Ui.Button("清空显示", () => { output.Clear(); return Task.CompletedTask; }))
            }
        };
        var keys = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(keyPrefix, keyAlgorithm), Ui.Fields(keyPassword, keyConfirm),
                Ui.Actions(Ui.Button("生成并加密保存密钥", GenerateKeys, true)),
                Ui.Text("RSA／ECDSA／Ed25519 生成公私钥；Twofish 仅生成 256 位对称密钥。私钥统一使用 PBKDF2-HMAC-SHA256 600k + AES-256-GCM 的 FOXKEY 封装，现有文件不覆盖。", 12, true)
            }
        };
        var result = new StackPanel { Spacing = 10, Children = { output, Ui.Actions(Ui.Button("将显示结果保存到新文本文件", SaveOutput)) } };
        InitializePage("随机与密钥", "操作系统加密随机源，可选硬件 RDRAND 混合；Base32/Base64/Base64Url、FOX-B128/7、密码、UUID、随机密钥块与标准公私钥。", Ui.Scroll(new StackPanel
        {
            Children = { Ui.Card("真随机生成", random), Ui.Card("公私钥与对称密钥", keys), Ui.Card("结果", result) }
        }));
    }

    private async Task GenerateBytes()
    {
        int count = int.Parse(Required(byteCount, "随机字节数"));
        if (count is < 1 or > 1024 * 1024) throw new ArgumentException("界面单次生成上限为 1 MiB。");
        var format = (RandomTextEncoding)Math.Max(0, encoding.SelectedIndex);
        await Execute("正在从系统随机源生成…", async token =>
        {
            var batch = await RunBackground(_ => PhysicalEntropy.Generate(count), token);
            string text = RandomForge.Encode(batch.Bytes, format);
            output.Text = $"来源：{batch.Source}\n硬件混合：{batch.HardwareMixed}\n编码：{format}\n{text}";
            return $"已生成 {count:N0} 字节随机数据。";
        });
    }

    private async Task GeneratePassword()
    {
        int length = int.Parse(Required(passwordLength, "密码长度"));
        var selected = (PasswordProfile)Math.Max(0, profile.SelectedIndex);
        await Execute("正在生成密码…", async token =>
        {
            string password = await RunBackground(_ => RandomForge.GeneratePassword(length, selected), token);
            output.Text = password;
            return "密码已生成；不会自动写入磁盘或日志。";
        });
    }

    private Task GenerateUuid()
    {
        output.Text = RandomForge.NewUuidV4().ToString("D");
        Status.Text = "UUID v4 已生成（版本 4，RFC 变体）。";
        return Task.CompletedTask;
    }

    private async Task GenerateKeys()
    {
        string password = keyPassword.Text ?? "", confirm = keyConfirm.Text ?? "";
        try
        {
            if (password != confirm) { Status.Text = "两次密码不一致。"; return; }
            string prefix = Required(keyPrefix, "密钥前缀");
            var algorithm = (FoxKeyAlgorithm)Math.Max(0, keyAlgorithm.SelectedIndex);
            await Execute("正在生成密钥并加密私钥…", async token =>
            {
                var paths = await RunBackground(_ => KeyForge.Generate(prefix, algorithm, password), token);
                output.Text = string.Join(Environment.NewLine, paths);
                return "密钥已生成；私钥已加密，现有文件未覆盖。";
            });
        }
        finally { ClearSecrets(keyPassword, keyConfirm); }
    }

    private async Task SaveOutput()
    {
        if (string.IsNullOrEmpty(output.Text)) { Status.Text = "没有可保存的结果。"; return; }
        string? path = await PickSave("保存生成结果", "fox-random.txt", "txt");
        if (path is null) return;
        string content = output.Text;
        await Execute("正在保存结果…", async token =>
        {
            await RunBackground(_ => { AtomicFiles.WriteAllText(path, content, false, false); return 0; }, token);
            return "结果已保存：" + path;
        });
    }
}
