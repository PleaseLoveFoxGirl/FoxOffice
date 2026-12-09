using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using FoxOffice.Core;
using Xunit;

namespace FoxOffice.Tests;

public sealed class BinaryInspectorTests
{
    [Fact]
    public async Task EmptyAndUniformFilesHaveCorrectDigestsAndEntropy()
    {
        string dir = Directory.CreateTempSubdirectory("foxscan-").FullName;
        try
        {
            string empty = Path.Combine(dir, "empty.bin");
            string zeros = Path.Combine(dir, "zeros.bin");
            File.WriteAllBytes(empty, []);
            File.WriteAllBytes(zeros, new byte[4096]);
            var a = await BinaryInspector.InspectAsync(empty);
            var b = await BinaryInspector.InspectAsync(zeros);
            Assert.Equal(Convert.ToHexString(SHA256.HashData([])), a.Sha256);
            Assert.Equal(Convert.ToHexString(SHA512.HashData([])), a.Sha512);
            Assert.Equal("空文件", a.Format);
            Assert.Equal(0, a.ShannonEntropy);
            Assert.Equal(0, b.ShannonEntropy);
            Assert.Equal(4096, b.Length);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task PeMetadataAndBoundedStringsAreRead()
    {
        string dir = Directory.CreateTempSubdirectory("foxscan-pe-").FullName;
        try
        {
            byte[] data = new byte[4096];
            data[0] = (byte)'M'; data[1] = (byte)'Z';
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0x3c), 0x80);
            "PE\0\0"u8.CopyTo(data.AsSpan(0x80));
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x84), 0x8664);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x86), 3);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x94), 0xf0);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x98), 0x20b);
            for (int i = 0; i < 130; i++) Encoding.ASCII.GetBytes($"STRING-{i:D3}-abcdef\0").CopyTo(data, 256 + i * 18);
            string path = Path.Combine(dir, "sample.exe");
            File.WriteAllBytes(path, data);
            var result = await BinaryInspector.InspectAsync(path);
            Assert.Equal("PE 可执行映像", result.Format);
            Assert.Equal("x86-64", result.Architecture);
            Assert.Contains("PE32+", result.Details);
            Assert.Equal(128, result.AsciiStrings.Count);
            Assert.True(result.StringsTruncated);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task ElfEndiannessAndArchitectureAreRead()
    {
        string dir = Directory.CreateTempSubdirectory("foxscan-elf-").FullName;
        try
        {
            byte[] data = new byte[64];
            new byte[] { 0x7f, (byte)'E', (byte)'L', (byte)'F' }.CopyTo(data, 0);
            data[4] = 2; data[5] = 2;
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(16), 2);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(18), 183);
            string path = Path.Combine(dir, "sample");
            File.WriteAllBytes(path, data);
            var result = await BinaryInspector.InspectAsync(path);
            Assert.Equal("ELF 可执行映像", result.Format);
            Assert.Equal("ARM64", result.Architecture);
            Assert.Equal("大端", result.Endianness);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task InspectionHonorsCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            BinaryInspector.InspectAsync("/does/not/matter", cancellationToken: cancellation.Token));
    }
}
