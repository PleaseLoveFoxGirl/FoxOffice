using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using FoxOffice.Core;
using Xunit;

namespace FoxOffice.Tests;

public sealed class SecurityUpgradeTests : IDisposable
{
    private const string Password = "correct horse battery staple";
    private readonly string directory = Directory.CreateTempSubdirectory("foxsuite-security-").FullName;
    private string PathFor(string name) => Path.Combine(directory, name);

    [Fact]
    public async Task FoxEnc2RoundTripsEmptyAndChunkBoundaries()
    {
        foreach (int length in new[] { 0, 1, 65535, 65536, 65537, 131089 })
        {
            byte[] expected = new byte[length]; RandomNumberGenerator.Fill(expected);
            string input = PathFor($"plain-{length}.bin"), encrypted = PathFor($"data-{length}.foxenc2"), output = PathFor($"out-{length}.bin");
            File.WriteAllBytes(input, expected);
            await FoxStreamCipher.EncryptFileAsync(input, encrypted, Password, 65536);
            await FoxStreamCipher.DecryptFileAsync(encrypted, output, Password);
            Assert.Equal(expected, File.ReadAllBytes(output));
            byte[] header = File.ReadAllBytes(encrypted).AsSpan(0, 64).ToArray();
            Assert.Equal(length, BinaryPrimitives.ReadInt64BigEndian(header.AsSpan(56)));
            Assert.Equal(65536, BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(20)));
        }
    }

    [Fact]
    public async Task FoxEnc2RejectsWrongPasswordTamperingTruncationAndTrailingData()
    {
        string input = PathFor("plain.bin"), encrypted = PathFor("data.foxenc2");
        File.WriteAllBytes(input, Enumerable.Range(0, 70000).Select(x => (byte)x).ToArray());
        await FoxStreamCipher.EncryptFileAsync(input, encrypted, Password, 65536);
        string wrongOutput = PathFor("wrong.bin");
        await Assert.ThrowsAnyAsync<CryptographicException>(() => FoxStreamCipher.DecryptFileAsync(encrypted, wrongOutput, "definitely wrong password"));
        Assert.False(File.Exists(wrongOutput));

        byte[] original = File.ReadAllBytes(encrypted);
        foreach (string kind in new[] { "header", "cipher", "truncated", "trailing" })
        {
            string changed = PathFor(kind + ".foxenc2"); byte[] bytes = original.ToArray();
            if (kind == "header") bytes[8] ^= 1;
            if (kind == "cipher") bytes[68] ^= 1;
            if (kind == "truncated") Array.Resize(ref bytes, bytes.Length - 1);
            if (kind == "trailing") Array.Resize(ref bytes, bytes.Length + 1);
            File.WriteAllBytes(changed, bytes); string output = PathFor(kind + ".bin");
            if (kind == "cipher") await Assert.ThrowsAnyAsync<CryptographicException>(() => FoxStreamCipher.DecryptFileAsync(changed, output, Password));
            else if (kind == "truncated") await Assert.ThrowsAnyAsync<IOException>(() => FoxStreamCipher.DecryptFileAsync(changed, output, Password));
            else await Assert.ThrowsAsync<InvalidDataException>(() => FoxStreamCipher.DecryptFileAsync(changed, output, Password));
            Assert.False(File.Exists(output));
        }
    }

    [Fact]
    public async Task FoxEnc2NeverOverwritesAndValidatesParameters()
    {
        string input = PathFor("input.bin"), output = PathFor("existing.bin"); File.WriteAllBytes(input, [1, 2, 3]); File.WriteAllText(output, "keep");
        await Assert.ThrowsAsync<IOException>(() => FoxStreamCipher.EncryptFileAsync(input, output, Password));
        Assert.Equal("keep", File.ReadAllText(output));
        await Assert.ThrowsAsync<ArgumentException>(() => FoxStreamCipher.EncryptFileAsync(input, PathFor("short.foxenc2"), "short"));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => FoxStreamCipher.EncryptFileAsync(input, PathFor("chunk.foxenc2"), Password, 4096));
    }

    [Fact]
    public void RandomEncodingsPasswordsAndUuidAreCanonical()
    {
        string[] plain = ["", "f", "fo", "foo", "foob", "fooba", "foobar"];
        string[] base32 = ["", "MY======", "MZXQ====", "MZXW6===", "MZXW6YQ=", "MZXW6YTB", "MZXW6YTBOI======"];
        for (int i = 0; i < plain.Length; i++) Assert.Equal(base32[i], RandomForge.Base32Encode(Encoding.ASCII.GetBytes(plain[i])));
        for (int length = 0; length <= 130; length++)
        {
            byte[] data = Enumerable.Range(0, length).Select(x => (byte)(x * 37 + length)).ToArray();
            byte[] encoded = RandomForge.Base128Encode(data);
            Assert.All(encoded, value => Assert.InRange(value, (byte)0, (byte)127));
            Assert.Equal(data, RandomForge.Base128Decode(encoded, length));
        }
        byte[] nonCanonical = RandomForge.Base128Encode([0x81]); nonCanonical[^1] |= 0x40;
        Assert.Throws<ArgumentException>(() => RandomForge.Base128Decode(nonCanonical, 1));
        byte[] highBit = RandomForge.Base128Encode([1]); highBit[0] |= 0x80;
        Assert.Throws<ArgumentException>(() => RandomForge.Base128Decode(highBit, 1));
        Assert.Throws<ArgumentException>(() => RandomForge.Base128Decode([0], 1));

        string ascii = RandomForge.GeneratePassword(128, PasswordProfile.Ascii);
        Assert.Equal(128, ascii.Length); Assert.Contains(ascii, char.IsLetter); Assert.Contains(ascii, char.IsDigit); Assert.Contains(ascii, c => !char.IsLetterOrDigit(c));
        Assert.Matches("^[0-9]{64}$", RandomForge.GeneratePassword(64, PasswordProfile.Digits));
        Guid id = RandomForge.NewUuidV4(); string text = id.ToString("N");
        Assert.Equal('4', text[12]); Assert.Contains(text[16], "89ab"); Assert.NotEqual(Guid.Empty, id);
        Assert.Equal(32, PhysicalEntropy.Generate(32).Bytes.Length); Assert.False(string.IsNullOrWhiteSpace(PhysicalEntropy.DescribeSource()));
    }

    [Theory]
    [InlineData(FoxKeyAlgorithm.Rsa3072)]
    [InlineData(FoxKeyAlgorithm.EcdsaP256)]
    [InlineData(FoxKeyAlgorithm.EcdsaP384)]
    [InlineData(FoxKeyAlgorithm.Ed25519)]
    public void KeyPairsSignVerifyAndRejectWrongPassword(FoxKeyAlgorithm algorithm)
    {
        string prefix = PathFor(algorithm.ToString()), input = PathFor(algorithm + ".txt"), signature = PathFor(algorithm + ".sig");
        File.WriteAllText(input, "authenticated content");
        var paths = KeyForge.Generate(prefix, algorithm, Password); Assert.Equal(2, paths.Count);
        KeyForge.SignFile(input, paths[0], Password, signature);
        Assert.True(KeyForge.VerifyFile(input, paths[1], signature, algorithm));
        File.AppendAllText(input, "changed"); Assert.False(KeyForge.VerifyFile(input, paths[1], signature, algorithm));
        Assert.ThrowsAny<CryptographicException>(() => KeyForge.DecryptPrivate(paths[0], "definitely wrong password", out _));
    }

    [Fact]
    public void TwofishGeneratesOnlyEncryptedSymmetricKey()
    {
        var paths = KeyForge.Generate(PathFor("twofish"), FoxKeyAlgorithm.Twofish256, Password);
        string path = Assert.Single(paths); Assert.EndsWith(".twofish-256.foxkey", path);
        byte[] key = KeyForge.DecryptPrivate(path, Password, out FoxKeyAlgorithm algorithm);
        try { Assert.Equal(FoxKeyAlgorithm.Twofish256, algorithm); Assert.Equal(32, key.Length); }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    [Fact]
    public void LifoxSelfTestHashAndAeadMatchDotNet()
    {
        LifoxEngine.RequireSelfTest();
        byte[] data = Encoding.UTF8.GetBytes("VeraCryFox 与 .NET 交叉验证"), key = PhysicalEntropy.Generate(32).Bytes, nonce = PhysicalEntropy.Generate(24).Bytes, ad = Encoding.ASCII.GetBytes("header");
        try
        {
            Assert.Equal(SHA256.HashData(data), LifoxEngine.Sha256(data));
            byte[] sealedData = LifoxEngine.Seal(key, nonce, ad, data);
            Assert.Equal(data, LifoxEngine.Open(key, nonce, ad, sealedData));
            sealedData[^1] ^= 1; Assert.Throws<CryptographicException>(() => LifoxEngine.Open(key, nonce, ad, sealedData));
        }
        finally { CryptographicOperations.ZeroMemory(key); CryptographicOperations.ZeroMemory(nonce); }
    }

    [Fact]
    public void VeraCryFoxVolumeRoundTripUpdateAndExtraction()
    {
        string first = PathFor("first.txt"), second = PathFor("second.bin"), volumePath = PathFor("one.vcfvolume"), updatedPath = PathFor("two.vcfvolume");
        File.WriteAllText(first, "机密内容"); File.WriteAllBytes(second, [0, 1, 2, 255]);
        VeraCryFoxVolume.Create(volumePath, Password, [first]);
        using (var volume = VeraCryFoxVolume.Open(volumePath, Password)) Assert.Equal("机密内容", Encoding.UTF8.GetString(volume.ReadEntry("first.txt")));
        VeraCryFoxVolume.AddFiles(volumePath, updatedPath, Password, [second]);
        using (var updated = VeraCryFoxVolume.Open(updatedPath, Password))
        {
            Assert.Equal(2, updated.Entries.Count); string output = PathFor("extract"); updated.ExtractTo(output);
            Assert.Equal("机密内容", File.ReadAllText(Path.Combine(output, "0000-first.txt")));
            Assert.Equal(new byte[] { 0, 1, 2, 255 }, File.ReadAllBytes(Path.Combine(output, "0001-second.bin")));
        }
        Assert.Throws<CryptographicException>(() => VeraCryFoxVolume.Open(updatedPath, "definitely wrong password"));
        Assert.Throws<ArgumentException>(() => VeraCryFoxVolume.AddFiles(updatedPath, updatedPath, Password, []));
        string otherDirectory = PathFor("other"); Directory.CreateDirectory(otherDirectory); string duplicate = Path.Combine(otherDirectory, "first.txt"); File.WriteAllText(duplicate, "duplicate");
        Assert.Throws<ArgumentException>(() => VeraCryFoxVolume.Create(PathFor("duplicate.vcfvolume"), Password, [first, duplicate]));
    }

    [Fact]
    public async Task XyzScannerFindsNestedDocumentsMacrosExternalLinksAndShellcode()
    {
        byte[] nested = MakeZip(("scripts/inner.ps1", Encoding.ASCII.GetBytes("Write-Host test")));
        byte[] outer = MakeZip(
            ("word/vbaProject.bin", [1, 2, 3]),
            ("word/_rels/document.xml.rels", Encoding.UTF8.GetBytes("<Relationship TargetMode=\"External\" Target=\"https://example.invalid\" />")),
            ("history/record.json", Encoding.UTF8.GetBytes("{\"PreviousSha256\":\"a\",\"RecordSha256\":\"b\"}")),
            ("nested.zip", nested));
        string path = PathFor("sample.docm"); File.WriteAllBytes(path, outer);
        var report = await BinaryDeepScanner.ScanFileAsync(path);
        Assert.Equal(2, report.DocumentLayers); Assert.Equal("NotRequested", report.Antivirus.Status);
        foreach (string code in new[] { "MACRO", "EXTERNAL_RELATIONSHIP", "HISTORY_LAYER", "EMBEDDED_EXECUTABLE" }) Assert.Contains(report.Findings, x => x.Code == code);
        using var stream = new MemoryStream(outer); var streamReport = await BinaryDeepScanner.ScanStreamAsync(stream); Assert.Equal(2, streamReport.DocumentLayers);
        byte[] shellcode = [.. Enumerable.Repeat((byte)0x90, 32), 0x64, 0x8b, 0x0d, 0x30, 0, 0, 0];
        var shellcodeReport = await BinaryDeepScanner.ScanStreamAsync(new MemoryStream(shellcode));
        Assert.Contains(shellcodeReport.Findings, x => x.Code == "X86_NOP_SLED"); Assert.Contains(shellcodeReport.Findings, x => x.Code == "SHELLCODE_CONTEXT");
    }

    [Fact]
    public void DotxAndWordFontsAreNativeOpenXmlAndNoOverwrite()
    {
        string path = PathFor("template.dotx"); OpenXmlDocuments.WriteWord(path, "字体正文", false, "Inter");
        Assert.Equal("字体正文", OpenXmlDocuments.ReadWord(path));
        using (var document = WordprocessingDocument.Open(path, false))
        {
            Assert.Equal(WordprocessingDocumentType.Template, document.DocumentType);
            Assert.Contains(document.MainDocumentPart!.Document.Descendants<RunFonts>(), x => x.Ascii == "Inter" && x.EastAsia == "Inter");
        }
        Assert.Throws<IOException>(() => OpenXmlDocuments.WriteWord(path, "changed", false, "Inter")); Assert.Equal("字体正文", OpenXmlDocuments.ReadWord(path));
    }

    [Fact]
    public void CertificateDetachedVerificationAndUntrustedChainAreDistinct()
    {
        using RSA rsa = RSA.Create(3072); var request = new CertificateRequest("CN=FoxSuite Test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        string certificatePath = PathFor("test.cer"), input = PathFor("cert.txt"), signaturePath = PathFor("cert.sig");
        File.WriteAllBytes(certificatePath, certificate.Export(X509ContentType.Cert)); File.WriteAllText(input, "certificate content");
        File.WriteAllBytes(signaturePath, rsa.SignData(File.ReadAllBytes(input), HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
        Assert.True(CertificateTrust.VerifyDetached(input, signaturePath, certificatePath));
        var trust = CertificateTrust.Evaluate(certificatePath); Assert.False(trust.ChainValid); Assert.False(trust.RevocationChecked);
        File.AppendAllText(input, "changed"); Assert.False(CertificateTrust.VerifyDetached(input, signaturePath, certificatePath));
    }

    [Fact]
    public void FontCatalogIsReadOnlyAndManifestIsValid()
    {
        var fonts = ProtectedFontCatalog.GetInstalled(); Assert.All(fonts, x => Assert.True(x.IsProtected));
        using var manifest = System.Text.Json.JsonDocument.Parse(ProtectedFontCatalog.CreateManifest());
        Assert.Equal("fox-font-catalog-1", manifest.RootElement.GetProperty("schema").GetString());
        Assert.Equal(fonts.Count, manifest.RootElement.GetProperty("count").GetInt32());
    }

    private static byte[] MakeZip(params (string Name, byte[] Data)[] entries)
    {
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, true))
            foreach (var item in entries) { var entry = archive.CreateEntry(item.Name); using var stream = entry.Open(); stream.Write(item.Data); }
        return memory.ToArray();
    }

    public void Dispose()
    {
        try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
