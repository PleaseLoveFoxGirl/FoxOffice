using System.Text;

namespace FoxOffice.Core;

public static class AtomicFiles
{
    public static void WriteAllText(string path, string content, bool backup = true, bool overwrite = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string full = Path.GetFullPath(path); Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temp = full + ".tmp." + Guid.NewGuid().ToString("N"); string bak = full + ".bak";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            { writer.Write(content); writer.Flush(); stream.Flush(true); }
            if (File.Exists(full))
            {
                if (!overwrite) throw new IOException("Output already exists."); if (backup) File.Copy(full, bak, true);
                File.Move(temp, full, true);
            }
            else File.Move(temp, full);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public static void WriteAllBytes(string path, byte[] content, bool backup = true, bool overwrite = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path); ArgumentNullException.ThrowIfNull(content); string full = Path.GetFullPath(path); Directory.CreateDirectory(Path.GetDirectoryName(full)!); string temp = full + ".tmp." + Guid.NewGuid().ToString("N");
        try { using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough)) { stream.Write(content); stream.Flush(true); } if (File.Exists(full)) { if (!overwrite) throw new IOException("Output already exists."); if (backup) File.Copy(full, full + ".bak", true); File.Move(temp, full, true); } else File.Move(temp, full); } finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public static string ReadAllText(string path, long maximumBytes = 64 * 1024 * 1024)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!stream.CanSeek || stream.Length > maximumBytes) throw new IOException("File exceeds the configured size limit.");
        using var reader = new StreamReader(stream, Encoding.UTF8, true);
        return reader.ReadToEnd();
    }
}
