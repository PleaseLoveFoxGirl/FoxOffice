using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FoxOffice.Core;

public sealed record FoxVaultEntry(string Name, string Kind, int Offset, int Length, string Sha256);
public sealed record FoxVaultProfile(string Label, string Password, IReadOnlyList<FoxBlockInput> Entries);

/// <summary>A fixed-size, dual-profile encrypted file container. It is not an OS-mounted filesystem.</summary>
public sealed class FoxVault : IDisposable
{
    public const int ManifestSize = 65536;
    private const int HeaderSize = 4096, SlotSize = 80, WrappedKeySize = 48, Iterations = 600_000;
    private static readonly byte[] Magic = "FOXVLT01"u8.ToArray();
    private static readonly JsonSerializerOptions JsonOptions = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private readonly string path;
    private readonly byte[] header, dataKey, plain;
    private readonly int slot;
    private Manifest manifest;
    private bool disposed;
    public int RegionSize { get; }
    public string Label => manifest.Label;
    public IReadOnlyList<FoxVaultEntry> Entries => manifest.Entries;

    private FoxVault(string path, byte[] header, byte[] dataKey, byte[] plain, Manifest manifest, int regionSize, int slot)
    { this.path = path; this.header = header; this.dataKey = dataKey; this.plain = plain; this.manifest = manifest; RegionSize = regionSize; this.slot = slot; }

    public static bool IsSupportedRegionSize(int bytes) => bytes is 1048576 or 4194304 or 16777216;

