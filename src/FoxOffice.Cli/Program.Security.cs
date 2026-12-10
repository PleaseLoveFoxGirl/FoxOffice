using System.Text.Json;
using FoxOffice.Core;

namespace FoxOffice.Cli;

public static partial class Program
{
    private static async Task<int> ScanXyz(string[] args)
    {
        var o = Options.Parse(args, [], ["clamav"]);
        if (o.Positionals.Count != 1) throw new ArgumentException("scan-xyz requires one file");
        var report = await BinaryDeepScanner.ScanFileAsync(o.Positionals[0], o.Flag("clamav"));
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.Error.WriteLine(DeepScanReport.Boundary);
        return report.Antivirus.Status == "Match" ? 5 : report.Antivirus.Status == "Error" ? 1 : 0;
    }

    private static async Task<int> EncryptCommand(string[] args)
    {
        var o = Options.Parse(args, ["input", "output", "chunk"], ["password-stdin"]);
        int chunk = o.Get("chunk") is string value ? int.Parse(value) : FoxStreamCipher.DefaultChunkSize;
        await FoxStreamCipher.EncryptFileAsync(o.Required("input"), o.Required("output"), Secret(o, "Encryption password", true), chunk);
        Console.WriteLine("FOXENC2 encryption completed"); return 0;
    }

    private static async Task<int> DecryptCommand(string[] args)
    {
        var o = Options.Parse(args, ["input", "output"], ["password-stdin"]);
        await FoxStreamCipher.DecryptFileAsync(o.Required("input"), o.Required("output"), Secret(o, "Decryption password", false));
        Console.WriteLine("FOXENC2 authenticated decryption completed"); return 0;
    }

    private static int RandomCommand(string[] args)
    {
        var o = Options.Parse(args, ["bytes", "encoding"], []);
        if (o.Positionals.Count != 0) throw new ArgumentException("random takes no positional arguments");
        int count = int.Parse(o.Get("bytes") ?? "32");
        if (count is < 1 or > 1024 * 1024) throw new ArgumentException("random --bytes must be 1–1048576");
        var encoding = ParseEncoding(o.Get("encoding") ?? "base64");
        Console.WriteLine(RandomForge.Encode(PhysicalEntropy.Generate(count).Bytes, encoding)); return 0;
    }

    private static int UuidCommand(string[] args)
    {
        var o = Options.Parse(args, [], []); if (o.Positionals.Count != 0) throw new ArgumentException("uuid takes no arguments");
        Console.WriteLine(RandomForge.NewUuidV4().ToString("D")); return 0;
    }

    private static int PasswordCommand(string[] args)
    {
        var o = Options.Parse(args, ["length", "profile"], []);
        int length = int.Parse(o.Get("length") ?? "20");
        var profile = (o.Get("profile") ?? "readable").ToLowerInvariant() switch { "readable" => PasswordProfile.Readable, "ascii" => PasswordProfile.Ascii, "digits" => PasswordProfile.Digits, _ => throw new ArgumentException("Unknown password profile") };
        Console.WriteLine(RandomForge.GeneratePassword(length, profile)); return 0;
    }

    private static int KeyGenerate(string[] args)
    {
        var o = Options.Parse(args, ["output-prefix", "algorithm"], ["password-stdin"]);
        var algorithm = ParseAlgorithm(o.Required("algorithm"));
        foreach (string path in KeyForge.Generate(o.Required("output-prefix"), algorithm, Secret(o, "Private-key password", true))) Console.WriteLine(path);
        return 0;
    }

    private static int SignCommand(string[] args)
    {
        var o = Options.Parse(args, ["input", "private-key", "output"], ["password-stdin"]);
        KeyForge.SignFile(o.Required("input"), o.Required("private-key"), Secret(o, "Private-key password", false), o.Required("output"));
        Console.WriteLine("signature written"); return 0;
    }

    private static int VerifyCommand(string[] args)
    {
        var o = Options.Parse(args, ["input", "public-key", "signature", "algorithm"], []);
        bool valid = KeyForge.VerifyFile(o.Required("input"), o.Required("public-key"), o.Required("signature"), ParseAlgorithm(o.Required("algorithm")));
        Console.WriteLine(valid ? "signature valid" : "signature invalid"); return valid ? 0 : 3;
    }

    private static RandomTextEncoding ParseEncoding(string value) => value.ToLowerInvariant() switch
    {
        "hex" => RandomTextEncoding.Hex, "base32" => RandomTextEncoding.Base32, "base64" => RandomTextEncoding.Base64,
        "base64url" => RandomTextEncoding.Base64Url, "base128" => RandomTextEncoding.Base128,
        _ => throw new ArgumentException("Unknown random encoding")
    };

    private static FoxKeyAlgorithm ParseAlgorithm(string value) => value.ToLowerInvariant() switch
    {
        "rsa" or "rsa3072" => FoxKeyAlgorithm.Rsa3072,
        "ecdsa-p256" or "p256" => FoxKeyAlgorithm.EcdsaP256,
        "ecdsa-p384" or "p384" => FoxKeyAlgorithm.EcdsaP384,
        "ed25519" or "ed" => FoxKeyAlgorithm.Ed25519,
        "twofish" or "twofish256" => FoxKeyAlgorithm.Twofish256,
        _ => throw new ArgumentException("Unknown key algorithm")
    };
}
