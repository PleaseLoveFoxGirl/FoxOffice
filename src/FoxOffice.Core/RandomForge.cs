using System.Security.Cryptography;
using System.Text;

namespace FoxOffice.Core;

public enum RandomTextEncoding { Hex, Base32, Base64, Base64Url, Base128 }
public enum PasswordProfile { Readable, Ascii, Digits }

public static class RandomForge
{
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const string ReadableAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#$%*+-=?";
    private const string AsciiLetters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
    private const string AsciiDigits = "0123456789";
    private const string AsciiSymbols = "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~";

    public static EntropyBatch Bytes(int count) => PhysicalEntropy.Generate(count);

    public static string Encode(ReadOnlySpan<byte> data, RandomTextEncoding encoding) => encoding switch
    {
        RandomTextEncoding.Hex => Convert.ToHexString(data),
        RandomTextEncoding.Base32 => Base32Encode(data),
        RandomTextEncoding.Base64 => Convert.ToBase64String(data),
        RandomTextEncoding.Base64Url => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_'),
        RandomTextEncoding.Base128 => Convert.ToHexString(Base128Encode(data)),
        _ => throw new ArgumentOutOfRangeException(nameof(encoding))
    };

    public static string GeneratePassword(int length, PasswordProfile profile)
    {
        if (length is < 4 or > 4096) throw new ArgumentOutOfRangeException(nameof(length), "Password length must be 4–4096 characters.");
        if (profile == PasswordProfile.Ascii && length < 8) throw new ArgumentException("ASCII passwords must contain at least 8 characters.", nameof(length));
        if (profile == PasswordProfile.Readable && length < 8) throw new ArgumentException("Readable passwords must contain at least 8 characters.", nameof(length));
        string alphabet = profile switch
        {
            PasswordProfile.Readable => ReadableAlphabet,
            PasswordProfile.Ascii => AsciiLetters + AsciiDigits + AsciiSymbols,
            PasswordProfile.Digits => AsciiDigits,
            _ => throw new ArgumentOutOfRangeException(nameof(profile))
        };
        char[] result = new char[length];
        if (profile == PasswordProfile.Ascii)
        {
            result[0] = AsciiLetters[Uniform(AsciiLetters.Length)];
            result[1] = AsciiDigits[Uniform(AsciiDigits.Length)];
            result[2] = AsciiSymbols[Uniform(AsciiSymbols.Length)];
        }
        for (int i = profile == PasswordProfile.Ascii ? 3 : 0; i < result.Length; i++) result[i] = alphabet[Uniform(alphabet.Length)];
        Shuffle(result);
        return new string(result);
    }

    public static Guid NewUuidV4()
    {
        byte[] value = PhysicalEntropy.Generate(16).Bytes;
        value[7] = (byte)((value[7] & 0x0f) | 0x40);
        value[8] = (byte)((value[8] & 0x3f) | 0x80);
        return new Guid(value);
    }

    public static string Base32Encode(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return "";
        var output = new StringBuilder(checked((data.Length * 8 + 4) / 5 + 8));
        int buffer = 0, bits = 0;
        foreach (byte value in data)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                output.Append(Base32Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        if (bits != 0) output.Append(Base32Alphabet[(buffer << (5 - bits)) & 31]);
        while (output.Length % 8 != 0) output.Append('=');
        return output.ToString();
    }

    /// <summary>FOX-B128/7: fixed-length little-endian 7-bit groups, not a universal text encoding.</summary>
    public static byte[] Base128Encode(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return [];
        byte[] output = new byte[checked((int)(((long)data.Length * 8 + 6) / 7))];
        int buffer = 0, bits = 0, at = 0;
        foreach (byte value in data)
        {
            buffer |= value << bits;
            bits += 8;
            while (bits >= 7)
            {
                output[at++] = (byte)(buffer & 0x7f);
                buffer >>= 7;
                bits -= 7;
            }
        }
        if (bits != 0) output[at] = (byte)(buffer & 0x7f);
        return output;
    }

    public static byte[] Base128Decode(ReadOnlySpan<byte> encoded, int originalLength)
    {
        if (originalLength < 0 || originalLength > PhysicalEntropy.MaximumBytes) throw new ArgumentOutOfRangeException(nameof(originalLength));
        int expected = originalLength == 0 ? 0 : checked((int)(((long)originalLength * 8 + 6) / 7));
        if (encoded.Length != expected || encoded.IndexOfAnyExceptInRange((byte)0, (byte)127) >= 0) throw new ArgumentException("Invalid FOX-B128/7 data.", nameof(encoded));
        byte[] output = new byte[originalLength];
        int buffer = 0, bits = 0, at = 0;
        foreach (byte value in encoded)
        {
            buffer |= value << bits;
            bits += 7;
            while (bits >= 8 && at < output.Length)
            {
                output[at++] = (byte)(buffer & 0xff);
                buffer >>= 8;
                bits -= 8;
            }
        }
        if (at != output.Length || buffer != 0 || !Base128Encode(output).AsSpan().SequenceEqual(encoded)) throw new ArgumentException("Invalid FOX-B128/7 padding.", nameof(encoded));
        return output;
    }

    private static int Uniform(int bound)
    {
        if (bound is < 1 or > 256) throw new ArgumentOutOfRangeException(nameof(bound));
        ulong range = 1UL << 32;
        ulong limit = range - range % (uint)bound;
        while (true)
        {
            uint value = BitConverter.ToUInt32(PhysicalEntropy.Generate(4).Bytes);
            if (value < limit) return (int)(value % (uint)bound);
        }
    }

    private static void Shuffle(char[] values)
    {
        for (int i = values.Length - 1; i > 0; i--)
        {
            int j = Uniform(i + 1);
            (values[i], values[j]) = (values[j], values[i]);
        }
    }
}
