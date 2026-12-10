using System.Security.Cryptography;
using Avalonia.Controls;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class SignaturePage : WorkspacePage
{
    private readonly TextBox prefix = Ui.Field("新密钥前缀");
    private readonly ComboBox algorithm = new() { Items = { "RSA-3072 / PSS / SHA-256", "ECDSA P-256 / SHA-256", "ECDSA P-384 / SHA-384", "Ed25519" }, SelectedIndex = 0 };
    private readonly TextBox keyPassword = Ui.Field("私钥密码（至少 12 UTF-8 字节）", password: true);
    private readonly TextBox keyConfirm = Ui.Field("确认密码", password: true);
    private readonly TextBox input = Ui.Field("待签名／验签／哈希文件");
    private readonly TextBox privateKey = Ui.Field("FOXKEY 加密私钥");
    private readonly TextBox publicKey = Ui.Field("PUBLIC KEY 公钥 PEM");
    private readonly TextBox signature = Ui.Field("签名文件路径");
    private readonly TextBox signPassword = Ui.Field("签名私钥密码", password: true);
    private readonly TextBox certificate = Ui.Field("X.509 证书（DER/PEM）");
    private readonly CheckBox revocation = new() { Content = "在线检查整个证书链吊销状态（可能访问 CA 服务）" };
    private readonly TextBox result = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 175, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public SignaturePage()
    {
        var keys = new StackPanel { Spacing = 10, Children = { Ui.Fields(prefix, algorithm), Ui.Fields(keyPassword, keyConfirm), Ui.Actions(Ui.Button("生成公私钥", Generate, true)) } };
        var files = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(input, Ui.Button("选择文件", async () => input.Text = await PickFile("输入文件") ?? input.Text)),
                Ui.Fields(privateKey, Ui.Button("私钥", async () => privateKey.Text = await PickFile("FOXKEY 私钥", "*.foxkey") ?? privateKey.Text)),
                Ui.Fields(publicKey, Ui.Button("公钥", async () => publicKey.Text = await PickFile("公钥", "*.pem") ?? publicKey.Text)),
                Ui.Fields(signature), Ui.Fields(signPassword),
                Ui.Actions(Ui.Button("分离签名", Sign, true), Ui.Button("验证签名", Verify), Ui.Button("SHA-256", () => Hash(HashAlgorithmName.SHA256)), Ui.Button("SHA-512", () => Hash(HashAlgorithmName.SHA512)))
            }
        };
        var trust = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(certificate, Ui.Button("选择证书", async () => certificate.Text = await PickFile("X.509 证书", "*.cer", "*.crt", "*.pem") ?? certificate.Text)), revocation,
                Ui.Actions(Ui.Button("检查系统信任链", CheckChain, true), Ui.Button("用证书公钥验签", VerifyCertificate)),
                Ui.Text(CertificateTrustReport.Boundary, 12, true)
            }
        };
        InitializePage("签名与可信校验", "RSA-PSS、ECDSA P-256/P-384、Ed25519、流式 SHA-2、X.509 系统根链与 Authenticode 信任分离呈现。", Ui.Scroll(new StackPanel
        {
            Children = { Ui.Card("密钥生成", keys), Ui.Card("文件签名与完整性", files), Ui.Card("证书与可信性", trust), Ui.Card("结果", result) }
        }));
    }

    private async Task Generate()
    {
        string password = keyPassword.Text ?? "", confirm = keyConfirm.Text ?? "";
        try
        {
            if (password != confirm) { Status.Text = "两次密码不一致。"; return; }
            string path = Required(prefix, "密钥前缀"); var selected = (FoxKeyAlgorithm)Math.Max(0, algorithm.SelectedIndex);
            await Execute("正在生成并加密私钥…", async token =>
            {
                var paths = await RunBackground(_ => KeyForge.Generate(path, selected, password), token);
                result.Text = string.Join(Environment.NewLine, paths);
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
            await Execute("正在签名…", async token =>
            {
                await RunBackground(_ => { KeyForge.SignFile(source, key, password, sig); return 0; }, token);
                result.Text = "签名文件：" + sig;
                return "分离签名已写出。";
            });
        }
        finally { ClearSecrets(signPassword); }
    }

    private async Task Verify()
    {
        string source = Required(input, "输入文件"), key = Required(publicKey, "公钥路径"), sig = Required(signature, "签名路径");
        var selected = (FoxKeyAlgorithm)Math.Max(0, algorithm.SelectedIndex);
        await Execute("正在验签…", async token =>
        {
            bool valid = await RunBackground(_ => KeyForge.VerifyFile(source, key, sig, selected), token);
            result.Text = valid ? "签名有效。\n这不等于签名者现实身份可信。" : "签名无效：文件、签名、算法或公钥不匹配。";
            return valid ? "签名有效；请独立确认公钥归属。" : "签名无效。";
        });
    }

    private async Task CheckChain()
    {
        string path = Required(certificate, "证书路径"); bool check = revocation.IsChecked == true;
        await Execute("正在构建系统证书链…", async token =>
        {
            var report = await RunBackground(_ => CertificateTrust.Evaluate(path, check), token);
            result.Text = $"系统链有效：{report.ChainValid}\n主体：{report.Subject}\n签发者：{report.Issuer}\nSHA-256 指纹：{report.ThumbprintSha256}\n有效期（UTC）：{report.NotBeforeUtc:O} — {report.NotAfterUtc:O}\n已请求吊销检查：{check}\n已完成吊销检查：{report.RevocationChecked}\n{string.Join(Environment.NewLine, report.Statuses)}";
            return report.ChainValid ? "系统信任链验证通过；仍需核对业务身份与授权。" : "系统信任链未通过，详见状态。";
        });
    }

    private async Task VerifyCertificate()
    {
        string source = Required(input, "输入文件"), cert = Required(certificate, "证书路径"), sig = Required(signature, "签名路径");
        await Execute("正在使用证书公钥验签…", async token =>
        {
            bool valid = await RunBackground(_ => CertificateTrust.VerifyDetached(source, sig, cert), token);
            result.Text = valid ? "证书公钥验签有效。请另行检查系统链和业务身份。" : "证书公钥验签无效。";
            return valid ? "密码学验签通过。" : "验签失败。";
        });
    }

    private async Task Hash(HashAlgorithmName hash)
    {
        string source = Required(input, "输入文件");
        await Execute("正在流式计算摘要…", async token =>
        {
            string digest = await RunBackground(_ => DocumentSecurity.HashFile(source, hash), token);
            result.Text = hash.Name + Environment.NewLine + digest;
            return "摘要计算完成。";
        });
    }
}
