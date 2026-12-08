using System.Security.Cryptography;
using System.Text;
using FoxOffice.Core;
using Xunit;

namespace FoxOffice.Tests;

public sealed class FoxVaultTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "foxvault-" + Guid.NewGuid().ToString("N"));
    public FoxVaultTests() => Directory.CreateDirectory(directory);
    private string PathFor(string name) => Path.Combine(directory, name);
    private static FoxVaultProfile Profile(string label, string password, string text) => new(label, password, [new FoxBlockInput("note.txt", "text", Encoding.UTF8.GetBytes(text))]);

    [Fact]
    public void DualProfilesOpenIndependentContent()
    {
        string path = PathFor("dual.foxvault"); FoxVault.Create(path, 1048576, Profile("work", "correct horse battery", "primary"), Profile("decoy", "another strong password", "decoy"));
        using var primary = FoxVault.Open(path, "correct horse battery"); using var decoy = FoxVault.Open(path, "another strong password");
        Assert.Equal("work", primary.Label); Assert.Equal("primary", Encoding.UTF8.GetString(primary.ReadEntry("note.txt").Span)); Assert.Equal("decoy", Encoding.UTF8.GetString(decoy.ReadEntry("note.txt").Span));
        Assert.Equal(4096 + 2L * (1048576 + 28), new FileInfo(path).Length);
    }

    [Fact]
    public void WrongPasswordAndTamperingAreRejected()
    {
        string path = PathFor("tamper.foxvault"); FoxVault.Create(path, 1048576, Profile("work", "correct horse battery", "secret"));
        Assert.Throws<CryptographicException>(() => FoxVault.Open(path, "definitely wrong password"));
        byte[] bytes = File.ReadAllBytes(path); bytes[4000] ^= 1; File.WriteAllBytes(path, bytes); Assert.ThrowsAny<CryptographicException>(() => FoxVault.Open(path, "correct horse battery"));
    }

    [Fact]
    public void ReplacementIsPersistentAndDoesNotDestroyOtherProfile()
    {
        string path = PathFor("replace.foxvault"); FoxVault.Create(path, 1048576, Profile("work", "correct horse battery", "one"), Profile("decoy", "another strong password", "two"));
        using (var vault = FoxVault.Open(path, "correct horse battery")) vault.ReplaceEntries("work", [new FoxBlockInput("new.bin", "binary", new byte[] { 1, 2, 3, 4 })]);
        using (var changed = FoxVault.Open(path, "correct horse battery")) { Assert.Equal([1, 2, 3, 4], changed.ReadEntry("new.bin").ToArray()); Assert.Single(changed.Entries); }
        using var untouched = FoxVault.Open(path, "another strong password"); Assert.Equal("two", Encoding.UTF8.GetString(untouched.ReadEntry("note.txt").Span));
    }

    [Fact]
    public void ExistingOutputAndDuplicateNamesAreRejected()
    {
        string path = PathFor("existing.foxvault"); File.WriteAllText(path, "keep"); Assert.Throws<IOException>(() => FoxVault.Create(path, 1048576, Profile("work", "correct horse battery", "one"))); Assert.Equal("keep", File.ReadAllText(path));
        var profile = new FoxVaultProfile("work", "correct horse battery", [new FoxBlockInput("same", "binary", new byte[] { 1 }), new FoxBlockInput("same", "binary", new byte[] { 2 })]); Assert.Throws<ArgumentException>(() => FoxVault.Create(PathFor("duplicates.foxvault"), 1048576, profile));
    }

    public void Dispose() { try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
