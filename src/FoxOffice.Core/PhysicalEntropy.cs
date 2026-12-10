using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace FoxOffice.Core;

public sealed record EntropyBatch(byte[] Bytes, bool HardwareMixed, string Source);

/// <summary>
/// OS cryptographic randomness with optional x86 RDRAND mixing. Hardware support is
/// reported per batch; no claim is made that RDRAND is a certified raw entropy source.
/// </summary>
public static class PhysicalEntropy
{
    public const int MaximumBytes = 16 * 1024 * 1024;
    private static readonly Lazy<NativeEngine?> Engine = new(Load, true);

    public static EntropyBatch Generate(int count)
    {
        if (count is < 1 or > MaximumBytes) throw new ArgumentOutOfRangeException(nameof(count), $"Random output must contain 1–{MaximumBytes} bytes.");
        byte[] bytes = GC.AllocateUninitializedArray<byte>(count, pinned: true);
        var native = Engine.Value;
        if (native is not null)
        {
            int hardware = 0;
            int result;
            try { result = native.Fill(bytes, (uint)bytes.Length, ref hardware); }
            catch (EntryPointNotFoundException) { result = -2; }
            if (result != 0) { CryptographicOperations.ZeroMemory(bytes); throw new CryptographicException($"系统随机数源失败（代码 {result}）。"); }
            return new(bytes, hardware != 0, hardware != 0 ? "OS CSPRNG + x86 RDRAND（异或混合）" : "OS CSPRNG（未使用硬件混合）");
        }
        RandomNumberGenerator.Fill(bytes);
        return new(bytes, false, "OS CSPRNG（原生硬件适配器不可用）");
    }

    public static string DescribeSource()
    {
        var native = Engine.Value;
        if (native is null) return "OS CSPRNG；硬件混合不可用";
        return native.HasRdRand() != 0 ? "OS CSPRNG + 可用 x86 RDRAND；逐批报告实际使用情况" : "OS CSPRNG；CPU 未报告 RDRAND";
    }

    private static NativeEngine? Load()
    {
        string file = OperatingSystem.IsWindows() ? "foxentropy.dll" : "libfoxentropy.so";
        var candidates = new List<string>();
        if (Environment.GetEnvironmentVariable("FOXSUITE_ENTROPY") is string configured && configured.Length != 0) candidates.Add(configured);
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "tools", file));
        candidates.Add(Path.Combine(AppContext.BaseDirectory, file));
        foreach (string candidate in candidates)
        {
            if (!File.Exists(candidate) || !NativeLibrary.TryLoad(candidate, out IntPtr handle)) continue;
            try
            {
                var fill = Marshal.GetDelegateForFunctionPointer<FillDelegate>(NativeLibrary.GetExport(handle, "fox_entropy_fill"));
                var has = Marshal.GetDelegateForFunctionPointer<HasRdRandDelegate>(NativeLibrary.GetExport(handle, "fox_entropy_has_rdrand"));
                return new NativeEngine(handle, fill, has);
            }
            catch (EntryPointNotFoundException) { NativeLibrary.Free(handle); }
        }
        return null;
    }

    private sealed class NativeEngine(IntPtr handle, FillDelegate fill, HasRdRandDelegate has)
    {
        // The handle deliberately lives for the process lifetime; delegates must never
        // be collected while native code is still callable.
        internal IntPtr Handle { get; } = handle;
        internal FillDelegate Fill { get; } = fill;
        internal HasRdRandDelegate HasRdRand { get; } = has;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int FillDelegate(byte[] output, uint length, ref int hardwareUsed);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int HasRdRandDelegate();
}
