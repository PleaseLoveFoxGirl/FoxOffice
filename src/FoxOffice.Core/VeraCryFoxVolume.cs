using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FoxOffice.Core;

public sealed record VeraCryFoxVolumeEntry(string Name, int Length, string Sha256);

/// <summary>
/// VeraCryFox Lifox-AEAD research volume with authenticated encrypted manifests.
/// It mounts into the FoxSuite panel, not into the operating-system filesystem.
/// </summary>
public sealed class VeraCryFoxVolume : IDisposable
{
    public const int MaximumPayload = 64 * 1024 * 1024, MaximumFiles = 1024;
    private const int HeaderSize = 80, Iterations = 600_000;
    private static readonly byte[] Magic = "VCFVOL1\0"u8.ToArray();
    private static readonly JsonSerializerOptions JsonOptions = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private byte[] payload;
    private bool disposed;

    private VeraCryFoxVolume(byte[] payload, IReadOnlyList<VeraCryFoxVolumeEntry> entries)
    { this.payload = payload; Entries = entries; }

    public IReadOnlyList<VeraCryFoxVolumeEntry> Entries { get; }

    public static void Create(string output, string password, IReadOnlyList<string> files)
    {
        var inputs = ReadFiles(files);
        try { CreateFromInputs(output, password, inputs); }
        finally { Zero(inputs); }
    }

