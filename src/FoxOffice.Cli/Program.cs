using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FoxOffice.Core;

namespace FoxOffice.Cli;

public static partial class Program
{
    public static int Main(string[] args)
    {
        try { if (args.Length == 0 || args[0] is "help" or "--help") { Usage(); return args.Length == 0 ? 2 : 0; } if (args[0] == "--version") { Console.WriteLine("0.6.0"); return 0; } return args[0] switch { "block-create" => Create(args[1..]), "block-inspect" => Inspect(args[1..]), "block-extract" => Extract(args[1..]), "depth-create" => DepthCreate(args[1..]), "depth-verify" => DepthVerify(args[1..]), "hash" => Hash(args[1..]), "scan" => Scan(args[1..]).GetAwaiter().GetResult(), "scan-xyz" => ScanXyz(args[1..]).GetAwaiter().GetResult(), "encrypt" => EncryptCommand(args[1..]).GetAwaiter().GetResult(), "decrypt" => DecryptCommand(args[1..]).GetAwaiter().GetResult(), "random" => RandomCommand(args[1..]), "uuid" => UuidCommand(args[1..]), "password" => PasswordCommand(args[1..]), "key-generate" => KeyGenerate(args[1..]), "sign" => SignCommand(args[1..]), "verify" => VerifyCommand(args[1..]), _ => OfficeCommands(args) }; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException or InvalidDataException or FormatException or OverflowException or InvalidOperationException or NotSupportedException or JsonException) { Console.Error.WriteLine("error: " + ex.Message); return 1; }
    }
    private static int Create(string[] args)
    {
        var o = Options.Parse(args, ["output", "bucket", "hint", "sign"], ["password-stdin"]); string output = o.Required("output"); if (!int.TryParse(o.Required("bucket"), out int mib) || mib is not (1 or 4 or 16 or 64 or 256)) throw new ArgumentException("bucket must be 1, 4, 16, 64 or 256 MiB"); if (o.Positionals.Count == 0) throw new ArgumentException("At least one input file is required."); if (o.Positionals.Count > 1024) throw new ArgumentException("At most 1024 input files are supported."); long alignedBytes = 0; foreach (string path in o.Positionals) { long length = new FileInfo(path).Length; alignedBytes = checked(alignedBytes + ((length + 4095) / 4096) * 4096); } if (alignedBytes > (long)mib * 1048576 - 65536) throw new ArgumentException("Aligned input data exceeds the selected bucket."); string password = Secret(o, "Block password", true); RSA? signer = null; var buffers = new List<byte[]>();
        try { if (o.Get("sign") is string keyPath) { signer = RSA.Create(); signer.ImportFromEncryptedPem(File.ReadAllText(keyPath), Secret(o, "Signing-key password", false)); } foreach (string path in o.Positionals) buffers.Add(ReadBounded(path, mib * 1048576)); var inputs = o.Positionals.Select((path, index) => new FoxBlockInput(Path.GetFileName(path), Kind(path), buffers[index])).ToList(); FoxBlockDocument.Create(output, password, mib * 1048576, o.Get("hint") ?? "unspecified", inputs, signer); Console.WriteLine($"created {output} ({mib} MiB)"); return 0; } finally { signer?.Dispose(); foreach (byte[] buffer in buffers) CryptographicOperations.ZeroMemory(buffer); }
    }
    private static byte[] ReadBounded(string path, int maximum)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan); if (stream.Length > maximum) throw new ArgumentException($"Input exceeds {maximum} bytes: {path}"); byte[] data = GC.AllocateUninitializedArray<byte>((int)stream.Length); try { stream.ReadExactly(data); if (stream.ReadByte() != -1) throw new IOException("Input changed while being read: " + path); return data; } catch { CryptographicOperations.ZeroMemory(data); throw; }
    }
    private static int Inspect(string[] args)
    {
        var o = Options.Parse(args, ["input", "public"], ["password-stdin", "json"]); string password = Secret(o, "Block password", false); using var doc = FoxBlockDocument.Open(o.Required("input"), password); bool? valid = null; if (o.Get("public") is string key) { using var rsa = RSA.Create(); rsa.ImportFromPem(File.ReadAllText(key)); valid = doc.VerifyLayoutSignature(rsa); }
        var report = new { version = 1, bucketBytes = doc.BucketSize, kindHint = doc.KindHint, hasLayoutSignature = doc.HasLayoutSignature, layoutSignatureValid = valid, entries = doc.Entries.Select(e => new { e.Name, e.Kind, e.Offset, e.Length, e.Sha256 }) }; if (o.Flag("json")) Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true })); else { Console.WriteLine($"bucket={doc.BucketSize} hint={doc.KindHint} entries={doc.Entries.Count} signature={(valid?.ToString() ?? (doc.HasLayoutSignature ? "unverified" : "absent"))}"); foreach (var e in doc.Entries) Console.WriteLine($"+0x{e.Offset:X} {e.Length,12} {e.Kind,-16} {e.Name} sha256={e.Sha256}"); } return valid == false ? 3 : 0;
    }
    private static int Extract(string[] args)
    {
        var o = Options.Parse(args, ["input", "output-dir"], ["password-stdin"]); string password = Secret(o, "Block password", false); string directory = Path.GetFullPath(o.Required("output-dir")); Directory.CreateDirectory(directory); using var doc = FoxBlockDocument.Open(o.Required("input"), password); int index = 0; foreach (var entry in doc.Entries) { string name = SafeName(entry.Name); AtomicFiles.WriteAllBytes(Path.Combine(directory, $"{index++:D3}-{name}"), doc.ReadEntry(entry.Name).ToArray(), false, false); } Console.WriteLine($"extracted {doc.Entries.Count} entries"); return 0;
    }
    private static int DepthCreate(string[] args)
    {
        var o = Options.Parse(args, ["input", "output", "bucket", "hint", "sign"], ["password-stdin"]); string input = o.Required("input"), output = o.Required("output"); if (!int.TryParse(o.Required("bucket"), out int mib) || mib is not (1 or 4 or 16 or 64 or 256)) throw new ArgumentException("bucket must be 1, 4, 16, 64 or 256 MiB"); if (new FileInfo(input).Length > 64 * 1048576) throw new ArgumentException("Depth archives are limited to 64 MiB"); string password = Secret(o, "Block password", true); RSA? signer = null; try { if (o.Get("sign") is string keyPath) { signer = RSA.Create(); signer.ImportFromEncryptedPem(File.ReadAllText(keyPath), Secret(o, "Signing-key password", false)); } using var inspection = DocumentInspection.FromFile(input, o.Get("hint") ?? Kind(input)); FoxBlockDocument.Create(output, password, mib * 1048576, "fox-depth-1", DepthArchive.CreateInputs(inspection), signer); Console.WriteLine(JsonSerializer.Serialize(new { schema = "fox-depth-1", output, originalSha256 = inspection.Sha256, originalLength = inspection.TotalLength })); return 0; } finally { signer?.Dispose(); }
    }
    private static int DepthVerify(string[] args)
    {
        var o = Options.Parse(args, ["input"], ["password-stdin"]); string password = Secret(o, "Block password", false); using var doc = FoxBlockDocument.Open(o.Required("input"), password); var entries = doc.Entries.ToDictionary(entry => entry.Name, entry => doc.ReadEntry(entry.Name)); DepthArchive.Verify(entries); Console.WriteLine(JsonSerializer.Serialize(new { valid = true, schema = "fox-depth-1", entries = entries.Count })); return 0;
    }
    private static int Hash(string[] args)
    {
        var o = Options.Parse(args, [], ["sha512"]); if (o.Positionals.Count != 1) throw new ArgumentException("hash requires one file"); Console.WriteLine(DocumentSecurity.HashFile(o.Positionals[0], o.Flag("sha512") ? HashAlgorithmName.SHA512 : HashAlgorithmName.SHA256)); return 0;
    }
    private static async Task<int> Scan(string[] args)
    {
        var o = Options.Parse(args, [], []); if (o.Positionals.Count != 1) throw new ArgumentException("scan requires one file"); var result = await BinaryInspector.InspectAsync(o.Positionals[0]); Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true })); Console.Error.WriteLine(BinaryInspection.Boundary); return 0;
    }
    private static string Secret(Options options, string prompt, bool confirm)
    {
        if (options.Flag("password-stdin")) return ReadStdinSecret(); if (Console.IsInputRedirected) throw new ArgumentException("Redirected input requires --password-stdin"); string Read() { Console.Error.Write(prompt + ": "); var value = new StringBuilder(); while (true) { var key = Console.ReadKey(true); if (key.Key == ConsoleKey.Enter) { Console.Error.WriteLine(); return value.ToString(); } if (key.Key == ConsoleKey.Backspace) { if (value.Length > 0) value.Length--; } else if (!char.IsControl(key.KeyChar)) value.Append(key.KeyChar); } } string password = Read(); if (confirm && password != Read()) throw new ArgumentException("Password confirmation mismatch"); return password;
    }
    private static string ReadStdinSecret() { var value = new StringBuilder(); while (value.Length <= 1024) { int next = Console.In.Read(); if (next is -1 or '\n') return value.ToString().TrimEnd('\r'); value.Append((char)next); } throw new ArgumentException("Password exceeds 1024 characters"); }
    private static string SafeName(string name) { string baseName = name.Replace('\\', '/').Split('/')[^1]; var chars = baseName.Select(c => Path.GetInvalidFileNameChars().Contains(c) || char.IsControl(c) ? '_' : c).ToArray(); string result = new string(chars).Trim(); return result is "" or "." or ".." ? "entry" : result; }
    private static string Kind(string path) => Path.GetExtension(path).ToLowerInvariant() switch { ".docx" or ".txt" or ".md" => "word", ".xlsx" or ".csv" => "spreadsheet", ".pptx" or ".fodeck" => "presentation", ".pdf" => "pdf", _ => "binary" };
    private static int Unknown(string command) { Console.Error.WriteLine("Unknown command: " + command); Usage(); return 2; }
    private static void Usage() => Console.WriteLine("""
FoxOffice 0.6.0
  foxoffice block-create --output FILE --bucket 1|4|16|64|256 [--hint KIND] [--sign PRIVATE.pem] [--password-stdin] FILE...
  foxoffice block-inspect --input FILE [--public PUBLIC.pem] [--json] [--password-stdin]
  foxoffice block-extract --input FILE --output-dir DIR [--password-stdin]
  foxoffice depth-create --input FILE --output FILE --bucket 1|4|16|64|256 [--hint KIND] [--sign PRIVATE.pem] [--password-stdin]
  foxoffice depth-verify --input FILE [--password-stdin]
  foxoffice hash [--sha512] FILE
  foxoffice scan FILE
  foxoffice scan-xyz [--clamav] FILE
  foxoffice encrypt|decrypt --input FILE --output FILE [--chunk BYTES] [--password-stdin]
  foxoffice random [--bytes 32] [--encoding hex|base32|base64|base64url|base128]
  foxoffice uuid
  foxoffice password [--length 20] [--profile readable|ascii|digits]
  foxoffice key-generate --output-prefix PREFIX --algorithm rsa3072|ecdsa-p256|ecdsa-p384|ed25519|twofish256 [--password-stdin]
  foxoffice sign --input FILE --private-key FILE --output SIG [--password-stdin]
  foxoffice verify --input FILE --public-key PUBLIC.pem --signature SIG --algorithm rsa3072|ecdsa-p256|ecdsa-p384|ed25519
  foxoffice vault-create --output FILE --bucket 1|4|16 [--label TEXT] [--decoy] [--password-stdin] FILE...
  foxoffice vault-list|vault-extract|vault-add --input FILE [--output-dir DIR] [--password-stdin] [FILE...]
  foxoffice pdf-info|pdf-text --input FILE [--output TXT] [--password-stdin]
  foxoffice pdf-merge --output FILE INPUT.pdf...
  foxoffice pdf-extract|pdf-rotate --input IN.pdf --output OUT.pdf --pages 1,3-5 [--angle 90] [--password-stdin]
  foxoffice pdf-protect --input IN.pdf --output OUT.pdf --password-stdin
  foxoffice pdf-stamp --input IN.pdf --output OUT.pdf [--text TEXT] [--page-numbers] [--no-watermark] [--password-stdin]
  foxoffice docx-read|docx-create|pptx-read|pptx-create --input FILE --output FILE
  foxoffice formula-calc --input csv|xlsx --output csv|xlsx
  foxoffice index-build --root DIR --output INDEX
  foxoffice index-search --index INDEX --query TEXT [--json]
  foxoffice search --root DIR --query TEXT [--json]
  foxoffice history-capture --input FILE [--history DIR] [--comment TEXT]
  foxoffice history-list|history-verify --history DIR
  foxoffice history-restore --history DIR --id ID --output FILE
  foxoffice mail-merge --template T.docx --csv DATA.csv --output-dir DIR --name-column NAME
  foxoffice comment-list --input FILE
  foxoffice comment-add --input IN.docx --output OUT.docx --anchor TEXT --author NAME --comment TEXT [--occurrence N]
  foxoffice revisions-resolve --input IN.docx --output OUT.docx --accept true|false
  foxoffice privacy-inspect --input FILE
  foxoffice privacy-scrub --input IN --output OUT
  foxoffice pivot --input IN.csv|IN.xlsx --output OUT.csv|OUT.xlsx --group COLUMN --value COLUMN [--aggregate Count|CountDistinct|Sum|Average|Min|Max]
  foxoffice mail-send --host HOST --from FROM --to TO --subject TEXT [--port 587] [--security starttls|ssl|auto] [--username USER] [--body TEXT|--body-file FILE] [--attachment FILE] [--password-stdin]
Passwords are never accepted as command-line arguments. With --password-stdin, block creation reads the block password first and optional signing-key password second.
""");

    private sealed class Options
    {
        private readonly Dictionary<string, string> values = []; private readonly HashSet<string> flags = []; public List<string> Positionals { get; } = [];
        public static Options Parse(string[] args, string[] valueNames, string[] flagNames)
        {
            var result = new Options(); var valuesAllowed = valueNames.ToHashSet(); var flagsAllowed = flagNames.ToHashSet(); bool positional = false; for (int i = 0; i < args.Length; i++) { string arg = args[i]; if (!positional && arg == "--") { positional = true; continue; } if (!positional && arg.StartsWith("--", StringComparison.Ordinal)) { string name = arg[2..]; if (flagsAllowed.Contains(name)) { if (!result.flags.Add(name)) throw new ArgumentException("Duplicate option --" + name); continue; } if (!valuesAllowed.Contains(name)) throw new ArgumentException("Unknown option --" + name); if (result.values.ContainsKey(name) || ++i >= args.Length) throw new ArgumentException("Missing or duplicate option --" + name); result.values.Add(name, args[i]); } else result.Positionals.Add(arg); } return result;
        }
        public string? Get(string name) => values.GetValueOrDefault(name); public string Required(string name) => values.GetValueOrDefault(name) ?? throw new ArgumentException("Required option --" + name); public bool Flag(string name) => flags.Contains(name);
    }
}
