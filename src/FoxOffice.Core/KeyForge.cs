using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NSec.Cryptography;

namespace FoxOffice.Core;

public enum FoxKeyAlgorithm { Rsa3072, EcdsaP256, EcdsaP384, Ed25519, Twofish256 }

/// <summary>Key generation and detached signatures. Every private key is password protected at rest.</summary>
public static class KeyForge
{
    private const int Iterations = 600_000, MaximumKeyBytes = 1024 * 1024;
    private static readonly byte[] Magic = "FOXKEY01"u8.ToArray();
    private static readonly byte[] EdPrivatePrefix = [0x30,0x2e,0x02,0x01,0x00,0x30,0x05,0x06,0x03,0x2b,0x65,0x70,0x04,0x22,0x04,0x20];
    private static readonly byte[] EdPublicPrefix = [0x30,0x2a,0x30,0x05,0x06,0x03,0x2b,0x65,0x70,0x03,0x21,0x00];
    private static readonly JsonSerializerOptions JsonOptions = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public static IReadOnlyList<string> Generate(string prefix, FoxKeyAlgorithm algorithm, string password)
    {
        ValidatePassword(password);
        if (algorithm == FoxKeyAlgorithm.Twofish256) return GenerateSymmetric(prefix, password);
        byte[]? pkcs8 = null;
        string publicPem;
        switch (algorithm)
        {
            case FoxKeyAlgorithm.Rsa3072:
                using (var rsa = RSA.Create(3072)) { pkcs8 = rsa.ExportPkcs8PrivateKey(); publicPem = rsa.ExportSubjectPublicKeyInfoPem(); }
                break;
            case FoxKeyAlgorithm.EcdsaP256:
            case FoxKeyAlgorithm.EcdsaP384:
                using (var ec = ECDsa.Create(algorithm == FoxKeyAlgorithm.EcdsaP256 ? ECCurve.NamedCurves.nistP256 : ECCurve.NamedCurves.nistP384))
                { pkcs8 = ec.ExportPkcs8PrivateKey(); publicPem = ec.ExportSubjectPublicKeyInfoPem(); }
                break;
            case FoxKeyAlgorithm.Ed25519:
            {
                var creation = new KeyCreationParameters { ExportPolicy = KeyExportPolicies.AllowPlaintextExport };
                using var key = Key.Create(SignatureAlgorithm.Ed25519, creation);
                byte[] seed = key.Export(KeyBlobFormat.RawPrivateKey), publicKey = key.Export(KeyBlobFormat.RawPublicKey);
                try
                {
                    if (seed.Length != 32 || publicKey.Length != 32) throw new CryptographicException("Unexpected Ed25519 key size.");
                    pkcs8 = [.. EdPrivatePrefix, .. seed];
                    publicPem = PemEncoding.WriteString("PUBLIC KEY", [.. EdPublicPrefix, .. publicKey]);
                }
                finally { CryptographicOperations.ZeroMemory(seed); CryptographicOperations.ZeroMemory(publicKey); }
                break;
            }
            default: throw new ArgumentOutOfRangeException(nameof(algorithm));
        }
        return WritePair(prefix, algorithm, password, pkcs8, publicPem);
    }

    public static void SignFile(string input, string privateKey, string password, string signature)
    {
        byte[] pkcs8 = DecryptPrivate(privateKey, password, out FoxKeyAlgorithm algorithm);
        try
        {
            byte[] result;
            using (var stream = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan))
            {
                switch (algorithm)
                {
                    case FoxKeyAlgorithm.Rsa3072:
                        using (var rsa = RSA.Create()) { rsa.ImportPkcs8PrivateKey(pkcs8, out _); result = rsa.SignData(stream, HashAlgorithmName.SHA256, RSASignaturePadding.Pss); }
                        break;
                    case FoxKeyAlgorithm.EcdsaP256:
                    case FoxKeyAlgorithm.EcdsaP384:
                        using (var ec = ECDsa.Create())
                        {
                            ec.ImportPkcs8PrivateKey(pkcs8, out _);
                            result = ec.SignData(stream, algorithm == FoxKeyAlgorithm.EcdsaP256 ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA384, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
                        }
                        break;
                    case FoxKeyAlgorithm.Ed25519:
                    {
                        byte[] data = ReadBounded(input, 64 * 1024 * 1024), seed = pkcs8;
                        try
                        {
                            using var key = Key.Import(SignatureAlgorithm.Ed25519, seed, KeyBlobFormat.RawPrivateKey);
                            result = SignatureAlgorithm.Ed25519.Sign(key, data);
                        }
                        finally { CryptographicOperations.ZeroMemory(data); }
                        break;
                    }
                    default: throw new NotSupportedException("Symmetric keys cannot create public-key signatures.");
                }
            }
            AtomicFiles.WriteAllBytes(signature, result, false, false);
        }
        finally { CryptographicOperations.ZeroMemory(pkcs8); }
    }