    public static void Create(string path, int regionSize, FoxVaultProfile primary, FoxVaultProfile? decoy = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path); ArgumentNullException.ThrowIfNull(primary);
        if (!IsSupportedRegionSize(regionSize)) throw new ArgumentOutOfRangeException(nameof(regionSize), "Region must be 1, 4 or 16 MiB.");
        var profiles = new[] { primary, decoy ?? new FoxVaultProfile("unused", Convert.ToHexString(RandomNumberGenerator.GetBytes(48)), []) };
        ValidatePassword(profiles[0].Password); ValidatePassword(profiles[1].Password);
        if (RandomNumberGenerator.GetInt32(2) != 0) (profiles[0], profiles[1]) = (profiles[1], profiles[0]);
        string full = Path.GetFullPath(path); Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temporary = full + ".tmp." + Guid.NewGuid().ToString("N");
        var keys = new byte[2][]; var plains = new byte[2][]; var manifests = new Manifest[2];
        try
        {
            byte[] header = new byte[HeaderSize]; RandomNumberGenerator.Fill(header); Magic.CopyTo(header, 0);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), 1); BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(12), regionSize); BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(16), Iterations);
            for (int slot = 0; slot < 2; slot++)
            {
                keys[slot] = RandomNumberGenerator.GetBytes(32); plains[slot] = BuildPlaintext(profiles[slot], regionSize, out manifests[slot]);
                int at = 32 + slot * SlotSize; byte[] salt = RandomNumberGenerator.GetBytes(16), nonce = RandomNumberGenerator.GetBytes(12), kek = Array.Empty<byte>(), passwordBytes = Encoding.UTF8.GetBytes(profiles[slot].Password);
                try
                {
                    kek = Rfc2898DeriveBytes.Pbkdf2(passwordBytes, salt, Iterations, HashAlgorithmName.SHA256, 32);
                    salt.CopyTo(header, at); nonce.CopyTo(header, at + 16);
                    using var aes = new AesGcm(kek, 16); aes.Encrypt(nonce, keys[slot], header.AsSpan(at + 28, 32), header.AsSpan(at + 60, 16), KeyWrapAad(slot));
                }
                finally { CryptographicOperations.ZeroMemory(kek); CryptographicOperations.ZeroMemory(passwordBytes); }
            }
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough))
            {
                stream.Write(header); stream.Flush(true);
                for (int slot = 0; slot < 2; slot++)
                {
                    byte[] nonce = RandomNumberGenerator.GetBytes(12), tag = new byte[16], cipher = new byte[regionSize];
                    try { using (var aes = new AesGcm(keys[slot], 16)) aes.Encrypt(nonce, plains[slot], cipher, tag, header); stream.Write(nonce); stream.Write(tag); stream.Write(cipher); }
                    finally { CryptographicOperations.ZeroMemory(cipher); CryptographicOperations.ZeroMemory(tag); }
                }
                stream.Flush(true);
            }
            File.Move(temporary, full, false);
        }
        finally
        {
            foreach (byte[]? key in keys) if (key is not null) CryptographicOperations.ZeroMemory(key);
            foreach (byte[]? plain in plains) if (plain is not null) CryptographicOperations.ZeroMemory(plain);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public static FoxVault Open(string path, string password)
    {
        ValidatePassword(password); string full = Path.GetFullPath(path);
        using var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
        if (stream.Length < HeaderSize + 3 || stream.Length > HeaderSize + 2L * 16777216) throw new InvalidDataException("Invalid vault length.");
        byte[] header = new byte[HeaderSize]; stream.ReadExactly(header);
        if (!header.AsSpan(0, 8).SequenceEqual(Magic) || BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(8)) != 1) throw new InvalidDataException("Invalid vault header.");
        int regionSize = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(12)); int iterations = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(16));
        if (!IsSupportedRegionSize(regionSize) || iterations is < 100_000 or > 2_000_000 || stream.Length != HeaderSize + 2L * regionSize + 2L * 28) throw new InvalidDataException("Unsupported vault parameters.");
        byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
        try
        {
            for (int slot = 0; slot < 2; slot++)
            {
                int at = 32 + slot * SlotSize; byte[] kek = Array.Empty<byte>(), dataKey = new byte[32], plain = GC.AllocateUninitializedArray<byte>(regionSize, pinned: true);
                try
                {
                    kek = Rfc2898DeriveBytes.Pbkdf2(passwordBytes, header.AsSpan(at, 16), iterations, HashAlgorithmName.SHA256, 32);
                    using (var aes = new AesGcm(kek, 16)) aes.Decrypt(header.AsSpan(at + 16, 12), header.AsSpan(at + 28, 32), header.AsSpan(at + 60, 16), dataKey, KeyWrapAad(slot));
                    long position = HeaderSize + (long)slot * (regionSize + 28); _ = stream.Seek(position, SeekOrigin.Begin);
                    byte[] nonce = new byte[12], tag = new byte[16], cipher = new byte[regionSize]; stream.ReadExactly(nonce); stream.ReadExactly(tag); stream.ReadExactly(cipher);
                    try { using (var aes = new AesGcm(dataKey, 16)) aes.Decrypt(nonce, cipher, tag, plain, header); var manifest = ParseAndValidate(plain, regionSize); CryptographicOperations.ZeroMemory(cipher); return new FoxVault(full, header, dataKey, plain, manifest, regionSize, slot); }
                    catch (Exception ex) when (ex is CryptographicException or InvalidDataException or JsonException) { CryptographicOperations.ZeroMemory(cipher); }
                }
                catch (CryptographicException) { }
                finally { CryptographicOperations.ZeroMemory(kek); }
                CryptographicOperations.ZeroMemory(dataKey); CryptographicOperations.ZeroMemory(plain);
            }
            throw new CryptographicException("密码错误或 FoxVault 已损坏。");
        }
        finally { CryptographicOperations.ZeroMemory(passwordBytes); }
    }

    public ReadOnlyMemory<byte> ReadEntry(string name)
    {
        ObjectDisposedException.ThrowIf(disposed, this); var entry = manifest.Entries.FirstOrDefault(e => e.Name == name) ?? throw new KeyNotFoundException("Entry not found."); return plain.AsMemory(entry.Offset, entry.Length);
    }

    public void ReplaceEntries(string label, IEnumerable<FoxBlockInput> inputs)
    {
        ObjectDisposedException.ThrowIf(disposed, this); ValidateLabel(label);
        var profile = new FoxVaultProfile(label, Convert.ToHexString(RandomNumberGenerator.GetBytes(12)), inputs.ToList()); byte[] replacement = BuildPlaintext(profile, RegionSize, out Manifest next);
        byte[] nonce = RandomNumberGenerator.GetBytes(12), tag = new byte[16], cipher = new byte[RegionSize];
        try
        {
            using (var aes = new AesGcm(dataKey, 16)) aes.Encrypt(nonce, replacement, cipher, tag, header);
            string temporary = path + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                using (var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan))
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough))
                {
                    source.CopyTo(output); output.Flush(true); output.Position = HeaderSize + (long)slot * (RegionSize + 28); output.Write(nonce); output.Write(tag); output.Write(cipher); output.Flush(true);
                }
                if (File.Exists(path)) File.Copy(path, path + ".bak", true); File.Move(temporary, path, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            CryptographicOperations.ZeroMemory(plain); replacement.CopyTo(plain); manifest = next;
        }
        finally { CryptographicOperations.ZeroMemory(replacement); CryptographicOperations.ZeroMemory(cipher); CryptographicOperations.ZeroMemory(tag); }
    }

    private static byte[] BuildPlaintext(FoxVaultProfile profile, int regionSize, out Manifest manifest)
    {
        ValidateLabel(profile.Label); ArgumentNullException.ThrowIfNull(profile.Entries); if (profile.Entries.Count > 1024) throw new ArgumentException("At most 1024 entries are supported.");
        var entries = new List<FoxVaultEntry>(profile.Entries.Count); var names = new HashSet<string>(StringComparer.Ordinal); int offset = ManifestSize;
        foreach (var item in profile.Entries)
        {
            ValidateName(item.Name); ValidateKind(item.Kind); if (!names.Add(item.Name)) throw new ArgumentException("Entry names must be unique."); offset = Align(offset);
            if (item.Data.Length > regionSize - offset) throw new ArgumentException("Content exceeds the selected vault region.");
            entries.Add(new(item.Name, item.Kind, offset, item.Data.Length, Convert.ToHexString(SHA256.HashData(item.Data.Span)))); offset = checked(offset + item.Data.Length);
        }
        manifest = new Manifest { Label = profile.Label, Entries = entries }; byte[] json = JsonSerializer.SerializeToUtf8Bytes(manifest, JsonOptions); if (json.Length > ManifestSize - 4) throw new ArgumentException("Vault manifest is too large.");
        byte[] plain = GC.AllocateUninitializedArray<byte>(regionSize, pinned: true); RandomNumberGenerator.Fill(plain); BinaryPrimitives.WriteInt32LittleEndian(plain, json.Length); json.CopyTo(plain.AsSpan(4));
        for (int i = 0; i < entries.Count; i++) profile.Entries[i].Data.CopyTo(plain.AsMemory(entries[i].Offset, entries[i].Length)); return plain;
    }

    private static Manifest ParseAndValidate(byte[] plain, int regionSize)
    {
        int length = BinaryPrimitives.ReadInt32LittleEndian(plain); if (length < 2 || length > ManifestSize - 4) throw new InvalidDataException("Invalid manifest length."); var manifest = JsonSerializer.Deserialize<Manifest>(plain.AsSpan(4, length), JsonOptions) ?? throw new InvalidDataException("Missing manifest.");
        if (manifest.Version != 1 || manifest.Entries is null || manifest.Entries.Count > 1024) throw new InvalidDataException("Unsupported manifest."); ValidateLabel(manifest.Label); var names = new HashSet<string>(StringComparer.Ordinal); int previousEnd = ManifestSize;
        foreach (var entry in manifest.Entries.OrderBy(e => e.Offset))
        {
            ValidateName(entry.Name); ValidateKind(entry.Kind); if (!names.Add(entry.Name) || entry.Offset < ManifestSize || entry.Offset % 4096 != 0 || entry.Length < 0 || entry.Offset > regionSize - entry.Length || entry.Offset < previousEnd || entry.Sha256?.Length != 64) throw new InvalidDataException("Invalid entry layout.");
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(entry.Sha256.ToUpperInvariant()), Encoding.ASCII.GetBytes(Convert.ToHexString(SHA256.HashData(plain.AsSpan(entry.Offset, entry.Length)))))) throw new InvalidDataException("Entry hash mismatch."); previousEnd = entry.Offset + entry.Length;
        }
        return manifest;
    }

    private static byte[] KeyWrapAad(int slot) => [(byte)'F', (byte)'O', (byte)'X', (byte)'V', (byte)'A', (byte)'U', (byte)'L', (byte)'T', 1, (byte)slot];
    private static int Align(int value) => checked((value + 4095) & ~4095);
    private static void ValidatePassword(string password) { if (password is null || Encoding.UTF8.GetByteCount(password) is < 12 or > 1024) throw new ArgumentException("Password must contain 12–1024 UTF-8 bytes."); }
    private static void ValidateLabel(string label) { if (string.IsNullOrWhiteSpace(label) || Encoding.UTF8.GetByteCount(label) > 128 || label.Any(char.IsControl)) throw new ArgumentException("Invalid vault label."); }
    private static void ValidateName(string name) { if (string.IsNullOrWhiteSpace(name) || Encoding.UTF8.GetByteCount(name) > 255 || name.Any(char.IsControl)) throw new ArgumentException("Invalid entry name."); }
    private static void ValidateKind(string kind) { if (string.IsNullOrWhiteSpace(kind) || kind.Length > 32 || kind.Any(char.IsControl)) throw new ArgumentException("Invalid kind hint."); }
    public void Dispose() { if (disposed) return; CryptographicOperations.ZeroMemory(plain); CryptographicOperations.ZeroMemory(dataKey); CryptographicOperations.ZeroMemory(header); disposed = true; GC.SuppressFinalize(this); }
    private sealed class Manifest { public int Version { get; set; } = 1; public string Label { get; set; } = ""; public List<FoxVaultEntry> Entries { get; set; } = []; }
}
