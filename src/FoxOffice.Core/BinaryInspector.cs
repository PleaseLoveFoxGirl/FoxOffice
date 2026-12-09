using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace FoxOffice.Core;

public sealed record BinaryInspection(
    long Length,
    string Sha256,
    string Sha512,
    double ShannonEntropy,
    string Format,
    string Architecture,
    string Endianness,
    string Details,
    IReadOnlyList<string> AsciiStrings,
    IReadOnlyList<string> Utf16Strings,
    bool StringsTruncated)
{
    public const string Boundary = "静态特征与摘要，不构成恶意性、来源身份或系统信任结论。";
}

/// <summary>Bounded, single-pass binary metadata and digest inspection.</summary>
public static class BinaryInspector
{
    private const int HeaderLimit = 1024 * 1024;
    private const int StringLimit = 128;
    private const int StringCharacters = 256;

    public static async Task<BinaryInspection> InspectAsync(
        string path,
        IProgress<long>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        long expected = stream.Length;
        using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var sha512 = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        var frequencies = new long[256];
        var header = new MemoryStream();
        var ascii = new StringCollector(StringLimit, StringCharacters);
        var utf16 = new StringCollector(StringLimit, StringCharacters);
        byte[] buffer = new byte[128 * 1024];
        long total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
        {
            ReadOnlySpan<byte> chunk = buffer.AsSpan(0, read);
            sha256.AppendData(chunk);
            sha512.AppendData(chunk);
            foreach (byte value in chunk) frequencies[value]++;
            if (header.Length < HeaderLimit)
            {
                int count = (int)Math.Min(read, HeaderLimit - header.Length);
                header.Write(chunk[..count]);
            }
            CollectStrings(chunk, ascii, utf16);
            total += read;
            if (total > expected) throw new IOException("文件在扫描期间增长，请重试。");
            progress?.Report(total);
        }
        if (total != expected) throw new IOException("文件在扫描期间缩短，请重试。");
        ascii.Finish();
        utf16.Finish();
        double entropy = 0;
        if (total != 0)
            foreach (long count in frequencies)
                if (count != 0)
                {
                    double probability = (double)count / total;
                    entropy -= probability * Math.Log2(probability);
                }
        var metadata = ReadMetadata(header.GetBuffer().AsSpan(0, checked((int)header.Length)));
        return new BinaryInspection(total, Convert.ToHexString(sha256.GetHashAndReset()),
            Convert.ToHexString(sha512.GetHashAndReset()), entropy, metadata.Format,
            metadata.Architecture, metadata.Endianness, metadata.Details, ascii.Values, utf16.Values,
            ascii.Truncated || utf16.Truncated);
    }

    private static void CollectStrings(ReadOnlySpan<byte> chunk, StringCollector ascii, StringCollector utf16)
    {
        foreach (byte value in chunk)
        {
            if (value is >= 0x20 and <= 0x7e) ascii.Add((char)value);
            else ascii.Finish();
        }
        for (int i = 0; i + 1 < chunk.Length; i += 2)
        {
            if (chunk[i] is >= 0x20 and <= 0x7e && chunk[i + 1] == 0) utf16.Add((char)chunk[i]);
            else utf16.Finish();
        }
    }

