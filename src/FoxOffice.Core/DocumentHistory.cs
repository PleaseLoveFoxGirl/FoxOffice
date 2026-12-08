using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FoxOffice.Core;

public sealed record DocumentVersion(string Id, DateTimeOffset CreatedUtc, string SourcePath, long SourceLength, string SourceSha256, string PreviousSha256, string Comment, string RecordSha256)
{ public override string ToString() => $"{CreatedUtc:yyyy-MM-dd HH:mm:ss}  {Comment}  {SourceLength:N0} bytes  {Id}"; }

/// <summary>Hash-chained local snapshots. The chain detects edits; it is not a digital signature.</summary>
public static class DocumentHistory
{
    private const int MaximumBytes = 64 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, WriteIndented = false };
    public static string DefaultDirectory(string source) { string full = Path.GetFullPath(source); return Path.Combine(Path.GetDirectoryName(full)!, ".foxhistory", Path.GetFileName(full) + "-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full)))[..16]); }
    public static DocumentVersion Capture(string source, string historyDirectory, string comment = "")
    {
        string full = Path.GetFullPath(source); byte[] data = ReadSnapshot(full); if (comment.Length > 2000) throw new ArgumentException("Comment is too long."); Directory.CreateDirectory(historyDirectory); string lockPath = Path.Combine(historyDirectory, ".lock");
        using var lockStream = AcquireLock(lockPath, TimeSpan.FromSeconds(15)); if (!Verify(historyDirectory)) throw new InvalidDataException("Existing history failed verification."); var records = ReadRecords(historyDirectory); if (records.Count >= 1000) throw new InvalidDataException("History limit reached; archive it before creating more versions."); string previous = records.Count == 0 ? new string('0', 64) : records[^1].RecordSha256;
        string id = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'") + "-" + Guid.NewGuid().ToString("N"); var manifest = new Manifest { Id = id, CreatedUtc = DateTimeOffset.UtcNow, SourcePath = full, SourceLength = data.LongLength, SourceSha256 = Convert.ToHexString(SHA256.HashData(data)), PreviousSha256 = previous, Comment = comment };
        byte[] compressed = Compress(data); try { AtomicFiles.WriteAllBytes(Path.Combine(historyDirectory, id + ".br"), compressed, false, false); manifest.ContentSha256 = Convert.ToHexString(SHA256.HashData(compressed)); manifest.RecordSha256 = ComputeRecordHash(manifest); AtomicFiles.WriteAllText(Path.Combine(historyDirectory, id + ".json"), JsonSerializer.Serialize(manifest, JsonOptions), false, false); return ToVersion(manifest); }
        finally { CryptographicOperations.ZeroMemory(data); CryptographicOperations.ZeroMemory(compressed); }
    }
    public static IReadOnlyList<DocumentVersion> List(string historyDirectory) => ReadRecords(historyDirectory).Select(ToVersion).ToList();
    public static bool Verify(string historyDirectory) { try { var records = ReadRecords(historyDirectory); string previous = new string('0', 64); foreach (var record in records) { if (record.PreviousSha256 != previous || !Fixed(record.RecordSha256, ComputeRecordHash(record))) return false; byte[] compressed = File.ReadAllBytes(Path.Combine(historyDirectory, record.Id + ".br")); if (!Fixed(record.ContentSha256, Hash(compressed))) return false; byte[] data = Decompress(compressed); if (data.LongLength != record.SourceLength || !Fixed(record.SourceSha256, Hash(data))) return false; previous = record.RecordSha256; } return true; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or CryptographicException or ArgumentException) { return false; } }
    public static void Restore(string historyDirectory, string id, string output)
    {
        if (!Verify(historyDirectory)) throw new InvalidDataException("History verification failed; restore was not attempted."); var record = ReadRecords(historyDirectory).SingleOrDefault(item => item.Id == id) ?? throw new KeyNotFoundException("Version not found."); byte[] data = Decompress(File.ReadAllBytes(Path.Combine(historyDirectory, id + ".br"))); try { AtomicFiles.WriteAllBytes(output, data, false, false); } finally { CryptographicOperations.ZeroMemory(data); }
    }
    private static List<Manifest> ReadRecords(string directory)
    {
        if (!Directory.Exists(directory)) return []; var records = new List<Manifest>(); foreach (string path in Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)) { var item = JsonSerializer.Deserialize<Manifest>(AtomicFiles.ReadAllText(path, 1024 * 1024), JsonOptions) ?? throw new InvalidDataException("Invalid history record."); Validate(item, Path.GetFileNameWithoutExtension(path)); records.Add(item); } return records.OrderBy(item => item.CreatedUtc).ThenBy(item => item.Id, StringComparer.Ordinal).ToList();
    }
    private static void Validate(Manifest item, string fileId)
    {
        if (item.Version != 1 || item.Id != fileId || item.Id.Length > 128 || item.Id.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not 'T' and not 'Z') || item.SourcePath.Length > 32768 || item.Comment.Length > 2000 || item.SourceLength is < 0 or > MaximumBytes || item.PreviousSha256.Length != 64 || item.SourceSha256.Length != 64 || item.ContentSha256.Length != 64 || item.RecordSha256.Length != 64) throw new InvalidDataException("Invalid history metadata.");
    }
    private static string ComputeRecordHash(Manifest item) { var copy = new Manifest { Id = item.Id, CreatedUtc = item.CreatedUtc, SourcePath = item.SourcePath, SourceLength = item.SourceLength, SourceSha256 = item.SourceSha256, PreviousSha256 = item.PreviousSha256, Comment = item.Comment, ContentSha256 = item.ContentSha256, RecordSha256 = "" }; return Hash(JsonSerializer.SerializeToUtf8Bytes(copy, JsonOptions)); }
    private static DocumentVersion ToVersion(Manifest item) => new(item.Id, item.CreatedUtc, item.SourcePath, item.SourceLength, item.SourceSha256, item.PreviousSha256, item.Comment, item.RecordSha256);
    private static byte[] ReadSnapshot(string path) { using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan); if (stream.Length > MaximumBytes) throw new InvalidDataException("History snapshots are limited to 64 MiB."); byte[] data = GC.AllocateUninitializedArray<byte>((int)stream.Length); try { stream.ReadExactly(data); if (stream.ReadByte() != -1) throw new IOException("Source changed during capture."); return data; } catch { CryptographicOperations.ZeroMemory(data); throw; } }
    private static byte[] Compress(byte[] data) { using var output = new MemoryStream(); using (var brotli = new BrotliStream(output, CompressionLevel.Optimal, true)) brotli.Write(data); return output.ToArray(); }
    private static byte[] Decompress(byte[] compressed) { using var input = new MemoryStream(compressed, false); using var brotli = new BrotliStream(input, CompressionMode.Decompress); using var output = new MemoryStream(); byte[] buffer = new byte[65536]; while (true) { int read = brotli.Read(buffer); if (read == 0) break; if (output.Length + read > MaximumBytes) throw new InvalidDataException("History snapshot exceeds 64 MiB."); output.Write(buffer, 0, read); } return output.ToArray(); }
    private static FileStream AcquireLock(string path, TimeSpan timeout) { DateTime deadline = DateTime.UtcNow + timeout; while (true) { try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); } catch (IOException) { if (DateTime.UtcNow >= deadline) throw new TimeoutException("History is locked by another writer."); Thread.Sleep(50); } } }
    private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)); private static bool Fixed(string left, string right) => left.Length == 64 && right.Length == 64 && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(left), Encoding.ASCII.GetBytes(right));
    private sealed class Manifest { public int Version { get; set; } = 1; public string Id { get; set; } = ""; public DateTimeOffset CreatedUtc { get; set; } public string SourcePath { get; set; } = ""; public long SourceLength { get; set; } public string SourceSha256 { get; set; } = ""; public string PreviousSha256 { get; set; } = ""; public string Comment { get; set; } = ""; public string ContentSha256 { get; set; } = ""; public string RecordSha256 { get; set; } = ""; }
}