    public static bool VerifyFile(string input, string publicKey, string signature, FoxKeyAlgorithm algorithm)
    {
        byte[] der = DecodePublicPem(AtomicFiles.ReadAllText(publicKey, MaximumKeyBytes));
        byte[] sig = ReadBounded(signature, 1024 * 1024);
        switch (algorithm)
        {
            case FoxKeyAlgorithm.Rsa3072:
                using (var rsa = RSA.Create()) { rsa.ImportSubjectPublicKeyInfo(der, out _); if (sig.Length != rsa.KeySize / 8) return false; using var stream = File.OpenRead(input); return rsa.VerifyData(stream, sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pss); }
            case FoxKeyAlgorithm.EcdsaP256:
            case FoxKeyAlgorithm.EcdsaP384:
                using (var ec = ECDsa.Create()) { ec.ImportSubjectPublicKeyInfo(der, out _); using var stream = File.OpenRead(input); return ec.VerifyData(stream, sig, algorithm == FoxKeyAlgorithm.EcdsaP256 ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA384, DSASignatureFormat.IeeeP1363FixedFieldConcatenation); }
            case FoxKeyAlgorithm.Ed25519:
            {
                if (der.Length != 44 || !der.AsSpan(0, 12).SequenceEqual(EdPublicPrefix) || sig.Length != 64) return false;
                byte[] data = ReadBounded(input, 64 * 1024 * 1024);
                try
                {
                    var key = PublicKey.Import(SignatureAlgorithm.Ed25519, der.AsSpan(12, 32).ToArray(), KeyBlobFormat.RawPublicKey);
                    return SignatureAlgorithm.Ed25519.Verify(key, data, sig);
                }
                finally { CryptographicOperations.ZeroMemory(data); }
            }
            default: throw new NotSupportedException("Twofish has no public-key signature format.");
        }
    }

