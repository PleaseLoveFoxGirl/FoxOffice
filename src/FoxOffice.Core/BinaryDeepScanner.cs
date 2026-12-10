using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace FoxOffice.Core;

public sealed record ScanFinding(string Axis, string Severity, string Code, string Detail, long? Offset = null);
public sealed record AntivirusScan(string Status, string Engine, string Detail, int? ExitCode);
public sealed record AuthenticodeScan(string Status, string Signer, string Detail);
public sealed record DeepScanReport(BinaryInspection Basic, IReadOnlyList<ScanFinding> Findings, int DocumentLayers, long SampledBytes, bool SampleTruncated, AntivirusScan Antivirus, AuthenticodeScan Authenticode)
{
    public const string Boundary = "XYZ 为静态辅助分析：X=字节与指令特征，Y=文档/压缩层，Z=来源与引擎；启发式命中不等于恶意，ClamAV 未命中不等于安全。";
}
public sealed record BinaryStreamXyzReport(IReadOnlyList<ScanFinding> Findings, int DocumentLayers, long SampledBytes, bool SampleTruncated);

public static class BinaryDeepScanner
{
    public const int MaximumSample = 64 * 1024 * 1024;

    public static async Task<DeepScanReport> ScanFileAsync(string path, bool useClamAv = false, CancellationToken cancellationToken = default)
    {
        var basic = await BinaryInspector.InspectAsync(path, null, cancellationToken).ConfigureAwait(false);
        byte[] sample = await ReadSampleAsync(path, cancellationToken).ConfigureAwait(false);
        bool truncated = basic.Length > sample.Length;
        var analysis = Analyze(sample, truncated, cancellationToken);
        var antivirus = useClamAv ? await RunClamAvAsync(path, cancellationToken).ConfigureAwait(false) : new AntivirusScan("NotRequested", "ClamAV", "未请求外部反病毒扫描。", null);
        var authenticode = await CheckAuthenticodeAsync(path, cancellationToken).ConfigureAwait(false);
        return new DeepScanReport(basic, analysis.Findings, analysis.Layers, sample.Length, truncated, antivirus, authenticode);
    }

