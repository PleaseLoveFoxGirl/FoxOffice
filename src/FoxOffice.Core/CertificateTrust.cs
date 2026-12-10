using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace FoxOffice.Core;

public sealed record CertificateTrustReport(bool ChainValid, string Subject, string Issuer, string ThumbprintSha256, DateTimeOffset NotBeforeUtc, DateTimeOffset NotAfterUtc, bool RevocationChecked, IReadOnlyList<string> Statuses)
{
    public const string Boundary = "系统链有效不等于业务授权或现实身份已经人工确认；吊销不可用时不得描述为已完成吊销检查。";
}

public static class CertificateTrust
{
    public static CertificateTrustReport Evaluate(string certificatePath, bool checkRevocation = false)
    {
        using var certificate = Load(certificatePath);
        using var chain = X509Chain.Create();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.System;
        chain.ChainPolicy.RevocationMode = checkRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck;
        chain.ChainPolicy.RevocationFlag = checkRevocation ? X509RevocationFlag.EntireChain : X509RevocationFlag.EndCertificateOnly;
        chain.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
        bool valid = chain.Build(certificate);
        var statuses = chain.ChainStatus.Select(x => x.Status.ToString() + ": " + x.StatusInformation.Trim()).ToArray();
        bool revocationChecked = valid && checkRevocation && chain.ChainStatus.All(x => (x.Status & (X509ChainStatusFlags.RevocationStatusUnknown | X509ChainStatusFlags.OfflineRevocation)) == 0);
        return new(valid, certificate.Subject, certificate.Issuer, certificate.GetCertHashString(HashAlgorithmName.SHA256),
            certificate.NotBefore.ToUniversalTime(), certificate.NotAfter.ToUniversalTime(), revocationChecked, statuses);
    }

    public static bool VerifyDetached(string input, string signaturePath, string certificatePath)
    {
        using var certificate = Load(certificatePath);
        byte[] signature;
        using (var signatureStream = new FileStream(signaturePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan))
        {
            if (signatureStream.Length > 1024 * 1024) throw new InvalidDataException("Signature is too large.");
            signature = new byte[signatureStream.Length];
            signatureStream.ReadExactly(signature);
            if (signatureStream.ReadByte() != -1) throw new IOException("Signature changed while being read.");
        }
        using var stream = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan);
        using (var rsa = certificate.GetRSAPublicKey())
            if (rsa is not null) return signature.Length == rsa.KeySize / 8 && rsa.VerifyData(stream, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        stream.Position = 0;
        using (var ec = certificate.GetECDsaPublicKey())
        {
            if (ec is null) throw new NotSupportedException("Certificate must contain an RSA or ECDSA public key.");
            return ec.VerifyData(stream, signature, ec.KeySize <= 256 ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA384, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
    }

    private static X509Certificate2 Load(string path)
    {
        byte[] data = new byte[Math.Min(new FileInfo(path).Length, 1024 * 1024 + 1)];
        if (data.Length > 1024 * 1024) throw new InvalidDataException("Certificate exceeds 1 MiB.");
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) stream.ReadExactly(data);
        string text = System.Text.Encoding.ASCII.GetString(data);
        if (text.Contains("-----BEGIN CERTIFICATE-----", StringComparison.Ordinal)) return X509Certificate2.CreateFromPem(text);
        return X509CertificateLoader.LoadCertificate(data);
    }
}
