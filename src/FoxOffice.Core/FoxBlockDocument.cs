using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FoxOffice.Core;

public sealed record FoxBlockInput(string Name, string Kind, ReadOnlyMemory<byte> Data);
public sealed record FoxBlockEntry(string Name, string Kind, int Offset, int Length, string Sha256);

/// <summary>A fixed-size encrypted container. Absolute process addresses are deliberately excluded from signatures.</summary>
public sealed class FoxBlockDocument : IDisposable
{
    public const int Alignment = 4096;
    private const int HeaderSize = 64, ManifestRegion = 65536, Iterations = 600_000;
    private static readonly byte[] Magic = "FOXBLK01"u8.ToArray();
    private static readonly JsonSerializerOptions JsonOptions = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private readonly byte[] plaintext; private Manifest manifest; private bool disposed;
    public int BucketSize { get; }
    public string KindHint => manifest.KindHint;
    public IReadOnlyList<FoxBlockEntry> Entries => manifest.Entries;
    public bool HasLayoutSignature => manifest.LayoutSignature is not null;
    private FoxBlockDocument(byte[] plaintext, Manifest manifest, int bucket) { this.plaintext = plaintext; this.manifest = manifest; BucketSize = bucket; }
    public static bool IsSupportedBucket(int bytes) => bytes is 1 * 1048576 or 4 * 1048576 or 16 * 1048576 or 64 * 1048576 or 256 * 1048576;
    public void BindKind(string kindHint)
    {
        ObjectDisposedException.ThrowIf(disposed, this); ValidateKind(kindHint); if (kindHint != manifest.KindHint) { manifest.KindHint = kindHint; manifest.LayoutSignature = null; }
    }
    public ReadOnlyMemory<byte> ReadEntry(string name)
    {
        ObjectDisposedException.ThrowIf(disposed, this); var entry = manifest.Entries.FirstOrDefault(e => e.Name == name) ?? throw new KeyNotFoundException("Entry not found."); return plaintext.AsMemory(entry.Offset, entry.Length);
    }
    public void Save(string path, string password, RSA? layoutSigner = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this); var items = manifest.Entries.Select(e => new FoxBlockInput(e.Name, e.Kind, plaintext.AsMemory(e.Offset, e.Length))).ToList(); Create(path, password, BucketSize, manifest.KindHint, items, layoutSigner);
    }
    public bool? VerifyLayoutSignature(RSA publicKey)
    {
        ObjectDisposedException.ThrowIf(disposed, this); ArgumentNullException.ThrowIfNull(publicKey); if (manifest.LayoutSignature is null) return null;
        byte[] signature; try { signature = Convert.FromBase64String(manifest.LayoutSignature); } catch (FormatException) { return false; }
        return publicKey.VerifyHash(LayoutDigest(manifest, BucketSize), signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
    }
    public static void Create(string path, string password, int bucketSize, string kindHint, IEnumerable<FoxBlockInput> inputs, RSA? layoutSigner = null)
    {
        if (!IsSupportedBucket(bucketSize)) throw new ArgumentOutOfRangeException(nameof(bucketSize)); ValidatePassword(password); ValidateKind(kindHint); ArgumentNullException.ThrowIfNull(inputs);
        var items = inputs.ToList(); if (items.Count is 0 or > 1024) throw new ArgumentException("A block must contain 1–1024 entries."); int plainLength = bucketSize - HeaderSize, offset = ManifestRegion; var entries = new List<FoxBlockEntry>(items.Count); var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            ValidateName(item.Name); ValidateKind(item.Kind); if (!names.Add(item.Name)) throw new ArgumentException("Entry names must be unique."); offset = Align(offset); if (item.Data.Length > plainLength - offset) throw new ArgumentException("Content exceeds the selected fixed bucket; choose a larger bucket.");
            entries.Add(new(item.Name, item.Kind, offset, item.Data.Length, Convert.ToHexString(SHA256.HashData(item.Data.Span)))); offset = checked(offset + item.Data.Length);
        }
        var manifest = new Manifest { KindHint = kindHint, Entries = entries }; if (layoutSigner is not null) manifest.LayoutSignature = Convert.ToBase64String(layoutSigner.SignHash(LayoutDigest(manifest, bucketSize), HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(manifest, JsonOptions); if (json.Length > ManifestRegion - 4) throw new ArgumentException("Encrypted manifest exceeds its fixed region.");
        var plain = GC.AllocateUninitializedArray<byte>(plainLength, pinned: true); RandomNumberGenerator.Fill(plain); BinaryPrimitives.WriteInt32LittleEndian(plain, json.Length); json.CopyTo(plain.AsSpan(4)); for (int i = 0; i < items.Count; i++) items[i].Data.CopyTo(plain.AsMemory(entries[i].Offset, entries[i].Length));
        byte[] passwordBytes = Encoding.UTF8.GetBytes(password), salt = RandomNumberGenerator.GetBytes(16), nonce = RandomNumberGenerator.GetBytes(12), key = Array.Empty<byte>(), cipher = new byte[plainLength];
        try
        {
            key = Rfc2898DeriveBytes.Pbkdf2(passwordBytes, salt, Iterations, HashAlgorithmName.SHA256, 32); byte[] header = new byte[HeaderSize]; Magic.CopyTo(header, 0); BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), bucketSize); BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(12), Iterations); salt.CopyTo(header, 16); nonce.CopyTo(header, 32);
            using (var aes = new AesGcm(key, 16)) aes.Encrypt(nonce, plain, cipher, header.AsSpan(48, 16), header.AsSpan(0, 48)); WriteNoReplace(path, header, cipher);
        }
        finally { CryptographicOperations.ZeroMemory(plain); CryptographicOperations.ZeroMemory(cipher); CryptographicOperations.ZeroMemory(key); CryptographicOperations.ZeroMemory(passwordBytes); }
    }
    public static FoxBlockDocument Open(string path, string password)
    {
        ValidatePassword(password); using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan); if (stream.Length > int.MaxValue || !IsSupportedBucket((int)stream.Length)) throw new InvalidDataException("Not a supported fixed-size FoxBlock."); int bucket = (int)stream.Length; byte[] file = new byte[bucket]; stream.ReadExactly(file); ReadOnlySpan<byte> header = file.AsSpan(0, HeaderSize);
        if (!header[..8].SequenceEqual(Magic) || BinaryPrimitives.ReadInt32LittleEndian(header[8..]) != bucket) throw new InvalidDataException("Invalid FoxBlock header."); int iterations = BinaryPrimitives.ReadInt32LittleEndian(header[12..]); if (iterations is < 100_000 or > 2_000_000) throw new InvalidDataException("Unsafe KDF parameters."); byte[] passwordBytes = Encoding.UTF8.GetBytes(password), key = Array.Empty<byte>(), plain = GC.AllocateUninitializedArray<byte>(bucket - HeaderSize, pinned: true);
        try
        {
            key = Rfc2898DeriveBytes.Pbkdf2(passwordBytes, header.Slice(16, 16), iterations, HashAlgorithmName.SHA256, 32); using (var aes = new AesGcm(key, 16)) { try { aes.Decrypt(header.Slice(32, 12), file.AsSpan(HeaderSize), header.Slice(48, 16), plain, header.Slice(0, 48)); } catch (CryptographicException ex) { throw new CryptographicException("密码错误或 FoxBlock 已损坏。", ex); } }
            var manifest = ParseAndValidate(plain, bucket); return new FoxBlockDocument(plain, manifest, bucket);
        }
        catch { CryptographicOperations.ZeroMemory(plain); throw; }
        finally { CryptographicOperations.ZeroMemory(file); CryptographicOperations.ZeroMemory(key); CryptographicOperations.ZeroMemory(passwordBytes); }
    }
    private static Manifest ParseAndValidate(byte[] plain, int bucket)
    {
        int length = BinaryPrimitives.ReadInt32LittleEndian(plain); if (length < 2 || length > ManifestRegion - 4) throw new InvalidDataException("Invalid manifest length."); Manifest manifest; try { manifest = JsonSerializer.Deserialize<Manifest>(plain.AsSpan(4, length), JsonOptions) ?? throw new InvalidDataException("Missing manifest."); } catch (JsonException ex) { throw new InvalidDataException("Invalid manifest.", ex); }
        if (manifest.Version != 1 || manifest.Align != Alignment || manifest.Entries is null || manifest.Entries.Count > 1024) throw new InvalidDataException("Unsupported manifest."); ValidateKind(manifest.KindHint); var names = new HashSet<string>(StringComparer.Ordinal); int previousEnd = ManifestRegion;
        foreach (var entry in manifest.Entries.OrderBy(e => e.Offset)) { ValidateName(entry.Name); ValidateKind(entry.Kind); if (!names.Add(entry.Name) || entry.Offset < ManifestRegion || entry.Offset % Alignment != 0 || entry.Length < 0 || entry.Offset > plain.Length - entry.Length || entry.Offset < previousEnd || entry.Sha256?.Length != 64) throw new InvalidDataException("Invalid or overlapping entry layout."); if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(entry.Sha256.ToUpperInvariant()), Encoding.ASCII.GetBytes(Convert.ToHexString(SHA256.HashData(plain.AsSpan(entry.Offset, entry.Length)))))) throw new InvalidDataException("Entry hash mismatch."); previousEnd = entry.Offset + entry.Length; }
        if (manifest.LayoutSignature is not null && manifest.LayoutSignature.Length > 4096) throw new InvalidDataException("Invalid layout signature."); _ = bucket; return manifest;
    }
    private static byte[] LayoutDigest(Manifest manifest, int bucket)
    {
        using var stream = new MemoryStream(); using (var writer = new BinaryWriter(stream, Encoding.UTF8, true)) { writer.Write(Encoding.ASCII.GetBytes("FOXBLOCK-LAYOUT-V1")); writer.Write(bucket); writer.Write(Alignment); WriteString(writer, manifest.KindHint); writer.Write(manifest.Entries.Count); foreach (var e in manifest.Entries) { writer.Write(e.Offset); writer.Write(e.Length); WriteString(writer, e.Name); WriteString(writer, e.Kind); writer.Write(Convert.FromHexString(e.Sha256)); } } return SHA256.HashData(stream.GetBuffer().AsSpan(0, checked((int)stream.Length)));
    }
    private static void WriteString(BinaryWriter writer, string value) { byte[] bytes = Encoding.UTF8.GetBytes(value); writer.Write(bytes.Length); writer.Write(bytes); }
    private static int Align(int value) => checked((value + Alignment - 1) & ~(Alignment - 1));
    private static void ValidateName(string name) { if (string.IsNullOrWhiteSpace(name) || Encoding.UTF8.GetByteCount(name) > 255 || name.Any(char.IsControl)) throw new ArgumentException("Invalid entry name."); }
    private static void ValidateKind(string kind) { if (string.IsNullOrWhiteSpace(kind) || kind.Length > 32 || kind.Any(char.IsControl)) throw new ArgumentException("Invalid kind hint."); }
    private static void ValidatePassword(string password) { if (password is null || Encoding.UTF8.GetByteCount(password) is < 12 or > 1024) throw new ArgumentException("Password must contain 12–1024 UTF-8 bytes."); }
    private static void WriteNoReplace(string path, byte[] header, byte[] cipher)
    {
        string full = Path.GetFullPath(path); Directory.CreateDirectory(Path.GetDirectoryName(full)!); string temp = full + ".tmp." + Guid.NewGuid().ToString("N"); try { using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough)) { output.Write(header); output.Write(cipher); output.Flush(true); } File.Move(temp, full, false); } finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public void Dispose() { if (disposed) return; CryptographicOperations.ZeroMemory(plaintext); disposed = true; GC.SuppressFinalize(this); }
    private sealed class Manifest { public int Version { get; set; } = 1; public int Align { get; set; } = Alignment; public string KindHint { get; set; } = "unspecified"; public List<FoxBlockEntry> Entries { get; set; } = []; public string? LayoutSignature { get; set; } }
}
