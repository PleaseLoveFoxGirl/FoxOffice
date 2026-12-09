using Avalonia.Controls;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class PqSealPage : WorkspacePage
{
    private readonly TextBox prefix = Ui.Field("新密钥前缀，例如 alice");
    private readonly TextBox keyPassword = Ui.Field("私钥密码", password: true);
    private readonly TextBox keyConfirm = Ui.Field("确认私钥密码", password: true);
    private readonly TextBox recipient = Ui.Field("接收者 .pub");
    private readonly TextBox sealInput = Ui.Field("待封装文件");
    private readonly TextBox sealOutput = Ui.Field("新密文输出");
    private readonly TextBox identity = Ui.Field("身份私钥 .sec");
    private readonly TextBox openInput = Ui.Field("PQSeal 密文");
    private readonly TextBox openOutput = Ui.Field("新明文输出");
    private readonly TextBox openPassword = Ui.Field("私钥密码", password: true);
    private readonly TextBox result = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 120, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public PqSealPage()
    {
        var keys = new StackPanel
        {
            Spacing = 10,
            Children = { Ui.Fields(prefix), Ui.Fields(keyPassword, keyConfirm), Ui.Actions(Ui.Button("生成混合密钥对", Keygen, true)) }
        };
        var seal = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(recipient, Ui.Button("公钥", async () => recipient.Text = await PickFile("PQSeal 公钥", "*.pub") ?? recipient.Text)),
                Ui.Fields(sealInput, Ui.Button("输入", ChooseSealInput)), Ui.Fields(sealOutput),
                Ui.Actions(Ui.Button("封装为新文件", Seal, true))
            }
        };
        var open = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(identity, Ui.Button("私钥", async () => identity.Text = await PickFile("PQSeal 私钥", "*.sec") ?? identity.Text)),
                Ui.Fields(openInput, Ui.Button("密文", ChooseOpenInput)), Ui.Fields(openOutput), Ui.Fields(openPassword),
                Ui.Actions(Ui.Button("解封为新文件", Open, true))
            }
        };
        InitializePage("PQSeal", "X25519＋ML-KEM-768 混合密钥建立、HKDF-SHA256、AES-256-GCM 分块加密；调用随包工具，不在 C# 中重写算法。", Ui.Scroll(new StackPanel
        {
            Children = { Ui.Card("密钥生成", keys), Ui.Card("封装", seal), Ui.Card("解封", open), Ui.Card("工具输出", result) }
        }));
    }

    private async Task ChooseSealInput()
    {
        string? path = await PickFile("待封装文件");
        if (path is null) return;
        sealInput.Text = path; sealOutput.Text = Ui.NewPath(path, "", ".pqseal");
    }

    private async Task ChooseOpenInput()
    {
        string? path = await PickFile("PQSeal 密文", "*.pqseal");
        if (path is null) return;
        openInput.Text = path; openOutput.Text = Ui.NewPath(path, ".restored", "");
    }

    private static string Tool() => ToolLocator.Find("pqseal") ??
        throw new FileNotFoundException("未找到 pqseal。请先构建 components/PQSeal，并将二进制放入 tools/ 或设置 FOXSUITE_TOOLS。");

    private async Task Keygen()
    {
        string password = keyPassword.Text ?? "", confirm = keyConfirm.Text ?? "";
        try
        {
            if (password != confirm) { Status.Text = "两次密码不一致。"; return; }
            string path = Required(prefix, "密钥前缀");
            await Execute("正在生成 PQSeal 密钥…", async token =>
            {
                var run = await ToolRunner.RunAsync(Tool(), ["keygen", "--out-prefix", path, "--passphrase-fd", "0"], password + "\n", token);
                run.EnsureSuccess();
                if (!File.Exists(path + ".pub") || !File.Exists(path + ".sec")) throw new IOException("工具成功退出但密钥文件不完整。");
                result.Text = run.StandardOutput;
                return "密钥已生成；私钥由密码保护，输出未覆盖。";
            });
        }
        finally { ClearSecrets(keyPassword, keyConfirm); }
    }

    private async Task Seal()
    {
        string pub = Required(recipient, "接收者公钥"), source = Required(sealInput, "输入文件"), target = Required(sealOutput, "密文输出");
        await Execute("正在混合封装文件…", async token =>
        {
            var run = await ToolRunner.RunAsync(Tool(), ["seal", "--recipient", pub, source, target], null, token);
            run.EnsureSuccess();
            if (!File.Exists(target)) throw new IOException("工具成功退出但没有生成输出。");
            result.Text = run.StandardOutput;
            return "已封装：" + target;
        });
    }

    private async Task Open()
    {
        string password = openPassword.Text ?? "";
        try
        {
            string key = Required(identity, "身份私钥"), source = Required(openInput, "密文"), target = Required(openOutput, "明文输出");
            await Execute("正在解封并验证分块…", async token =>
            {
                var run = await ToolRunner.RunAsync(Tool(), ["open", "--identity", key, "--passphrase-fd", "0", source, target], password + "\n", token);
                run.EnsureSuccess();
                if (!File.Exists(target)) throw new IOException("工具成功退出但没有生成输出。");
                result.Text = run.StandardOutput;
                return "认证解封完成：" + target;
            });
        }
        finally { ClearSecrets(openPassword); }
    }
}
