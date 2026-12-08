using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FoxOffice.Core;

public sealed class InspectionLayer
{
    public int Depth { get; } public string Name { get; } public string Encoding { get; } public ReadOnlyMemory<byte> Data { get; } internal byte[]? Owned { get; }
    internal InspectionLayer(int depth, string name, string encoding, ReadOnlyMemory<byte> data, byte[]? owned = null) { Depth = depth; Name = name; Encoding = encoding; Data = data; Owned = owned; }
}

public sealed class DocumentInspection : IDisposable
{
    public const int ChunkSize = 65536; private readonly byte[] original; private readonly InspectionLayer[] layers = new InspectionLayer[4]; private bool disposed;
    public string Name { get; } public string KindHint { get; } public long TotalLength { get; } public int AnalyzedLength => original.Length; public bool IsTruncated => TotalLength != original.Length; public string Sha256 { get; }
    private DocumentInspection(string name, string kindHint, long totalLength, byte[] original, string sha256) { Name = name; KindHint = kindHint; TotalLength = totalLength; this.original = original; Sha256 = sha256; layers[0] = new InspectionLayer(0, "原始字节", "application/octet-stream", original); }
    public static DocumentInspection FromBytes(string name, string kindHint, ReadOnlySpan<byte> content) { if (content.Length > 64 * 1048576) throw new ArgumentException("Inspection is limited to 64 MiB", nameof(content)); var buffer = GC.AllocateUninitializedArray<byte>(content.Length, pinned: true); content.CopyTo(buffer); return new DocumentInspection(name, kindHint, buffer.Length, buffer, Convert.ToHexString(SHA256.HashData(buffer)).ToLowerInvariant()); }
    public static DocumentInspection FromFile(string path, string kindHint, int maximumBytes = 64 * 1048576)
    {
        if (maximumBytes < 0 || maximumBytes > 64 * 1048576) throw new ArgumentOutOfRangeException(nameof(maximumBytes)); using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan); long length = stream.Length; var buffer = GC.AllocateUninitializedArray<byte>((int)Math.Min(length, maximumBytes), pinned: true); try { stream.ReadExactly(buffer); string hash; if (length == buffer.Length) hash = Convert.ToHexString(SHA256.HashData(buffer)); else { stream.Position = 0; hash = Convert.ToHexString(SHA256.HashData(stream)); } return new DocumentInspection(Path.GetFileName(path), kindHint, length, buffer, hash.ToLowerInvariant()); } catch { CryptographicOperations.ZeroMemory(buffer); throw; }
    }
    public InspectionLayer GetLayer(int depth)
    {
        ObjectDisposedException.ThrowIf(disposed, this); if (depth is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(depth)); if (layers[depth] is not null) return layers[depth]; return layers[depth] = depth switch { 1 => TextLayer(1, "结构令牌", "text/plain; charset=utf-8", BuildTokens()), 2 => BinaryLayer(2, "Brotli 压缩层", "application/x-brotli", Compress()), 3 => BinaryLayer(3, "分块 SHA-256", "application/x-fox-sha256-segments", SegmentHashes()), _ => throw new ArgumentOutOfRangeException(nameof(depth)) };
    }
    private static InspectionLayer BinaryLayer(int depth, string name, string encoding, byte[] data) => new(depth, name, encoding, data, data);
    private static InspectionLayer TextLayer(int depth, string name, string encoding, string text) { byte[] data = Encoding.UTF8.GetBytes(text); return new InspectionLayer(depth, name, encoding, data, data); }
    private string BuildTokens()
    {
        var text = new StringBuilder(); text.Append("FOXDEPTH1\nname=").Append(Name).Append("\nhint=").Append(KindHint).Append("\nlength=").Append(TotalLength).Append("\nanalyzed=").Append(original.Length).Append("\nsha256=").Append(Sha256).Append('\n'); for (int offset = 0, index = 0; offset < original.Length; offset += ChunkSize, index++) { var chunk = original.AsMemory(offset, Math.Min(ChunkSize, original.Length - offset)); string hash = Convert.ToHexString(SHA256.HashData(chunk.Span)).ToLowerInvariant(); string sample = new string(chunk.Span[..Math.Min(24, chunk.Length)].ToArray().Select(value => value is >= 32 and <= 126 ? (char)value : '.').ToArray()); text.Append(index.ToString("D6")).Append(" offset=0x").Append(offset.ToString("X8")).Append(" length=").Append(chunk.Length).Append(" sha256=").Append(hash).Append(" sample=").Append(sample).Append('\n'); } return text.ToString();
    }
    private byte[] Compress() { using var output = new MemoryStream(); using (var brotli = new BrotliStream(output, CompressionLevel.Fastest, true)) brotli.Write(original); return output.ToArray(); }
    private byte[] SegmentHashes() { int count = (original.Length + ChunkSize - 1) / ChunkSize; byte[] result = new byte[count * 32]; for (int offset = 0, index = 0; offset < original.Length; offset += ChunkSize, index++) { int length = Math.Min(ChunkSize, original.Length - offset); SHA256.HashData(original.AsSpan(offset, length), result.AsSpan(index * 32, 32)); } return result; }
    public void Dispose() { if (disposed) return; disposed = true; CryptographicOperations.ZeroMemory(original); foreach (var layer in layers) if (layer?.Owned is byte[] owned && !ReferenceEquals(owned, original)) CryptographicOperations.ZeroMemory(owned); }
}