    public static async Task<BinaryStreamXyzReport> ScanStreamAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead) throw new ArgumentException("Stream must be readable.", nameof(stream));
        using var memory = new MemoryStream();
        byte[] buffer = new byte[128 * 1024];
        bool truncated = false;
        while (true)
        {
            int read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            if (memory.Length + read > MaximumSample)
            {
                int count = (int)(MaximumSample - memory.Length);
                if (count > 0) await memory.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                truncated = true; break;
            }
            await memory.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
        var result = Analyze(memory.GetBuffer().AsSpan(0, checked((int)memory.Length)), truncated, cancellationToken);
        return new BinaryStreamXyzReport(result.Findings, result.Layers, memory.Length, truncated);
    }

    private static (IReadOnlyList<ScanFinding> Findings, int Layers) Analyze(ReadOnlySpan<byte> sample, bool truncated, CancellationToken token)
    {
        var findings = new List<ScanFinding>();
        ScanShellcode(sample, findings);
        int layers = 0;
        if (!truncated && sample.Length >= 4 && sample[..2].SequenceEqual("PK"u8))
        {
            try { layers = ScanZip(sample.ToArray(), 0, findings, token); }
            catch (Exception ex) when (ex is InvalidDataException or IOException) { findings.Add(new("Y", "Warning", "CONTAINER_INVALID", "ZIP/OOXML 结构无法完整解析：" + ex.Message)); }
        }
        if (findings.Count == 0) findings.Add(new("X", "Info", "NO_HEURISTIC_MATCH", "样本未命中已实现的静态指令/文档启发式；这不是安全结论。"));
        return (findings, layers);
    }

    private static int ScanZip(byte[] data, int depth, List<ScanFinding> findings, CancellationToken token)
    {
        if (depth > 3) { findings.Add(new("Y", "Info", "DEPTH_LIMIT", "压缩文档嵌套超过 4 层，停止递归。")); return 0; }
        using var archive = new ZipArchive(new MemoryStream(data, false), ZipArchiveMode.Read, false, Encoding.UTF8);
        if (archive.Entries.Count > 512) findings.Add(new("Y", "Warning", "ENTRY_LIMIT", $"容器含 {archive.Entries.Count} 个条目，仅分析前 512 个。"));
        int layers = 1, nestedCount = 0;
        foreach (var entry in archive.Entries.Take(512))
        {
            token.ThrowIfCancellationRequested();
            string name = entry.FullName;
            string lower = name.ToLowerInvariant();
            if (lower.EndsWith("vbaproject.bin", StringComparison.Ordinal)) findings.Add(new("Y", "Warning", "MACRO", $"发现 VBA 宏部件：{name}"));
            if (lower.StartsWith("word/activex/", StringComparison.Ordinal) || lower.StartsWith("xl/activex/", StringComparison.Ordinal) || lower.Contains("/embeddings/", StringComparison.Ordinal)) findings.Add(new("Y", "Info", "ACTIVE_CONTENT", $"发现嵌入/ActiveX 部件：{name}"));
            if (lower.EndsWith(".exe", StringComparison.Ordinal) || lower.EndsWith(".dll", StringComparison.Ordinal) || lower.EndsWith(".scr", StringComparison.Ordinal) || lower.EndsWith(".js", StringComparison.Ordinal) || lower.EndsWith(".vbs", StringComparison.Ordinal) || lower.EndsWith(".ps1", StringComparison.Ordinal)) findings.Add(new("Y", "Warning", "EMBEDDED_EXECUTABLE", $"文档内嵌可执行或脚本内容：{name}"));
            if (lower.Contains("history", StringComparison.Ordinal) && lower.EndsWith(".json", StringComparison.Ordinal) && entry.Length <= 2 * 1024 * 1024)
            {
                string text = Encoding.UTF8.GetString(ReadEntryBounded(entry, 2 * 1024 * 1024));
                if (text.Contains("PreviousSha256", StringComparison.Ordinal) && text.Contains("RecordSha256", StringComparison.Ordinal)) findings.Add(new("Y", "Info", "HISTORY_LAYER", $"发现历史链记录：{name}；必须在完整历史目录中验证链与快照。"));
            }
            if (lower.EndsWith(".rels", StringComparison.Ordinal) && entry.Length <= 2 * 1024 * 1024)
            {
                string text = Encoding.UTF8.GetString(ReadEntryBounded(entry, 2 * 1024 * 1024));
                if (text.Contains("TargetMode=\"External\"", StringComparison.OrdinalIgnoreCase)) findings.Add(new("Y", "Warning", "EXTERNAL_RELATIONSHIP", $"发现外部关系：{name}"));
            }
            if (nestedCount < 32 && entry.Length is > 4 and <= 16 * 1024 * 1024)
            {
                using var stream = entry.Open(); byte[] magic = new byte[4]; int read = stream.Read(magic);
                if (read == 4 && magic.AsSpan(0, 2).SequenceEqual("PK"u8))
                {
                    byte[] nested = [.. magic, .. ReadStreamBounded(stream, 16 * 1024 * 1024 - 4)];
                    try { layers += ScanZip(nested, depth + 1, findings, token); nestedCount++; }
                    catch (InvalidDataException) { findings.Add(new("Y", "Warning", "NESTED_INVALID", $"嵌套 ZIP 无法解析：{name}")); }
                }
            }
        }
        return layers;
    }

    private static void ScanShellcode(ReadOnlySpan<byte> data, List<ScanFinding> findings)
    {
        int run = 0;
        for (int i = 0; i < data.Length; i++)
        {
            run = data[i] == 0x90 ? run + 1 : 0;
            if (run == 32) { findings.Add(new("X", "Warning", "X86_NOP_SLED", $"发现连续 32 字节 x86 NOP 序列，偏移 0x{i - 31:X}；仅为启发式。", i - 31)); break; }
        }
        byte[][] patterns = [
            [0x64,0x8b,0x0d,0x30,0x00,0x00,0x00],
            [0x64,0x8b,0x05,0x30,0x00,0x00,0x00],
            [0x65,0x48,0x8b,0x04,0x25,0x60,0x00,0x00,0x00],
            [0xfc,0x48,0x83,0xe4,0xf0]
        ];
        foreach (byte[] pattern in patterns)
        {
            int at = data.IndexOf(pattern);
            if (at >= 0) findings.Add(new("X", "Warning", "SHELLCODE_CONTEXT", $"发现常见于 Windows shellcode 初始化/PEB 访问的字节序列，偏移 0x{at:X}；正常程序也可能包含。", at));
        }
    }

    private static async Task<AntivirusScan> RunClamAvAsync(string path, CancellationToken token)
    {
        string? executable = FindTool("clamscan", "FOXSUITE_CLAMSCAN");
        if (executable is null) return new("Unavailable", "ClamAV", "未找到 clamscan；未执行反病毒扫描。", null);
        var result = await ToolRunner.RunAsync(executable, ["--no-summary", "--stdout", "--", Path.GetFullPath(path)], null, token).ConfigureAwait(false);
        string detail = (result.StandardOutput + "\n" + result.StandardError).Trim();
        return result.ExitCode switch
        {
            0 => new("NoMatch", "ClamAV", string.IsNullOrWhiteSpace(detail) ? "ClamAV 未报告特征命中。" : detail, 0),
            1 => new("Match", "ClamAV", detail, 1),
            _ => new("Error", "ClamAV", string.IsNullOrWhiteSpace(detail) ? $"clamscan 退出码 {result.ExitCode}。" : detail, result.ExitCode)
        };
    }

    private static async Task<AuthenticodeScan> CheckAuthenticodeAsync(string path, CancellationToken token)
    {
        if (!OperatingSystem.IsWindows()) return new("NotChecked", "", "Authenticode 仅在 Windows 上检查。");
        string extension = Path.GetExtension(path);
        if (!new[] { ".exe", ".dll", ".sys", ".msi", ".ps1", ".cat" }.Contains(extension, StringComparer.OrdinalIgnoreCase)) return new("NotApplicable", "", "该文件类型不属于当前 Authenticode 检查范围。");
        string executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!File.Exists(executable)) return new("Unavailable", "", "未找到 Windows PowerShell。");
        string encodedPath = Convert.ToBase64String(Encoding.UTF8.GetBytes(Path.GetFullPath(path)));
        string script = "$p=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + encodedPath + "'));$r=Get-AuthenticodeSignature -LiteralPath $p;[pscustomobject]@{Status=[string]$r.Status;Message=[string]$r.StatusMessage;Signer=if($r.SignerCertificate){[string]$r.SignerCertificate.Subject}else{''}}|ConvertTo-Json -Compress";
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var result = await ToolRunner.RunAsync(executable, ["-NoProfile", "-NonInteractive", "-EncodedCommand", encoded], null, token).ConfigureAwait(false);
        if (result.ExitCode != 0) return new("Error", "", result.StandardError.Trim());
        try
        {
            string json = result.StandardOutput.Trim(); int start = json.IndexOf('{'); if (start > 0) json = json[start..];
            using var document = JsonDocument.Parse(json); var root = document.RootElement;
            return new(root.GetProperty("Status").GetString() ?? "Unknown", root.GetProperty("Signer").GetString() ?? "", root.GetProperty("Message").GetString() ?? "");
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException) { return new("Error", "", "无法解析 Authenticode 检查输出。"); }
    }

    private static string? FindTool(string name, string variable)
    {
        string file = OperatingSystem.IsWindows() ? name + ".exe" : name;
        var candidates = new List<string>();
        if (Environment.GetEnvironmentVariable(variable) is string configured && configured.Length != 0) candidates.Add(configured);
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "tools", file));
        if (Environment.GetEnvironmentVariable("PATH") is string path) foreach (string directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)) candidates.Add(Path.Combine(directory, file));
        return candidates.FirstOrDefault(File.Exists);
    }

    private static async Task<byte[]> ReadSampleAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] data = new byte[Math.Min(stream.Length, MaximumSample)];
        await stream.ReadExactlyAsync(data, token).ConfigureAwait(false); return data;
    }

    private static byte[] ReadEntryBounded(ZipArchiveEntry entry, int maximum)
    {
        if (entry.Length < 0 || entry.Length > maximum) throw new InvalidDataException("ZIP entry exceeds the analysis limit.");
        using var stream = entry.Open(); return ReadStreamBounded(stream, maximum);
    }

    private static byte[] ReadStreamBounded(Stream stream, int maximum)
    {
        byte[] data = new byte[maximum]; int total = 0;
        while (total < maximum) { int read = stream.Read(data, total, maximum - total); if (read == 0) break; total += read; }
        if (total == maximum && stream.ReadByte() != -1) throw new InvalidDataException("Content exceeds the analysis limit.");
        return data[..total];
    }
}