    public static byte[] DecryptPrivate(string path, string password, out FoxKeyAlgorithm algorithm)
    {
        ValidatePassword(password);
        byte[] file = ReadBounded(path, MaximumKeyBytes + 65536);
        try
        {
            if (file.Length < 32 || !file.AsSpan(0, 8).SequenceEqual(Magic) || BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(8)) != 1) throw new InvalidDataException("Invalid FOXKEY envelope.");
            int headerLength = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(12));
            if (headerLength is < 32 or > 16384 || headerLength > file.Length - 32) throw new InvalidDataException("Invalid FOXKEY header length.");
            var header = JsonSerializer.Deserialize<KeyHeader>(file.AsSpan(16, headerLength), JsonOptions) ?? throw new InvalidDataException("Missing FOXKEY header.");
            if (header.Version != 1 || header.Kdf != "PBKDF2-HMAC-SHA256" || header.Iterations is < 100_000 or > 2_000_000 || header.Salt is null || header.Nonce is null || header.Algorithm is null) throw new InvalidDataException("Invalid FOXKEY parameters.");
            byte[] salt = Convert.FromBase64String(header.Salt), nonce = Convert.FromBase64String(header.Nonce);
            if (salt.Length != 16 || nonce.Length != 12 || !Enum.TryParse(header.Algorithm, false, out algorithm) || !Enum.IsDefined(algorithm)) throw new InvalidDataException("Invalid FOXKEY algorithm or nonce.");
            int cipherLength = file.Length - 16 - headerLength - 16;
            if (cipherLength is < 16 or > MaximumKeyBytes) throw new InvalidDataException("Invalid FOXKEY payload length.");
            byte[] passwordBytes = Encoding.UTF8.GetBytes(password), key = Array.Empty<byte>(), plain = new byte[cipherLength];
            try
            {
                key = Rfc2898DeriveBytes.Pbkdf2(passwordBytes, salt, header.Iterations, HashAlgorithmName.SHA256, 32);
                using var aes = new AesGcm(key, 16);
                aes.Decrypt(nonce, file.AsSpan(16 + headerLength, cipherLength), file.AsSpan(file.Length - 16, 16), plain, file.AsSpan(0, 16 + headerLength));
            }
            finally { CryptographicOperations.ZeroMemory(passwordBytes); CryptographicOperations.ZeroMemory(key); }
            if (algorithm == FoxKeyAlgorithm.Ed25519)
            {
                if (plain.Length != 48 || !plain.AsSpan(0, 16).SequenceEqual(EdPrivatePrefix)) throw new InvalidDataException("Invalid Ed25519 PKCS8 payload.");
                byte[] seed = plain.AsSpan(16, 32).ToArray(); CryptographicOperations.ZeroMemory(plain); return seed;
            }
            return plain;
        }
        finally { CryptographicOperations.ZeroMemory(file); }
    }

    private static IReadOnlyList<string> GenerateSymmetric(string prefix, string password)
    {
        byte[] key = PhysicalEntropy.Generate(32).Bytes;
        string path = prefix + ".twofish-256.foxkey";
        try { WriteEncrypted(path, FoxKeyAlgorithm.Twofish256, password, key); return [path]; }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    private static IReadOnlyList<string> WritePair(string prefix, FoxKeyAlgorithm algorithm, string password, byte[] pkcs8, string publicPem)
    {
        string privatePath = prefix + ".private.foxkey", publicPath = prefix + ".public.pem";
        bool privateWritten = false;
        try
        {
            WriteEncrypted(privatePath, algorithm, password, pkcs8); privateWritten = true;
            AtomicFiles.WriteAllText(publicPath, publicPem, false, false);
            return [privatePath, publicPath];
        }
        catch { if (privateWritten) File.Delete(privatePath); throw; }
        finally { CryptographicOperations.ZeroMemory(pkcs8); }
    }

    private static void WriteEncrypted(string path, FoxKeyAlgorithm algorithm, string password, byte[] plain)
    {
        byte[] salt = PhysicalEntropy.Generate(16).Bytes, nonce = PhysicalEntropy.Generate(12).Bytes;
        var header = new KeyHeader { Algorithm = algorithm.ToString(), Salt = Convert.ToBase64String(salt), Nonce = Convert.ToBase64String(nonce) };
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(header, JsonOptions), passwordBytes = Encoding.UTF8.GetBytes(password), key = Array.Empty<byte>(), cipher = new byte[plain.Length], tag = new byte[16];
        try
        {
            byte[] prefix = new byte[16 + json.Length]; Magic.CopyTo(prefix, 0); BinaryPrimitives.WriteInt32BigEndian(prefix.AsSpan(8), 1); BinaryPrimitives.WriteInt32BigEndian(prefix.AsSpan(12), json.Length); json.CopyTo(prefix.AsSpan(16));
            key = Rfc2898DeriveBytes.Pbkdf2(passwordBytes, salt, Iterations, HashAlgorithmName.SHA256, 32);
            using (var aes = new AesGcm(key, 16)) aes.Encrypt(nonce, plain, cipher, tag, prefix);
            AtomicFiles.WriteAllBytes(path, [.. prefix, .. cipher, .. tag], false, false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes); CryptographicOperations.ZeroMemory(key); CryptographicOperations.ZeroMemory(cipher);
            CryptographicOperations.ZeroMemory(salt); CryptographicOperations.ZeroMemory(nonce); CryptographicOperations.ZeroMemory(tag);
        }
    }

    private static byte[] DecodePublicPem(string pem)
    {
        string normalized = pem.Replace("\r", "", StringComparison.Ordinal);
        var lines = normalized.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length < 3 || lines[0] != "-----BEGIN PUBLIC KEY-----" || lines[^1] != "-----END PUBLIC KEY-----") throw new InvalidDataException("Expected a PUBLIC KEY PEM file.");
        return Convert.FromBase64String(string.Concat(lines.Skip(1).Take(lines.Length - 2)));
    }

    private static byte[] ReadBounded(string path, int maximum)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
        if (stream.Length > maximum) throw new InvalidDataException($"File exceeds {maximum} bytes.");
        byte[] data = new byte[stream.Length]; stream.ReadExactly(data); if (stream.ReadByte() != -1) throw new IOException("File changed while being read."); return data;
    }

    private static void ValidatePassword(string password)
    {
        if (password is null || Encoding.UTF8.GetByteCount(password) is < 12 or > 1024) throw new ArgumentException("Private-key password must contain 12–1024 UTF-8 bytes.");
    }

    private sealed class KeyHeader
    {
        public int Version { get; set; } = 1;
        public string Kdf { get; set; } = "PBKDF2-HMAC-SHA256";
        public int Iterations { get; set; } = KeyForge.Iterations;
        public string? Algorithm { get; set; }
        public string? Salt { get; set; }
        public string? Nonce { get; set; }
    }
}