public static class DepthArchive
{
    public const string OriginalName = "00-original.bin", TokensName = "01-tokens.txt", CompressedName = "02-content.br", HashesName = "03-segments.sha256", ManifestName = "04-manifest.json";
    public static IReadOnlyList<FoxBlockInput> CreateInputs(DocumentInspection inspection)
    {
        if (inspection.IsTruncated) throw new InvalidOperationException("A truncated inspection cannot be archived"); var layers = Enumerable.Range(0, 4).Select(inspection.GetLayer).ToArray(); var manifest = new Manifest { Schema = "fox-depth-1", Name = inspection.Name, KindHint = inspection.KindHint, OriginalLength = inspection.TotalLength, OriginalSha256 = inspection.Sha256, ChunkSize = DocumentInspection.ChunkSize, Compression = "brotli", LayerSha256 = layers.Select(layer => Convert.ToHexString(SHA256.HashData(layer.Data.Span)).ToLowerInvariant()).ToArray() }; byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest); return [new FoxBlockInput(OriginalName, "binary", inspection.GetLayer(0).Data), new FoxBlockInput(TokensName, "word", inspection.GetLayer(1).Data), new FoxBlockInput(CompressedName, "binary", inspection.GetLayer(2).Data), new FoxBlockInput(HashesName, "binary", inspection.GetLayer(3).Data), new FoxBlockInput(ManifestName, "word", manifestBytes)];
    }
    public static void Verify(IReadOnlyDictionary<string, ReadOnlyMemory<byte>> entries)
    {
        string[] required = [OriginalName, TokensName, CompressedName, HashesName, ManifestName]; if (required.Any(name => !entries.ContainsKey(name))) throw new FormatException("Incomplete depth archive"); Manifest manifest = JsonSerializer.Deserialize<Manifest>(entries[ManifestName].Span) ?? throw new FormatException("Missing manifest"); if (manifest.Schema != "fox-depth-1" || manifest.Compression != "brotli" || manifest.ChunkSize != DocumentInspection.ChunkSize || manifest.LayerSha256 is null || manifest.LayerSha256.Length != 4 || manifest.OriginalLength < 0 || manifest.OriginalLength > 64 * 1048576 || entries[OriginalName].Length != manifest.OriginalLength) throw new FormatException("Invalid depth manifest"); for (int i = 0; i < 4; i++) if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(manifest.LayerSha256[i]), SHA256.HashData(entries[required[i]].Span))) throw new InvalidDataException("Depth layer hash mismatch"); byte[] original = entries[OriginalName].ToArray(); try { if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(manifest.OriginalSha256), SHA256.HashData(original))) throw new InvalidDataException("Original hash mismatch"); using var inspection = DocumentInspection.FromBytes(manifest.Name, manifest.KindHint, original); if (!inspection.GetLayer(1).Data.Span.SequenceEqual(entries[TokensName].Span) || !inspection.GetLayer(3).Data.Span.SequenceEqual(entries[HashesName].Span)) throw new InvalidDataException("Token or segment hash mismatch"); using var compressed = new MemoryStream(entries[CompressedName].ToArray(), false); using var brotli = new BrotliStream(compressed, CompressionMode.Decompress); using var output = new MemoryStream((int)manifest.OriginalLength); byte[] copyBuffer = new byte[81920]; while (true) { int read = brotli.Read(copyBuffer, 0, copyBuffer.Length); if (read == 0) break; if (output.Length + read > original.Length) throw new InvalidDataException("Brotli output exceeds manifest length"); output.Write(copyBuffer, 0, read); } if (output.Length != original.Length || !output.ToArray().AsSpan().SequenceEqual(original)) throw new InvalidDataException("Brotli payload mismatch"); } finally { CryptographicOperations.ZeroMemory(original); }
    }
    private sealed class Manifest { public string Schema { get; set; } = ""; public string Name { get; set; } = ""; public string KindHint { get; set; } = ""; public long OriginalLength { get; set; } public string OriginalSha256 { get; set; } = ""; public int ChunkSize { get; set; } public string Compression { get; set; } = ""; public string[] LayerSha256 { get; set; } = []; }
}
