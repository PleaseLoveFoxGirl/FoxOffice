using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class ContainersPage : WorkspacePage
{
    private readonly TextBox blockOutput = Ui.Field("新 .foxblock 路径");
    private readonly TextBox blockKind = Ui.Field("类型提示", "binary");
    private readonly ComboBox blockBucket = new() { Items = { "1 MiB", "4 MiB", "16 MiB", "64 MiB", "256 MiB" }, SelectedIndex = 1 };
    private readonly TextBox blockPassword = Ui.Field("容器密码（至少 12 字节）", password: true);
    private readonly TextBox blockConfirm = Ui.Field("确认密码", password: true);
    private readonly TextBox blockFiles = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 65 };
    private IReadOnlyList<string> blockInputs = [];
    private readonly TextBox blockOpen = Ui.Field("待解锁 .foxblock");
    private readonly TextBox blockPublic = Ui.Field("RSA 公钥 PEM（可选）");
    private readonly TextBox blockExtract = Ui.Field("提取目录");
    private readonly TextBox blockResult = ResultBox();

    private readonly TextBox vaultOutput = Ui.Field("新 .foxvault 路径");
    private readonly ComboBox vaultRegion = new() { Items = { "1 MiB", "4 MiB", "16 MiB" }, SelectedIndex = 1 };
    private readonly TextBox vaultLabel = Ui.Field("主配置标签", "primary");
    private readonly TextBox vaultPassword = Ui.Field("主配置密码", password: true);
    private readonly TextBox vaultConfirm = Ui.Field("确认主密码", password: true);
    private readonly TextBox decoyLabel = Ui.Field("第二配置标签（可选）", "secondary");
    private readonly TextBox decoyPassword = Ui.Field("第二配置密码（可选）", password: true);
    private readonly TextBox decoyConfirm = Ui.Field("确认第二密码", password: true);
    private readonly TextBox vaultFiles = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 55 };
    private readonly TextBox decoyFiles = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 55 };
    private IReadOnlyList<string> vaultInputs = [], decoyInputs = [];
    private readonly TextBox vaultOpen = Ui.Field("待解锁 .foxvault");
    private readonly TextBox vaultExtract = Ui.Field("提取目录");
    private readonly TextBox vaultResult = ResultBox();

    public ContainersPage()
    {
        var blockCreate = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(blockOutput, Ui.Button("选择输出", async () => blockOutput.Text = await PickSave("FoxBlock 输出", "data.foxblock") ?? blockOutput.Text)),
                Ui.Fields(blockBucket, blockKind),
                Ui.Actions(Ui.Button("选择输入文件", ChooseBlockFiles)),
                blockFiles, Ui.Fields(blockPassword, blockConfirm),
                Ui.Actions(Ui.Button("创建加密块", CreateBlock, true))
            }
        };
        var blockRead = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(blockOpen, Ui.Button("选择", async () => blockOpen.Text = await PickFile("FoxBlock", "*.foxblock") ?? blockOpen.Text)),
                Ui.Fields(blockPublic, Ui.Button("选择公钥", async () => blockPublic.Text = await PickFile("RSA 公钥", "*.pem") ?? blockPublic.Text)),
                Ui.Fields(blockExtract, Ui.Button("选择目录", async () => blockExtract.Text = await PickFolder("提取目录") ?? blockExtract.Text)),
                Ui.Actions(Ui.Button("解锁并验证清单", InspectBlock, true), Ui.Button("提取到新文件", ExtractBlock)), blockResult
            }
        };
        var block = new StackPanel { Children = { Ui.Card("创建 FoxBlock", blockCreate), Ui.Card("解锁与提取", blockRead) } };

        var vaultCreate = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(vaultOutput, Ui.Button("选择输出", async () => vaultOutput.Text = await PickSave("FoxVault 输出", "data.foxvault") ?? vaultOutput.Text)),
                Ui.Fields(vaultRegion, vaultLabel), Ui.Actions(Ui.Button("选择主配置文件", ChooseVaultFiles)), vaultFiles,
                Ui.Fields(vaultPassword, vaultConfirm), Ui.Fields(decoyLabel), Ui.Actions(Ui.Button("选择第二配置文件（可选）", ChooseDecoyFiles)),
                decoyFiles, Ui.Fields(decoyPassword, decoyConfirm),
                Ui.Actions(Ui.Button("创建固定双区域容器", CreateVault, true)),
                Ui.Text("第二配置为空时，另一槽位使用随机不可知密码。FoxVault 不是挂载卷，也不承诺隐藏容器存在、容量或访问时序。", 12, true)
            }
        };
        var vaultRead = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Fields(vaultOpen, Ui.Button("选择", async () => vaultOpen.Text = await PickFile("FoxVault", "*.foxvault") ?? vaultOpen.Text)),
                Ui.Fields(vaultExtract, Ui.Button("选择目录", async () => vaultExtract.Text = await PickFolder("提取目录") ?? vaultExtract.Text)),
                Ui.Actions(Ui.Button("用主密码解锁", InspectVault, true), Ui.Button("提取当前配置", ExtractVault)), vaultResult
            }
        };
        var vault = new StackPanel { Children = { Ui.Card("创建 FoxVault", vaultCreate), Ui.Card("解锁与提取", vaultRead) } };
        var tabs = new TabControl { Items = { new TabItem { Header = "FoxBlock", Content = Ui.Scroll(block) }, new TabItem { Header = "FoxVault", Content = Ui.Scroll(vault) } } };
        InitializePage("加密容器", "固定桶与双区域加密容器；密码仅在本页内存中使用，不写入日志或命令行。", tabs);
    }

    private static TextBox ResultBox() => new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 150, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private static int Bucket(ComboBox box) => new[] { 1, 4, 16, 64, 256 }[Math.Max(0, box.SelectedIndex)];

    private async Task ChooseBlockFiles() { blockInputs = await PickFiles("选择入块文件"); blockFiles.Text = string.Join(Environment.NewLine, blockInputs); }
    private async Task ChooseVaultFiles() { vaultInputs = await PickFiles("选择主配置文件"); vaultFiles.Text = string.Join(Environment.NewLine, vaultInputs); }
    private async Task ChooseDecoyFiles() { decoyInputs = await PickFiles("选择第二配置文件"); decoyFiles.Text = string.Join(Environment.NewLine, decoyInputs); }

    private async Task CreateBlock()
    {
        string password = blockPassword.Text ?? "", confirm = blockConfirm.Text ?? "";
        try
        {
            if (password != confirm) { Status.Text = "两次密码不一致。"; return; }
            string target = Required(blockOutput, "输出路径"), kind = Required(blockKind, "类型提示");
            int bucket = Bucket(blockBucket) * 1048576;
            var inputs = blockInputs;
            await Execute("正在派生密钥并创建 FoxBlock…", async token =>
            {
                await RunBackground(_ => { CreateBlockCore(target, kind, bucket, password, inputs); return 0; }, token);
                blockResult.Text = "输出：" + target;
                return "FoxBlock 已创建；" + inputs.Count + " 个条目。";
            });
        }
        finally { ClearSecrets(blockPassword, blockConfirm); }
    }

    private static void CreateBlockCore(string target, string kind, int bucket, string password, IReadOnlyList<string> paths)
    {
        var buffers = ReadFiles(paths, bucket);
        try { FoxBlockDocument.Create(target, password, bucket, kind, buffers.Select(x => new FoxBlockInput(Path.GetFileName(x.Key), "binary", x.Value)).ToList()); }
        finally { foreach (byte[] data in buffers.Values) CryptographicOperations.ZeroMemory(data); }
    }

    private async Task InspectBlock()
    {
        string password = blockPassword.Text ?? "";
        try
        {
            await Execute("正在解锁并校验 FoxBlock…", async token =>
            {
                string source = Required(blockOpen, "容器路径"), publicPath = blockPublic.Text?.Trim() ?? "";
                string report = await RunBackground(_ =>
                {
                    using var document = FoxBlockDocument.Open(source, password);
                    bool? signature = null;
                    if (publicPath.Length != 0)
                    {
                        using var rsa = RSA.Create(); rsa.ImportFromPem(File.ReadAllText(publicPath));
                        signature = document.VerifyLayoutSignature(rsa);
                    }
                    return $"桶：{document.BucketSize:N0} 字节\n类型：{document.KindHint}\n布局签名：{(signature?.ToString() ?? (document.HasLayoutSignature ? "未验证" : "无"))}\n" +
                           string.Join(Environment.NewLine, document.Entries.Select(x => $"{x.Name}\t{x.Length:N0} 字节\tSHA-256 {x.Sha256}"));
                }, token);
                blockResult.Text = report;
                return "清单与条目摘要验证完成；签名有效不代表现实身份可信。";
            });
        }
        finally { ClearSecrets(blockPassword, blockConfirm); }
    }

    private async Task ExtractBlock()
    {
        string password = blockPassword.Text ?? "";
        try
        {
            await Execute("正在提取 FoxBlock…", async token =>
            {
                string source = Required(blockOpen, "容器路径"), directory = Required(blockExtract, "提取目录");
                int count = await RunBackground(_ =>
                {
                    Directory.CreateDirectory(directory);
                    using var document = FoxBlockDocument.Open(source, password);
                    int index = 0;
                    foreach (var entry in document.Entries)
                        AtomicFiles.WriteAllBytes(Path.Combine(directory, $"{index++:D3}-{SafeName(entry.Name)}"), document.ReadEntry(entry.Name).ToArray(), false, false);
                    return document.Entries.Count;
                }, token);
                return $"已提取 {count} 个条目；现有文件未覆盖。";
            });
        }
        finally { ClearSecrets(blockPassword, blockConfirm); }
    }

    private async Task CreateVault()
    {
        string password = vaultPassword.Text ?? "", confirm = vaultConfirm.Text ?? "", decoy = decoyPassword.Text ?? "", decoyCheck = decoyConfirm.Text ?? "";
        try
        {
            if (password != confirm || decoy != decoyCheck) { Status.Text = "密码确认不一致。"; return; }
            string target = Required(vaultOutput, "输出路径"), label = Required(vaultLabel, "主配置标签"), secondLabel = decoyLabel.Text ?? "secondary";
            int region = Bucket(vaultRegion) * 1048576;
            var primaryPaths = vaultInputs.ToArray();
            var secondaryPaths = decoyInputs.ToArray();
            await Execute("正在创建 FoxVault 双区域…", async token =>
            {
                await RunBackground(_ =>
                {
                    var primary = ReadFiles(primaryPaths, region);
                    var secondary = decoy.Length != 0 && secondaryPaths.Length != 0 ? ReadFiles(secondaryPaths, region) : new Dictionary<string, byte[]>();
                    try
                    {
                        var main = new FoxVaultProfile(label, password, primary.Select(x => new FoxBlockInput(Path.GetFileName(x.Key), "binary", x.Value)).ToList());
                        var alternate = decoy.Length == 0 ? null : new FoxVaultProfile(secondLabel, decoy, secondary.Select(x => new FoxBlockInput(Path.GetFileName(x.Key), "binary", x.Value)).ToList());
                        FoxVault.Create(target, region, main, alternate);
                    }
                    finally
                    {
                        foreach (byte[] data in primary.Values.Concat(secondary.Values)) CryptographicOperations.ZeroMemory(data);
                    }
                    return 0;
                }, token);
                return "FoxVault 已创建：" + target;
            });
        }
        finally { ClearSecrets(vaultPassword, vaultConfirm, decoyPassword, decoyConfirm); }
    }

    private async Task InspectVault()
    {
        string password = vaultPassword.Text ?? "";
        try
        {
            await Execute("正在尝试两个配置槽位…", async token =>
            {
                string source = Required(vaultOpen, "容器路径");
                string report = await RunBackground(_ =>
                {
                    using var vault = FoxVault.Open(source, password);
                    return $"区域：{vault.RegionSize:N0} 字节\n标签：{vault.Label}\n" +
                           string.Join(Environment.NewLine, vault.Entries.Select(x => $"{x.Name}\t{x.Length:N0} 字节\t{x.Sha256}"));
                }, token);
                vaultResult.Text = report;
                return "配置已解锁；结果不表明另一配置是否存在。";
            });
        }
        finally { ClearSecrets(vaultPassword, vaultConfirm); }
    }

    private async Task ExtractVault()
    {
        string password = vaultPassword.Text ?? "";
        try
        {
            await Execute("正在提取当前 FoxVault 配置…", async token =>
            {
                string source = Required(vaultOpen, "容器路径"), directory = Required(vaultExtract, "提取目录");
                int count = await RunBackground(_ =>
                {
                    Directory.CreateDirectory(directory);
                    using var vault = FoxVault.Open(source, password);
                    int index = 0;
                    foreach (var entry in vault.Entries)
                        AtomicFiles.WriteAllBytes(Path.Combine(directory, $"{index++:D3}-{SafeName(entry.Name)}"), vault.ReadEntry(entry.Name).ToArray(), false, false);
                    return vault.Entries.Count;
                }, token);
                return $"已提取 {count} 个条目；现有文件未覆盖。";
            });
        }
        finally { ClearSecrets(vaultPassword, vaultConfirm); }
    }

    private static Dictionary<string, byte[]> ReadFiles(IReadOnlyList<string> paths, int bucket)
    {
        if (paths.Count is 0 or > 1024) throw new ArgumentException("请选择 1–1024 个输入文件。");
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long total = 65536;
        try
        {
            foreach (string path in paths)
            {
                long length = new FileInfo(path).Length;
                total = checked(total + ((length + 4095) / 4096) * 4096);
                if (total > bucket || length > int.MaxValue) throw new ArgumentException("输入超过所选固定容量。");
                string name = Path.GetFileName(path);
                if (result.ContainsKey(name)) throw new ArgumentException("输入存在重名文件：" + name);
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
                byte[] data = GC.AllocateUninitializedArray<byte>((int)length);
                try { stream.ReadExactly(data); if (stream.ReadByte() != -1) throw new IOException("文件读取期间发生变化：" + path); result.Add(name, data); }
                catch { CryptographicOperations.ZeroMemory(data); throw; }
            }
            return result;
        }
        catch { foreach (byte[] data in result.Values) CryptographicOperations.ZeroMemory(data); throw; }
    }

    private static string SafeName(string name)
    {
        string baseName = name.Replace('\\', '/').Split('/')[^1];
        var chars = baseName.Select(c => Path.GetInvalidFileNameChars().Contains(c) || char.IsControl(c) ? '_' : c).ToArray();
        string result = new string(chars).Trim();
        return result is "" or "." or ".." ? "entry" : result;
    }
}
