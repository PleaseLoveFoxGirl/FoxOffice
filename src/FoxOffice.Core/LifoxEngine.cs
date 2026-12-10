using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace FoxOffice.Core;

/// <summary>Managed binding for the original VeraCryFox Lifox C engine.</summary>
public static class LifoxEngine
{
    public const int MaximumPayload = 64 * 1024 * 1024;
    private static readonly Lazy<NativeApi?> Engine = new(Load, true);
    public static bool IsAvailable => Engine.Value is not null;
    public static string Version => IsAvailable ? new Version((Engine.Value!.Version() >> 16) & 255, (Engine.Value.Version() >> 8) & 255, Engine.Value.Version() & 255).ToString() : "不可用";

    public static void RequireSelfTest()
    {
        int result = Require().SelfTest();
        if (result != 0) throw new CryptographicException($"Lifox 自检失败（代码 {result}）。");
    }

    public static byte[] Sha256(ReadOnlySpan<byte> data)
    {
        if (data.Length > MaximumPayload) throw new ArgumentOutOfRangeException(nameof(data));
        byte[] input = data.ToArray(), output = new byte[32];
        int result = Require().Sha256(input, (UIntPtr)input.Length, output);
        if (result != 0) throw new CryptographicException($"Lifox SHA-256 失败（代码 {result}）。");
        return output;
    }

    public static byte[] Seal(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> plaintext)
    {
        Validate(key, nonce, plaintext.Length);
        byte[] k = key.ToArray(), n = nonce.ToArray(), ad = associatedData.ToArray(), pt = plaintext.ToArray(), output = new byte[checked(plaintext.Length + 16)];
        UIntPtr outputLength = UIntPtr.Zero;
        try
        {
            int result = Require().Seal(k, n, ad, (UIntPtr)ad.Length, pt, (UIntPtr)pt.Length, output, (UIntPtr)output.Length, ref outputLength);
            if (result != 0) throw new CryptographicException($"Lifox AEAD 加密失败（代码 {result}）。");
            if ((ulong)outputLength != (ulong)output.Length) throw new CryptographicException("Lifox returned an invalid output length.");
            return output;
        }
        finally { CryptographicOperations.ZeroMemory(k); CryptographicOperations.ZeroMemory(pt); }
    }

    public static byte[] Open(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> sealedData)
    {
        if (sealedData.Length is < 16 or > MaximumPayload + 16) throw new ArgumentOutOfRangeException(nameof(sealedData));
        Validate(key, nonce, sealedData.Length - 16);
        byte[] k = key.ToArray(), n = nonce.ToArray(), ad = associatedData.ToArray(), input = sealedData.ToArray(), output = new byte[Math.Max(1, sealedData.Length - 16)];
        UIntPtr outputLength = UIntPtr.Zero;
        try
        {
            int result = Require().Open(k, n, ad, (UIntPtr)ad.Length, input, (UIntPtr)input.Length, output, (UIntPtr)output.Length, ref outputLength);
            if (result == -4) throw new CryptographicException("密码错误或 Lifox 数据认证失败。");
            if (result != 0) throw new CryptographicException($"Lifox AEAD 解密失败（代码 {result}）。");
            if ((ulong)outputLength > (ulong)output.Length) throw new CryptographicException("Lifox returned an invalid plaintext length.");
            return output.AsSpan(0, checked((int)(ulong)outputLength)).ToArray();
        }
        finally { CryptographicOperations.ZeroMemory(k); CryptographicOperations.ZeroMemory(input); CryptographicOperations.ZeroMemory(output); }
    }

    private static void Validate(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, int plaintextLength)
    {
        if (key.Length != 32) throw new ArgumentException("Lifox key must contain 32 bytes.", nameof(key));
        if (nonce.Length != 24) throw new ArgumentException("Lifox nonce must contain 24 bytes.", nameof(nonce));
        if (plaintextLength is < 0 or > MaximumPayload) throw new ArgumentOutOfRangeException(nameof(plaintextLength));
    }

    private static NativeApi Require() => Engine.Value ?? throw new PlatformNotSupportedException("VeraCryFox Lifox 原生引擎未安装；请运行原生构建脚本。");

    private static NativeApi? Load()
    {
        string file = OperatingSystem.IsWindows() ? "lifox.dll" : "liblifox.so";
        var candidates = new List<string>();
        if (Environment.GetEnvironmentVariable("FOXSUITE_LIFOX") is string configured && configured.Length != 0) candidates.Add(configured);
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "tools", file));
        candidates.Add(Path.Combine(AppContext.BaseDirectory, file));
        foreach (string candidate in candidates)
        {
            if (!File.Exists(candidate) || !NativeLibrary.TryLoad(candidate, out IntPtr handle)) continue;
            try
            {
                return new NativeApi(handle,
                    Marshal.GetDelegateForFunctionPointer<SelfTest>(NativeLibrary.GetExport(handle, "lifox_py_selftest")),
                    Marshal.GetDelegateForFunctionPointer<VersionCode>(NativeLibrary.GetExport(handle, "lifox_py_version")),
                    Marshal.GetDelegateForFunctionPointer<Sha256Delegate>(NativeLibrary.GetExport(handle, "lifox_py_sha256")),
                    Marshal.GetDelegateForFunctionPointer<SealDelegate>(NativeLibrary.GetExport(handle, "lifox_py_aead_seal")),
                    Marshal.GetDelegateForFunctionPointer<OpenDelegate>(NativeLibrary.GetExport(handle, "lifox_py_aead_open")));
            }
            catch (EntryPointNotFoundException) { NativeLibrary.Free(handle); }
        }
        return null;
    }

    private sealed class NativeApi(IntPtr handle, SelfTest selfTest, VersionCode version, Sha256Delegate sha256, SealDelegate seal, OpenDelegate open)
    {
        internal IntPtr Handle { get; } = handle;
        internal SelfTest SelfTest { get; } = selfTest;
        internal VersionCode Version { get; } = version;
        internal Sha256Delegate Sha256 { get; } = sha256;
        internal SealDelegate Seal { get; } = seal;
        internal OpenDelegate Open { get; } = open;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SelfTest();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int VersionCode();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Sha256Delegate(byte[] data, UIntPtr length, byte[] output);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SealDelegate(byte[] key, byte[] nonce, byte[] ad, UIntPtr adLength, byte[] plaintext, UIntPtr plaintextLength, byte[] output, UIntPtr capacity, ref UIntPtr outputLength);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int OpenDelegate(byte[] key, byte[] nonce, byte[] ad, UIntPtr adLength, byte[] input, UIntPtr inputLength, byte[] output, UIntPtr capacity, ref UIntPtr outputLength);
}