    private static BinaryMetadata ReadMetadata(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 64 && data.StartsWith("MZ"u8))
        {
            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(data[0x3c..]);
            if (offset > int.MaxValue || offset >= HeaderLimit || offset > (uint)(data.Length - 24) ||
                !data[(int)offset..].StartsWith("PE\0\0"u8))
                return new("MS-DOS/PE 候选", "未知", "小端", "MZ 头存在，但 PE 头缺失或超出 1 MiB 元数据上限。");
            int at = checked((int)offset + 4);
            ushort machine = BinaryPrimitives.ReadUInt16LittleEndian(data[at..]);
            ushort sections = BinaryPrimitives.ReadUInt16LittleEndian(data[(at + 2)..]);
            uint stamp = BinaryPrimitives.ReadUInt32LittleEndian(data[(at + 4)..]);
            ushort optionalSize = BinaryPrimitives.ReadUInt16LittleEndian(data[(at + 16)..]);
            string architecture = machine switch { 0x14c => "x86", 0x8664 => "x86-64", 0xaa64 => "ARM64", 0x1c0 => "ARM", _ => $"机器 0x{machine:X4}" };
            string details = $"PE；{sections} 节；时间戳字段 {stamp}（可伪造）";
            if (optionalSize >= 2 && at + 20 <= data.Length)
            {
                ushort magic = BinaryPrimitives.ReadUInt16LittleEndian(data[(at + 20)..]);
                details += magic switch { 0x10b => "；PE32", 0x20b => "；PE32+", _ => "；未知可选头" };
            }
            return new("PE 可执行映像", architecture, "小端", details);
        }
        if (data.Length >= 20 && data.StartsWith(new byte[] { 0x7f, (byte)'E', (byte)'L', (byte)'F' }))
        {
            bool little = data[5] == 1;
            if (data[5] is not (1 or 2)) return new("ELF", "未知", "未知", "ELF 字节序字段无效。");
            ushort type = ReadUInt16(data[16..], little);
            ushort machine = ReadUInt16(data[18..], little);
            string architecture = machine switch { 3 => "x86", 62 => "x86-64", 40 => "ARM", 183 => "ARM64", 243 => "RISC-V", _ => $"机器 {machine}" };
            string kind = data[4] switch { 1 => "ELF32", 2 => "ELF64", _ => "未知 ELF 类" };
            return new("ELF 可执行映像", architecture, little ? "小端" : "大端", $"{kind}；类型 {type}；仅解析头部");
        }
        if (data.Length >= 4)
        {
            uint magic = BinaryPrimitives.ReadUInt32BigEndian(data);
            string? format = magic switch
            {
                0xfeedface or 0xfeedfacf => "Mach-O 可执行映像",
                0xcafebabe => "Mach-O 通用二进制／Java Class 候选",
                0x89504e47 => "PNG 图像",
                0x25504446 => "PDF 文档",
                0x504b0304 or 0x504b0506 or 0x504b0708 => "ZIP／OOXML 容器",
                0x1f8b0800 => "Gzip 数据",
                0x7f454c46 => "ELF",
                _ => null
            };
            if (format is not null) return new(format, "未适用", "未适用", "依据文件魔数识别；未验证完整结构。");
        }
        return new(data.Length == 0 ? "空文件" : "未知二进制／数据", "未知", "未知", "没有已识别的受支持文件头。");
    }

    private static ushort ReadUInt16(ReadOnlySpan<byte> data, bool little) =>
        little ? BinaryPrimitives.ReadUInt16LittleEndian(data) : BinaryPrimitives.ReadUInt16BigEndian(data);

    private sealed record BinaryMetadata(string Format, string Architecture, string Endianness, string Details);

    private sealed class StringCollector
    {
        private readonly int limit;
        private readonly StringBuilder current = new();
        private bool discarding;
        public List<string> Values { get; }
        public bool Truncated { get; private set; }

        public StringCollector(int limit, int characters)
        {
            this.limit = limit;
            Values = new(limit);
            current.Capacity = characters + 1;
        }

        public void Add(char value)
        {
            if (discarding) return;
            if (Values.Count >= limit) { Truncated = true; return; }
            if (current.Length == StringCharacters) { current.Clear(); discarding = true; Truncated = true; return; }
            current.Append(value);
        }

        public void Finish()
        {
            if (!discarding && current.Length >= 6 && Values.Count < limit) Values.Add(current.ToString());
            else if (current.Length >= 6 && Values.Count >= limit) Truncated = true;
            current.Clear();
            discarding = false;
        }
    }
}
