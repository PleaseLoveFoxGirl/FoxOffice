using Avalonia.Controls;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class LedgerPage : WorkspacePage
{
    private readonly TextBox prefix = Ui.Field("新账本密钥前缀");
    private readonly TextBox keyPassword = Ui.Field("私钥密码（至少 12 字节）", password: true);
    private readonly TextBox keyConfirm = Ui.Field("确认私钥密码", password: true);
    private readonly TextBox directory = Ui.Field("账本目录");
    private readonly TextBox publicKey = Ui.Field("Ed25519 .pub");
    private readonly TextBox privateKey = Ui.Field("加密 .sec");
    private readonly TextBox password = Ui.Field("追加／签名私钥密码", password: true);
    private readonly TextBox message = Ui.Field("追加记录文本（不是密码）");
    private readonly TextBox proof = Ui.Field("证明 JSON 路径");
    private readonly TextBox oldCheckpoint = Ui.Field("旧检查点 JSON");
    private readonly TextBox index = Ui.Field("记录索引", "0");
    private readonly TextBox result = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 180, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public LedgerPage()
    {
        var keys = new StackPanel { Spacing = 10, Children = { Ui.Fields(prefix), Ui.Fields(keyPassword, keyConfirm), Ui.Actions(Ui.Button("生成 Ed25519 密钥", Keygen, true)) } };
        var log = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(directory, Ui.Button("目录", async () => directory.Text = await PickFolder("账本目录") ?? directory.Text)),
                Ui.Fields(publicKey, Ui.Button("公钥", async () => publicKey.Text = await PickFile("账本公钥", "*.pub") ?? publicKey.Text)),
                Ui.Fields(privateKey, Ui.Button("私钥", async () => privateKey.Text = await PickFile("账本私钥", "*.sec") ?? privateKey.Text)),
                Ui.Fields(message), Ui.Fields(password),
                Ui.Actions(Ui.Button("初始化账本", Init), Ui.Button("追加并签名", Append, true), Ui.Button("重签检查点", Sign), Ui.Button("验证账本", Verify))
            }
        };
        var proofs = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(proof, oldCheckpoint, index),
                Ui.Actions(Ui.Button("导出当前检查点", Checkpoint), Ui.Button("生成包含证明", Prove), Ui.Button("验证包含证明", VerifyProof),
                    Ui.Button("生成一致性证明", Consistency), Ui.Button("验证一致性证明", VerifyConsistency))
            }
        };
        InitializePage("审计账本", "哈希链、Ed25519 签名检查点、Merkle 包含与一致性证明；验证需使用独立信任的公钥。", Ui.Scroll(new StackPanel
        {
            Children = { Ui.Card("密钥", keys), Ui.Card("账本", log), Ui.Card("证明", proofs), Ui.Card("工具输出", result) }
        }));
    }

    private static string Tool() => ToolLocator.Find("foxledger") ??
        throw new FileNotFoundException("未找到 foxledger。请先构建 components/FoxLedger，并将二进制放入 tools/ 或设置 FOXSUITE_TOOLS。");

    private async Task Run(IEnumerable<string> arguments, string? standardInput = null, string? success = null)
    {
        await Execute("正在运行 FoxLedger…", async token =>
        {
            var run = await ToolRunner.RunAsync(Tool(), arguments, standardInput, token);
            run.EnsureSuccess();
            result.Text = run.StandardOutput;
            return success ?? "FoxLedger 操作完成。";
        });
    }

    private async Task Keygen()
    {
        string pass = keyPassword.Text ?? "", confirm = keyConfirm.Text ?? "";
        try
        {
            if (pass != confirm) { Status.Text = "两次密码不一致。"; return; }
            string path = Required(prefix, "密钥前缀");
            await Run(["keygen", "--prefix", path], pass + "\n" + pass + "\n", "账本密钥已生成；未覆盖现有密钥。");
        }
        finally { ClearSecrets(keyPassword, keyConfirm); }
    }

    private Task Init() => Run(["init", "--dir", Required(directory, "账本目录"), "--public", Required(publicKey, "公钥")], success: "账本已初始化。");

    private async Task Append()
    {
        string pass = password.Text ?? "";
        try { await Run(["append", "--dir", Required(directory, "账本目录"), "--private", Required(privateKey, "私钥"), "--message", Required(message, "记录文本")], pass + "\n", "记录已追加并签名。"); }
        finally { ClearSecrets(password); }
    }

    private async Task Sign()
    {
        string pass = password.Text ?? "";
        try { await Run(["sign", "--dir", Required(directory, "账本目录"), "--private", Required(privateKey, "私钥")], pass + "\n", "检查点已签名。"); }
        finally { ClearSecrets(password); }
    }

    private Task Verify() => Run(["verify", "--dir", Required(directory, "账本目录"), "--public", Required(publicKey, "公钥")], success: "账本、检查点与信任公钥验证完成。");
    private Task Checkpoint() => Run(["checkpoint", "--dir", Required(directory, "账本目录"), "--out", Required(proof, "检查点输出")], success: "检查点已导出。");

    private Task Prove()
    {
        if (!ulong.TryParse(index.Text, out ulong value)) throw new ArgumentException("记录索引无效。");
        return Run(["prove", "--dir", Required(directory, "账本目录"), "--public", Required(publicKey, "公钥"), "--index", value.ToString(), "--out", Required(proof, "证明输出")], success: "包含证明已生成。");
    }

    private Task VerifyProof() => Run(["verify-proof", "--proof", Required(proof, "证明路径"), "--public", Required(publicKey, "公钥")], success: "包含证明与检查点签名有效。");

    private Task Consistency() => Run(["consistency", "--dir", Required(directory, "账本目录"), "--public", Required(publicKey, "公钥"), "--old", Required(oldCheckpoint, "旧检查点"), "--out", Required(proof, "证明输出")], success: "一致性证明已生成。");

    private Task VerifyConsistency() => Run(["verify-consistency", "--proof", Required(proof, "证明路径"), "--public", Required(publicKey, "公钥")], success: "一致性证明有效。");
}
