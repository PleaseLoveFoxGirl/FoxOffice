using System.Security.Cryptography;
using Avalonia.Controls;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class SignaturePage : WorkspacePage
{
    private readonly TextBox prefix = Ui.Field("新 RSA 密钥前缀");
    private readonly TextBox keyPassword = Ui.Field("私钥密码（至少 12 字符）", password: true);
    private readonly TextBox keyConfirm = Ui.Field("确认密码", password: true);
    private readonly TextBox input = Ui.Field("待签名／验签／哈希文件");
    private readonly TextBox privateKey = Ui.Field("加密 PKCS8 私钥 PEM");
    private readonly TextBox publicKey = Ui.Field("RSA 公钥 PEM");
    private readonly TextBox signature = Ui.Field("签名文件路径");
    private readonly TextBox signPassword = Ui.Field("签名私钥密码", password: true);
    private readonly TextBox result = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 150, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public SignaturePage()
    {
        var keys = new StackPanel { Spacing = 10, Children = { Ui.Fields(prefix), Ui.Fields(keyPassword, keyConfirm), Ui.Actions(Ui.Button("生成 RSA-3072 密钥", Generate, true)) } };
        var files = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(input, Ui.Button("选择文件", async () => input.Text = await PickFile("输入文件") ?? input.Text)),
                Ui.Fields(privateKey, Ui.Button("私钥", async () => privateKey.Text = await PickFile("私钥", "*.pem") ?? privateKey.Text)),
                Ui.Fields(publicKey, Ui.Button("公钥", async () => publicKey.Text = await PickFile("公钥", "*.pem") ?? publicKey.Text)),
                Ui.Fields(signature), Ui.Fields(signPassword),
                Ui.Actions(Ui.Button("RSA-PSS 分离签名", Sign, true), Ui.Button("验证签名", Verify), Ui.Button("SHA-256", () => Hash(HashAlgorithmName.SHA256)), Ui.Button("SHA-512", () => Hash(HashAlgorithmName.SHA512)))
            }
        };
        InitializePage("签名与校验", "RSA-3072／SHA-256／PSS 与流式 SHA-2；签名有效只证明给定公钥对应的私钥签名过相同字节。", Ui.Scroll(new StackPanel
        {
            Children = { Ui.Card("密钥生成", keys), Ui.Card("文件操作", files), Ui.Card("结果与信任边界", new StackPanel { Spacing = 8, Children = { result, Ui.Text("不自动验证证书链、现实身份、时间戳或系统信任库。", 12, true) } }) }
        }));
    }

    private async Task Generate()
    {
        string password = keyPassword.Text ?? "", confirm = keyConfirm.Text ?? "";
        try
        {
            if (password != confirm) { Status.Text = "两次密码不一致。"; return; }
            string path = Required(prefix, "密钥前缀");
            await Execute("正在生成 RSA-3072 密钥并加密私钥…", async token =>
            {
                await RunBackground(_ => { DocumentSecurity.GenerateSigningKeys(path, password); return 0; }, token);
                result.Text = path + ".private.pem\n" + path + ".public.pem";
                return "密钥已生成；现有文件未覆盖。";
            });
        }
        finally { ClearSecrets(keyPassword, keyConfirm); }
    }

    private async Task Sign()
    {
        string password = signPassword.Text ?? "";
        try
        {
            string source = Required(input, "输入文件"), key = Required(privateKey, "私钥路径"), sig = Required(signature, "签名输出路径");
            await Execute("正在流式签名…", async token =>
            {
                await RunBackground(_ =>
                {
                    string pem = AtomicFiles.ReadAllText(key, 1024 * 1024);
                    DocumentSecurity.SignFile(source, pem, password, sig);
                    return 0;
                }, token);
                result.Text = "签名文件：" + sig;
                return "RSA-PSS／SHA-256 签名已写出。";
            });
        }
        finally { ClearSecrets(signPassword); }
    }

    private async Task Verify()
    {
        string source = Required(input, "输入文件"), key = Required(publicKey, "公钥路径"), sig = Required(signature, "签名路径");
        await Execute("正在验签…", async token =>
        {
            bool valid = await RunBackground(_ => DocumentSecurity.VerifyFile(source, AtomicFiles.ReadAllText(key, 1024 * 1024), sig), token);
            result.Text = valid ? "签名有效。\n这不等于签名者现实身份可信。" : "签名无效：文件、签名或公钥不匹配。";
            return valid ? "签名有效；请独立确认公钥归属。" : "签名无效。";
        });
    }

    private async Task Hash(HashAlgorithmName algorithm)
    {
        string source = Required(input, "输入文件");
        await Execute("正在流式计算摘要…", async token =>
        {
            string digest = await RunBackground(_ => DocumentSecurity.HashFile(source, algorithm), token);
            result.Text = algorithm.Name + Environment.NewLine + digest;
            return "摘要计算完成。";
        });
    }
}