    public static VeraCryFoxVolume Open(string input, string password)
    {
        LifoxEngine.RequireSelfTest(); ValidatePassword(password);
        byte[] file = ReadFile(input, MaximumPayload + HeaderSize + 16);
        byte[]? plain = null;
        try
        {
            if (file.Length < HeaderSize + 16 || !file.AsSpan(0, 8).SequenceEqual(Magic) ||
                BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(8)) != 1 || BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(12)) != 1 ||
                BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(16)) != Iterations || BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(20)) != 0 ||
                !file.AsSpan(72, 8).SequenceEqual(new byte[8])) throw new InvalidDataException("Invalid VeraCryFox volume header.");
            long length = BinaryPrimitives.ReadInt64BigEndian(file.AsSpan(24));
            if (length < 0 || length > MaximumPayload || file.Length != HeaderSize + length + 16) throw new InvalidDataException("Invalid VeraCryFox volume length.");
            byte[] passwordBytes = Encoding.UTF8.GetBytes(password), key = Array.Empty<byte>();
            try
            {
                key = Rfc2898DeriveBytes.Pbkdf2(passwordBytes, file.AsSpan(32, 16), Iterations, HashAlgorithmName.SHA256, 32);
                plain = LifoxEngine.Open(key, file.AsSpan(48, 24), file.AsSpan(0, HeaderSize), file.AsSpan(HeaderSize));
            }
            finally { CryptographicOperations.ZeroMemory(passwordBytes); CryptographicOperations.ZeroMemory(key); }
            var entries = ValidatePayload(plain);
            return new VeraCryFoxVolume(plain, entries);
        }
        catch { if (plain is not null) CryptographicOperations.ZeroMemory(plain); throw; }
        finally { CryptographicOperations.ZeroMemory(file); }
    }

    public byte[] ReadEntry(string name)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        int index = Entries.ToList().FindIndex(x => string.Equals(x.Name, name, StringComparison.Ordinal));
        if (index < 0) throw new KeyNotFoundException("Volume entry not found.");
        using var archive = OpenArchive(payload);
        return ReadZipEntry(archive.GetEntry(StoredName(index)) ?? throw new InvalidDataException("Volume entry is missing."), Entries[index].Length);
    }

    public void ExtractTo(string directory)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        string full = Path.GetFullPath(directory); Directory.CreateDirectory(full);
        for (int i = 0; i < Entries.Count; i++)
        {
            byte[] data = ReadEntry(Entries[i].Name);
            try { AtomicFiles.WriteAllBytes(Path.Combine(full, $"{i:D4}-{SafeName(Entries[i].Name)}"), data, false, false); }
            finally { CryptographicOperations.ZeroMemory(data); }
        }
    }

    public static void AddFiles(string input, string output, string password, IReadOnlyList<string> files)
    {
        if (string.Equals(Path.GetFullPath(input), Path.GetFullPath(output), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new ArgumentException("Volume updates must be written to a new file.");
        using var volume = Open(input, password);
        var inputs = new List<VolumeInput>();
        try
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in volume.Entries) { names.Add(entry.Name); inputs.Add(new(entry.Name, volume.ReadEntry(entry.Name))); }
            var additions = ReadFiles(files);
            try
            {
                foreach (var inputFile in additions)
                {
                    if (!names.Add(inputFile.Name)) throw new ArgumentException("Duplicate volume entry: " + inputFile.Name);
                    inputs.Add(inputFile);
                }
                CreateFromInputs(output, password, inputs);
            }
            finally { Zero(additions); }
        }
        finally { Zero(inputs); }
    }

    private static void CreateFromInputs(string output, string password, List<VolumeInput> inputs)
    {
        LifoxEngine.RequireSelfTest(); ValidatePassword(password);
        if (inputs.Count > MaximumFiles) throw new ArgumentException($"A volume can contain at most {MaximumFiles} files.");
        byte[] payload = BuildPayload(inputs), header = new byte[HeaderSize], key = Array.Empty<byte>(), passwordBytes = Encoding.UTF8.GetBytes(password);
        try
        {
            Magic.CopyTo(header, 0); BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(8), 1); BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(12), 1);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(16), Iterations); BinaryPrimitives.WriteInt64BigEndian(header.AsSpan(24), payload.Length);
            PhysicalEntropy.Generate(16).Bytes.CopyTo(header, 32); PhysicalEntropy.Generate(24).Bytes.CopyTo(header, 48);
            key = Rfc2898DeriveBytes.Pbkdf2(passwordBytes, header.AsSpan(32, 16), Iterations, HashAlgorithmName.SHA256, 32);
            byte[] sealedData = LifoxEngine.Seal(key, header.AsSpan(48, 24), header, payload);
            try { AtomicFiles.WriteAllBytes(output, [.. header, .. sealedData], false, false); }
            finally { CryptographicOperations.ZeroMemory(sealedData); }
        }
        finally { CryptographicOperations.ZeroMemory(payload); CryptographicOperations.ZeroMemory(key); CryptographicOperations.ZeroMemory(passwordBytes); CryptographicOperations.ZeroMemory(header); }
    }

    private static byte[] BuildPayload(List<VolumeInput> inputs)
    {
        long total = 0;
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var input in inputs)
        {
            ValidateName(input.Name); if (!names.Add(input.Name)) throw new ArgumentException("Duplicate volume entry: " + input.Name);
            total = checked(total + input.Data.Length); if (total > MaximumPayload / 2) throw new InvalidDataException("Volume file content exceeds 32 MiB.");
        }
        var manifest = new Manifest { Entries = inputs.Select((x, i) => new ManifestEntry { Name = x.Name, StoredName = StoredName(i), Length = x.Data.Length, Sha256 = Convert.ToHexString(SHA256.HashData(x.Data)) }).ToList() };
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, true, Encoding.UTF8))
        {
            var manifestEntry = archive.CreateEntry("manifest.json", CompressionLevel.NoCompression);
            using (var writer = new StreamWriter(manifestEntry.Open(), new UTF8Encoding(false))) writer.Write(JsonSerializer.Serialize(manifest, JsonOptions));
            for (int i = 0; i < inputs.Count; i++)
            {
                var entry = archive.CreateEntry(StoredName(i), CompressionLevel.NoCompression);
                using var stream = entry.Open(); stream.Write(inputs[i].Data);
            }
        }
        if (memory.Length > MaximumPayload) throw new InvalidDataException("Encrypted volume payload exceeds 64 MiB.");
        return memory.ToArray();
    }

    private static IReadOnlyList<VeraCryFoxVolumeEntry> ValidatePayload(byte[] payload)
    {
        using var archive = OpenArchive(payload);
        if (archive.Entries.Count > MaximumFiles + 1) throw new InvalidDataException("Too many volume entries.");
        var manifestEntry = archive.GetEntry("manifest.json") ?? throw new InvalidDataException("Volume manifest is missing.");
        if (manifestEntry.Length is < 0 or > 1024 * 1024) throw new InvalidDataException("Invalid or oversized volume manifest.");
        var manifest = JsonSerializer.Deserialize<Manifest>(ReadZipEntry(manifestEntry, checked((int)manifestEntry.Length)), JsonOptions) ?? throw new InvalidDataException("Invalid volume manifest.");
        if (manifest.Version != 1 || manifest.Entries is null || manifest.Entries.Count > MaximumFiles || archive.Entries.Count != manifest.Entries.Count + 1) throw new InvalidDataException("Invalid volume manifest layout.");
        var result = new List<VeraCryFoxVolumeEntry>(); var names = new HashSet<string>(StringComparer.Ordinal); long total = 0;
        for (int i = 0; i < manifest.Entries.Count; i++)
        {
            var entry = manifest.Entries[i];
            ValidateName(entry.Name); if (entry.StoredName != StoredName(i) || entry.Length < 0 || entry.Length > MaximumPayload || entry.Sha256?.Length != 64 || !names.Add(entry.Name)) throw new InvalidDataException("Invalid volume entry metadata.");
            total = checked(total + entry.Length); if (total > MaximumPayload / 2) throw new InvalidDataException("Volume content exceeds its limit.");
            byte[] data = ReadZipEntry(archive.GetEntry(entry.StoredName) ?? throw new InvalidDataException("Volume entry is missing."), entry.Length);
            try { if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(entry.Sha256), SHA256.HashData(data))) throw new InvalidDataException("Volume entry hash mismatch."); }
            finally { CryptographicOperations.ZeroMemory(data); }
            result.Add(new(entry.Name, entry.Length, entry.Sha256));
        }
        return result;
    }

    private static List<VolumeInput> ReadFiles(IReadOnlyList<string> files)
    {
        ArgumentNullException.ThrowIfNull(files); if (files.Count > MaximumFiles) throw new ArgumentException("Too many input files.");
        var result = new List<VolumeInput>();
        try { foreach (string path in files) result.Add(new(Path.GetFileName(path), ReadFile(path, MaximumPayload / 2))); return result; }
        catch { Zero(result); throw; }
    }

    private static ZipArchive OpenArchive(byte[] payload) => new(new MemoryStream(payload, false), ZipArchiveMode.Read, false, Encoding.UTF8);

    private static byte[] ReadZipEntry(ZipArchiveEntry entry, int expected)
    {
        if (expected < 0 || expected > MaximumPayload || entry.Length != expected) throw new InvalidDataException("Invalid or oversized ZIP entry.");
        using var stream = entry.Open(); byte[] data = new byte[expected]; stream.ReadExactly(data);
        if (stream.ReadByte() != -1) throw new InvalidDataException("ZIP entry exceeds its manifest length."); return data;
    }

    private static byte[] ReadFile(string path, int maximum)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
        if (stream.Length > maximum) throw new InvalidDataException($"File exceeds {maximum} bytes.");
        byte[] data = new byte[stream.Length]; stream.ReadExactly(data); if (stream.ReadByte() != -1) throw new IOException("File changed while being read."); return data;
    }

    private static string StoredName(int index) => $"entries/{index:D4}.bin";
    private static string SafeName(string name) { string value = Path.GetFileName(name.Replace('\\', '/')); var chars = value.Select(c => Path.GetInvalidFileNameChars().Contains(c) || char.IsControl(c) ? '_' : c).ToArray(); string result = new string(chars).Trim(); return result is "" or "." or ".." ? "entry" : result; }
    private static void ValidateName(string name) { if (string.IsNullOrWhiteSpace(name) || name != SafeName(name) || Encoding.UTF8.GetByteCount(name) > 255) throw new InvalidDataException("Invalid volume entry name."); }
    private static void ValidatePassword(string password) { if (password is null || Encoding.UTF8.GetByteCount(password) is < 12 or > 1024) throw new ArgumentException("Password must contain 12–1024 UTF-8 bytes."); }
    private static void Zero(IEnumerable<VolumeInput> inputs) { foreach (var input in inputs) CryptographicOperations.ZeroMemory(input.Data); }
    public void Dispose() { if (disposed) return; CryptographicOperations.ZeroMemory(payload); payload = []; disposed = true; GC.SuppressFinalize(this); }

    private sealed record VolumeInput(string Name, byte[] Data);
    private sealed class Manifest { public int Version { get; set; } = 1; public List<ManifestEntry> Entries { get; set; } = []; }
    private sealed class ManifestEntry { public string Name { get; set; } = ""; public string StoredName { get; set; } = ""; public int Length { get; set; } public string Sha256 { get; set; } = ""; }
}
