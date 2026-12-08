using FoxOffice.Core;
using System.Security.Cryptography;
using Xunit;

namespace FoxOffice.Tests;

public sealed class DocumentInspectionTests
{
    [Theory] [InlineData(0)] [InlineData(1)] [InlineData(65537)] [InlineData(200000)]
    public void ArchiveRoundTrip(int size)
    {
        byte[] data = new byte[size]; new Random(42 + size).NextBytes(data); using var inspection = DocumentInspection.FromBytes("sample.bin", "binary", data); var entries = DepthArchive.CreateInputs(inspection).ToDictionary(item => item.Name, item => item.Data); DepthArchive.Verify(entries); Assert.Equal(size, inspection.AnalyzedLength); Assert.Equal(Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(), inspection.Sha256);
    }
    [Fact]
    public void EveryLayerDetectsTampering()
    {
        using var inspection = DocumentInspection.FromBytes("sample.bin", "binary", Enumerable.Range(0, 70000).Select(i => (byte)i).ToArray()); var original = DepthArchive.CreateInputs(inspection).ToDictionary(item => item.Name, item => item.Data.ToArray()); foreach (string name in original.Keys) { var arrays = original.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray()); arrays[name][0] ^= 1; var changed = arrays.ToDictionary(pair => pair.Key, pair => (ReadOnlyMemory<byte>)pair.Value); Assert.ThrowsAny<Exception>(() => DepthArchive.Verify(changed)); }
    }
    [Fact]
    public void TruncatedInspectionCannotBeArchived()
    {
        string path = Path.GetTempFileName(); try { File.WriteAllBytes(path, new byte[100]); using var inspection = DocumentInspection.FromFile(path, "binary", 10); Assert.True(inspection.IsTruncated); Assert.Equal(100, inspection.TotalLength); Assert.Throws<InvalidOperationException>(() => DepthArchive.CreateInputs(inspection)); } finally { File.Delete(path); }
    }
}
