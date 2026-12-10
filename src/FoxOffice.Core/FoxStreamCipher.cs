using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace FoxOffice.Core;

/// <summary>
/// FOXENC2: bounded chunked AES-256-GCM with PBKDF2-HMAC-SHA256.
/// Every chunk authenticates the exact 64-byte header, chunk index, final flag
/// and plaintext length. Output is committed only after the complete stream verifies.
/// </summary>
public static class FoxStreamCipher
{
    public const int DefaultChunkSize = 1024 * 1024, MaximumChunkSize = 16 * 1024 * 1024;
    public const long MaximumPlaintextBytes = 1L << 40;
    private const int HeaderSize = 64, Iterations = 600_000, MinimumChunkSize = 64 * 1024;
    private static readonly byte[] Magic = "FOXENC2\0"u8.ToArray();

    public static async Task EncryptFileAsync(string input, string output, string password,
        int chunkSize = DefaultChunkSize, IProgress<long>? progress = null, CancellationToken cancellationToken = default)
    {
        ValidatePassword(password); ValidateChunkSize(chunkSize);
        string fullInput = Path.GetFullPath(input), fullOutput = PrepareOutput(output);
        if (string.Equals(fullInput, fullOutput, PathComparison)) throw new ArgumentException("Input and output must differ.");
        await using var source = new FileStream(fullInput, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        long length = source.Length;
        if (length is < 0 or > MaximumPlaintextBytes) throw new InvalidDataException("Input exceeds the FOXENC2 size limit.");
        string temporary = TemporaryPath(fullOutput);
        byte[] header = BuildHeader(length, chunkSize), passwordBytes = Encoding.UTF8.GetBytes(password), key = Array.Empty<byte>();
        byte[] plain = new byte[chunkSize], cipher = new byte[chunkSize + 16], tag = new byte[16];
        try
        {
            key = Rfc2898DeriveBytes.Pbkdf2(passwordBytes, header.AsSpan(32, 16), Iterations, HashAlgorithmName.SHA256, 32);
            using var aes = new AesGcm(key, 16);
            await using (var target = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await target.WriteAsync(header, cancellationToken).ConfigureAwait(false);
                long remaining = length;
                uint index = 0;
                do
                {
                    int count = (int)Math.Min(chunkSize, remaining);
                    bool final = remaining == count;
                    await source.ReadExactlyAsync(plain.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                    byte[] aad = BuildAad(header, index, final, count);
                    byte[] nonce = BuildNonce(header, index);
                    aes.Encrypt(nonce, plain.AsSpan(0, count), cipher.AsSpan(0, count), tag, aad);
                    byte[] size = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(size, count + 16);
                    await target.WriteAsync(size, cancellationToken).ConfigureAwait(false);
                    await target.WriteAsync(cipher.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                    await target.WriteAsync(tag, cancellationToken).ConfigureAwait(false);
                    remaining -= count;
                    progress?.Report(length - remaining);
                    checked { index++; }
                } while (remaining != 0 || length == 0 && index == 0);
                if (await source.ReadAsync(new byte[1], cancellationToken).ConfigureAwait(false) != 0) throw new IOException("Input grew during encryption.");
                target.Flush(true);
            }
            File.Move(temporary, fullOutput, false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes); CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain); CryptographicOperations.ZeroMemory(cipher); CryptographicOperations.ZeroMemory(tag); CryptographicOperations.ZeroMemory(header);
            TryDelete(temporary);
        }
    }

    public static async Task DecryptFileAsync(string input, string output, string password,
        IProgress<long>? progress = null, CancellationToken cancellationToken = default)
    {
        ValidatePassword(password);
        string fullInput = Path.GetFullPath(input), fullOutput = PrepareOutput(output);
        if (string.Equals(fullInput, fullOutput, PathComparison)) throw new ArgumentException("Input and output must differ.");
        await using var source = new FileStream(fullInput, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (source.Length < HeaderSize + 20) throw new InvalidDataException("FOXENC2 input is truncated.");
        byte[] header = new byte[HeaderSize]; await source.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
        ParseHeader(header, out long length, out int chunkSize);
        string temporary = TemporaryPath(fullOutput);
        byte[] passwordBytes = Encoding.UTF8.GetBytes(password), key = Array.Empty<byte>();
        byte[] plain = new byte[chunkSize], cipher = new byte[chunkSize], tag = new byte[16];
        try
        {
            key = Rfc2898DeriveBytes.Pbkdf2(passwordBytes, header.AsSpan(32, 16), Iterations, HashAlgorithmName.SHA256, 32);
            using var aes = new AesGcm(key, 16);
            await using (var target = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                long remaining = length;
                uint index = 0;
                do
                {
                    int count = (int)Math.Min(chunkSize, remaining);
                    bool final = remaining == count;
                    byte[] size = new byte[4]; await source.ReadExactlyAsync(size, cancellationToken).ConfigureAwait(false);
                    int recorded = BinaryPrimitives.ReadInt32BigEndian(size);
                    if (recorded != count + 16) throw new InvalidDataException("FOXENC2 chunk length does not match the authenticated layout.");
                    await source.ReadExactlyAsync(cipher.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                    await source.ReadExactlyAsync(tag, cancellationToken).ConfigureAwait(false);
                    aes.Decrypt(BuildNonce(header, index), cipher.AsSpan(0, count), tag, plain.AsSpan(0, count), BuildAad(header, index, final, count));
                    await target.WriteAsync(plain.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                    remaining -= count;
                    progress?.Report(length - remaining);
                    checked { index++; }
                } while (remaining != 0 || length == 0 && index == 0);
                if (await source.ReadAsync(new byte[1], cancellationToken).ConfigureAwait(false) != 0) throw new InvalidDataException("FOXENC2 contains trailing data after the final chunk.");
                target.Flush(true);
            }
            File.Move(temporary, fullOutput, false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes); CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain); CryptographicOperations.ZeroMemory(cipher); CryptographicOperations.ZeroMemory(tag); CryptographicOperations.ZeroMemory(header);
            TryDelete(temporary);
        }
    }

    private static byte[] BuildHeader(long length, int chunkSize)
    {
        byte[] header = new byte[HeaderSize]; Magic.CopyTo(header, 0);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(8), 2);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(12), 1);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(16), Iterations);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(20), chunkSize);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(24), 1);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(28), 0);
        PhysicalEntropy.Generate(16).Bytes.CopyTo(header, 32);
        PhysicalEntropy.Generate(8).Bytes.CopyTo(header, 48);
        BinaryPrimitives.WriteInt64BigEndian(header.AsSpan(56), length);
        return header;
    }

    private static void ParseHeader(byte[] header, out long length, out int chunkSize)
    {
        if (!header.AsSpan(0, 8).SequenceEqual(Magic) || BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(8)) != 2 ||
            BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(12)) != 1 || BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(16)) != Iterations ||
            BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(24)) != 1 || BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(28)) != 0)
            throw new InvalidDataException("Unsupported or modified FOXENC2 header.");
        chunkSize = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(20)); ValidateChunkSize(chunkSize);
        length = BinaryPrimitives.ReadInt64BigEndian(header.AsSpan(56));
        if (length is < 0 or > MaximumPlaintextBytes) throw new InvalidDataException("Invalid FOXENC2 original length.");
        ulong chunks = length == 0 ? 1 : (ulong)(length + chunkSize - 1) / (uint)chunkSize;
        if (chunks > uint.MaxValue) throw new InvalidDataException("FOXENC2 chunk count exceeds the format limit.");
    }

    private static byte[] BuildAad(byte[] header, uint index, bool final, int plaintextLength)
    {
        byte[] aad = new byte[HeaderSize + 13]; header.CopyTo(aad, 0);
        BinaryPrimitives.WriteUInt64BigEndian(aad.AsSpan(64), index);
        aad[72] = final ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteInt32BigEndian(aad.AsSpan(73), plaintextLength);
        return aad;
    }

    private static byte[] BuildNonce(byte[] header, uint index)
    {
        byte[] nonce = new byte[12]; header.AsSpan(48, 8).CopyTo(nonce);
        BinaryPrimitives.WriteUInt32BigEndian(nonce.AsSpan(8), index);
        return nonce;
    }

    private static string PrepareOutput(string output)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(output);
        string full = Path.GetFullPath(output);
        if (File.Exists(full)) throw new IOException("Output already exists.");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        return full;
    }

    private static string TemporaryPath(string output) => output + ".tmp." + Guid.NewGuid().ToString("N");
    private static void ValidateChunkSize(int size) { if (size < MinimumChunkSize || size > MaximumChunkSize || size % 4096 != 0) throw new ArgumentOutOfRangeException(nameof(size), "Chunk size must be 64 KiB–16 MiB and 4096-byte aligned."); }
    private static void ValidatePassword(string password) { if (password is null || Encoding.UTF8.GetByteCount(password) is < 12 or > 1024) throw new ArgumentException("Password must contain 12–1024 UTF-8 bytes."); }
    private static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    private static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
}
