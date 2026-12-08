using System.Security.Cryptography;
using DocumentFormat.OpenXml.Packaging;

namespace FoxOffice.Core;

public static class DocumentSecurity
{
    public static string HashFile(string path, HashAlgorithmName algorithm)
    {
        if (algorithm != HashAlgorithmName.SHA256 && algorithm != HashAlgorithmName.SHA512) throw new ArgumentException("Only SHA-256 and SHA-512 are supported.", nameof(algorithm));
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.SequentialScan); using var hash = algorithm == HashAlgorithmName.SHA256 ? (HashAlgorithm)SHA256.Create() : SHA512.Create(); return Convert.ToHexString(hash.ComputeHash(stream));
    }
    public static void GenerateSigningKeys(string prefix, string password)
    {
        if (password.Length < 12) throw new ArgumentException("Password must contain at least 12 characters."); using var rsa = RSA.Create(3072);
        bool privateWritten = false; try { AtomicFiles.WriteAllText(prefix + ".private.pem", rsa.ExportEncryptedPkcs8PrivateKeyPem(password, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600_000)), false, false); privateWritten = true; AtomicFiles.WriteAllText(prefix + ".public.pem", rsa.ExportRSAPublicKeyPem(), false, false); } catch { if (privateWritten) File.Delete(prefix + ".private.pem"); throw; }
    }
    public static void SignFile(string input, string privateKey, string password, string signature)
    {
        using var rsa = RSA.Create(); rsa.ImportFromEncryptedPem(privateKey, password); using var stream = File.OpenRead(input); byte[] result = rsa.SignData(stream, HashAlgorithmName.SHA256, RSASignaturePadding.Pss); AtomicFiles.WriteAllBytes(signature, result, false, false);
    }
    public static bool VerifyFile(string input, string publicKey, string signature)
    {
        using var rsa = RSA.Create(); rsa.ImportFromPem(publicKey); byte[] sig = File.ReadAllBytes(signature); if (sig.Length != rsa.KeySize / 8) return false; using var stream = File.OpenRead(input); return rsa.VerifyData(stream, sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
    }
    public static void CleanMetadata(string input, string output)
    {
        if (Path.GetFullPath(input) == Path.GetFullPath(output)) throw new ArgumentException("Choose a new output path."); if (File.Exists(output)) throw new IOException("Output already exists.");
        string ext = Path.GetExtension(input).ToLowerInvariant(); if (ext is not (".docx" or ".xlsx" or ".pptx")) throw new NotSupportedException("Metadata cleaning supports DOCX, XLSX and PPTX.");
        string temp = output + ".tmp." + Guid.NewGuid().ToString("N"); try { File.Copy(input, temp); using (OpenXmlPackage package = ext switch { ".docx" => WordprocessingDocument.Open(temp, true), ".xlsx" => SpreadsheetDocument.Open(temp, true), _ => PresentationDocument.Open(temp, true) }) { var p = package.PackageProperties; p.Creator = null; p.LastModifiedBy = null; p.Created = null; p.Modified = null; p.LastPrinted = null; p.Revision = null; p.Title = null; p.Subject = null; p.Description = null; p.Keywords = null; p.Category = null; p.ContentStatus = null; p.Identifier = null; p.Language = null; p.Version = null; if (package.GetPartsOfType<CustomFilePropertiesPart>().FirstOrDefault() is CustomFilePropertiesPart custom) package.DeletePart(custom); } File.Move(temp, output); } finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
