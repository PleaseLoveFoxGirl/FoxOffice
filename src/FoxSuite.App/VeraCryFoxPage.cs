using Avalonia.Controls;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class VeraCryFoxPage : WorkspacePage
{
    private readonly TextBox createOutput = Ui.Field("新 .vcfvolume 路径");
    private readonly TextBox createPassword = Ui.Field("卷密码", password: true);
    private readonly TextBox createConfirm = Ui.Field("确认卷密码", password: true);
    private readonly TextBox createList = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 60 };
    private IReadOnlyList<string> createFiles = [];
    private readonly TextBox openInput = Ui.Field("待挂载到面板的 .vcfvolume");
    private readonly TextBox openPassword = Ui.Field("卷密码", password: true);
    private readonly TextBox extractDirectory = Ui.Field("提取目录");
    private readonly TextBox addOutput = Ui.Field("添加文件后的新卷路径");
    private IReadOnlyList<string> addFiles = [];
    private readonly TextBox result = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 210, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public VeraCryFoxPage()
    {
        var engine = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Text($"原生引擎：{(LifoxEngine.IsAvailable ? "已加载，版本 " + LifoxEngine.Version : "不可用")}"),
                Ui.Actions(Ui.Button("运行 Lifox 原生自检", SelfTest, true)),
                Ui.Text("VeraCryFox 卷使用其 Lifox ChaCha20-Poly1305 研究引擎，属于容器级面板挂载，不是 VeraCrypt 驱动器或操作系统文件系统；未经独立安全审计。", 12, true)
            }
        };
        var create = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(createOutput, Ui.Button("选择输出", async () => createOutput.Text = await PickSave("VeraCryFox 卷", "research.vcfvolume") ?? createOutput.Text)),
                Ui.Actions(Ui.Button("选择初始文件（可为空）", ChooseCreate)), createList,
                Ui.Fields(createPassword, createConfirm), Ui.Actions(Ui.Button("创建研究加密卷", Create, true))
            }
        };
        var open = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(openInput, Ui.Button("选择卷", async () => openInput.Text = await PickFile("VeraCryFox 卷", "*.vcfvolume") ?? openInput.Text)),
                Ui.Fields(openPassword), Ui.Fields(extractDirectory, Ui.Button("提取目录", async () => extractDirectory.Text = await PickFolder("提取目录") ?? extractDirectory.Text)),
                Ui.Actions(Ui.Button("挂载到面板并验证清单", Open, true), Ui.Button("提取全部到新文件", Extract)),
                Ui.Actions(Ui.Button("选择要添加的文件", ChooseAdd)), Ui.Fields(addOutput), Ui.Actions(Ui.Button("添加文件并写新卷", Add))
            }
        };
        InitializePage("VeraCryFox", "融合原始 Lifox C 引擎与加密卷面板：创建、面板挂载、清单验证、文件导入与导出。", Ui.Scroll(new StackPanel
        {
            Children = { Ui.Card("引擎与边界", engine), Ui.Card("创建卷", create), Ui.Card("挂载与文件进出", open), Ui.Card("卷内容", result) }
        }));
    }

    private async Task SelfTest() => await Execute("正在运行 Lifox 原生自检…", async token =>
    {
        await RunBackground(_ => { LifoxEngine.RequireSelfTest(); return 0; }, token);
        byte[] expected = System.Security.Cryptography.SHA256.HashData("VeraCryFox"u8.ToArray());
        byte[] actual = await RunBackground(_ => LifoxEngine.Sha256("VeraCryFox"u8.ToArray()), token);
        if (!expected.AsSpan().SequenceEqual(actual)) throw new InvalidDataException("Lifox SHA-256 与 .NET 交叉验证失败。");
        return "Lifox 自检通过，SHA-256 与 .NET 交叉验证一致。";
    });

    private async Task ChooseCreate() { createFiles = await PickFiles("选择初始文件"); createList.Text = string.Join(Environment.NewLine, createFiles); }
    private async Task ChooseAdd() { addFiles = await PickFiles("选择要添加的文件"); result.Text = "待添加：\n" + string.Join(Environment.NewLine, addFiles); }

    private async Task Create()
    {
        string password = createPassword.Text ?? "", confirm = createConfirm.Text ?? "";
        try
        {
            if (password != confirm) { Status.Text = "两次密码不一致。"; return; }
            string output = Required(createOutput, "卷输出路径"); var files = createFiles;
            await Execute("正在派生密钥并创建 VeraCryFox 卷…", async token =>
            {
                await RunBackground(_ => { VeraCryFoxVolume.Create(output, password, files); return 0; }, token);
                return $"卷已创建：{output}；{files.Count} 个初始文件。";
            });
        }
        finally { ClearSecrets(createPassword, createConfirm); }
    }

    private async Task Open()
    {
        string password = openPassword.Text ?? "";
        try
        {
            string input = Required(openInput, "卷路径");
            await Execute("正在验证并挂载到面板…", async token =>
            {
                string text = await RunBackground(_ =>
                {
                    using var volume = VeraCryFoxVolume.Open(input, password);
                    return string.Join(Environment.NewLine, volume.Entries.Select(x => $"{x.Name}\t{x.Length:N0} 字节\tSHA-256 {x.Sha256}"));
                }, token);
                result.Text = text.Length == 0 ? "空卷。" : text;
                return "卷已挂载到面板，AEAD、清单和条目 SHA-256 均验证通过。";
            });
        }
        finally { ClearSecrets(openPassword); }
    }

    private async Task Extract()
    {
        string password = openPassword.Text ?? "";
        try
        {
            string input = Required(openInput, "卷路径"), directory = Required(extractDirectory, "提取目录");
            await Execute("正在验证并提取卷文件…", async token =>
            {
                int count = await RunBackground(_ => { using var volume = VeraCryFoxVolume.Open(input, password); volume.ExtractTo(directory); return volume.Entries.Count; }, token);
                return $"已提取 {count} 个文件；现有文件未覆盖。";
            });
        }
        finally { ClearSecrets(openPassword); }
    }

    private async Task Add()
    {
        string password = openPassword.Text ?? "";
        try
        {
            string input = Required(openInput, "原卷路径"), output = Required(addOutput, "新卷路径");
            if (addFiles.Count == 0) throw new ArgumentException("请选择要添加的文件。");
            var files = addFiles;
            await Execute("正在重建认证加密卷…", async token =>
            {
                await RunBackground(_ => { VeraCryFoxVolume.AddFiles(input, output, password, files); return 0; }, token);
                return "文件已添加并写入新卷：" + output;
            });
        }
        finally { ClearSecrets(openPassword); }
    }
}
