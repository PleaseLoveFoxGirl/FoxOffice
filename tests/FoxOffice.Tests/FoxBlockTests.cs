using System.Security.Cryptography;
using System.Text;
using FoxOffice.Core;
using Xunit;

namespace FoxOffice.Tests;

public sealed class FoxBlockTests
{
    private const string Password = "correct block password";
    [Fact]
    public void FixedBucketHidesManifestAndRoundTripsSignedLayout()
    {
        string dir = Directory.CreateTempSubdirectory("foxblock-").FullName; try { string path = Path.Combine(dir, "safe.foxblock"), other = Path.Combine(dir, "other.foxblock"); using var signer = RSA.Create(3072); using var wrong = RSA.Create(3072); var inputs = new[] { new FoxBlockInput("private name.docx", "word", Encoding.UTF8.GetBytes("secret payload")), new FoxBlockInput("empty", "binary", ReadOnlyMemory<byte>.Empty) }; FoxBlockDocument.Create(path, Password, 1048576, "unspecified", inputs, signer); Assert.Equal(1048576, new FileInfo(path).Length); Assert.False(File.ReadAllBytes(path).AsSpan().IndexOf(Encoding.ASCII.GetBytes("private name")) >= 0); using var doc = FoxBlockDocument.Open(path, Password); Assert.Equal(2, doc.Entries.Count); Assert.All(doc.Entries, e => Assert.Equal(0, e.Offset % 4096)); Assert.Equal("secret payload", Encoding.UTF8.GetString(doc.ReadEntry("private name.docx").Span)); Assert.True(doc.VerifyLayoutSignature(signer)); Assert.False(doc.VerifyLayoutSignature(wrong)); Assert.Throws<CryptographicException>(() => FoxBlockDocument.Open(path, "wrong block password")); FoxBlockDocument.Create(other, Password, 1048576, "unspecified", inputs, signer); Assert.NotEqual(File.ReadAllBytes(path), File.ReadAllBytes(other)); using var second = FoxBlockDocument.Open(other, Password); Assert.True(second.VerifyLayoutSignature(signer)); } finally { Directory.Delete(dir, true); }
    }
    [Fact]
    public void TamperAndOverwriteAreRejected()
    {
        string dir = Directory.CreateTempSubdirectory("foxblock-tamper-").FullName; try { string path = Path.Combine(dir, "safe.foxblock"); FoxBlockDocument.Create(path, Password, 1048576, "binary", [new("x", "binary", new byte[] { 1, 2, 3 })]); Assert.Throws<IOException>(() => FoxBlockDocument.Create(path, Password, 1048576, "binary", [new("x", "binary", new byte[] { 1 })])); byte[] bytes = File.ReadAllBytes(path); bytes[^1] ^= 1; File.WriteAllBytes(path, bytes); Assert.Throws<CryptographicException>(() => FoxBlockDocument.Open(path, Password)); } finally { Directory.Delete(dir, true); }
    }
    [Fact]
    public void KindBindingIsDelayedUntilResave()
    {
        string dir = Directory.CreateTempSubdirectory("foxblock-bind-").FullName; try { string a = Path.Combine(dir, "a.foxblock"), b = Path.Combine(dir, "b.foxblock"); using var rsa = RSA.Create(3072); FoxBlockDocument.Create(a, Password, 1048576, "unspecified", [new("content", "binary", new byte[] { 9 })], rsa); using (var doc = FoxBlockDocument.Open(a, Password)) { Assert.True(doc.VerifyLayoutSignature(rsa)); doc.BindKind("presentation"); Assert.False(doc.HasLayoutSignature); doc.Save(b, Password, rsa); } using var saved = FoxBlockDocument.Open(b, Password); Assert.Equal("presentation", saved.KindHint); Assert.True(saved.VerifyLayoutSignature(rsa)); } finally { Directory.Delete(dir, true); }
    }
}
