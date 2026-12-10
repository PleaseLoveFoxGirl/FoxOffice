namespace FoxOffice.Core;

/// <summary>Bounded LibreOffice adapter for binary DOC/DOT; conversion is never presented as native OOXML parsing.</summary>
public static class LegacyOfficeConverter
{
    public static string? Executable => FindExecutable();
    public static bool IsAvailable => Executable is not null;

    internal static string ReadLegacyWord(string path)
    {
        string directory = Directory.CreateTempSubdirectory("fox-word-read-").FullName;
        try
        {
            string converted = Convert(path, directory, "docx", "Office Open XML Text");
            return OpenXmlDocuments.ReadWord(converted);
        }
        finally { TryDeleteDirectory(directory); }
    }

    internal static void WriteLegacyWord(string output, string text, string? fontFamily, bool overwrite)
    {
        string full = Path.GetFullPath(output);
        if (File.Exists(full) && !overwrite) throw new IOException("Output already exists.");
        string directory = Directory.CreateTempSubdirectory("fox-word-write-").FullName;
        try
        {
            string source = Path.Combine(directory, "document.docx");
            OpenXmlDocuments.WriteWord(source, text, false, fontFamily);
            string extension = Path.GetExtension(full).ToLowerInvariant();
            string filter = extension == ".dot" ? "MS Word 97 Vorlage" : "MS Word 97";
            string converted = Convert(source, directory, extension.TrimStart('.'), filter);
            if (File.Exists(full))
            {
                File.Copy(full, full + ".bak", true);
                File.Move(converted, full, true);
            }
            else File.Move(converted, full, false);
        }
        finally { TryDeleteDirectory(directory); }
    }

    private static string Convert(string input, string outputDirectory, string format, string filter)
    {
        string executable = Executable ?? throw new PlatformNotSupportedException("编辑 DOC/DOT 需要安装 LibreOffice；DOCX/DOTX 无需外部转换器。");
        var info = new FileInfo(input);
        if (!info.Exists) throw new FileNotFoundException("Office input not found.", input);
        if (info.Length > 128 * 1024 * 1024) throw new InvalidDataException("Legacy Office input exceeds 128 MiB.");
        Directory.CreateDirectory(outputDirectory);
        string expected = Path.Combine(outputDirectory, Path.GetFileNameWithoutExtension(input) + "." + format);
        if (File.Exists(expected)) throw new IOException("Conversion output already exists.");
        var result = ToolRunner.RunAsync(executable, ["--headless", "--nologo", "--nodefault", "--nolockcheck", "--convert-to", format + ":" + filter, "--outdir", outputDirectory, Path.GetFullPath(input)]).GetAwaiter().GetResult();
        result.EnsureSuccess();
        if (!File.Exists(expected) || new FileInfo(expected).Length == 0) throw new InvalidDataException("LibreOffice did not produce the expected document.");
        return expected;
    }

    private static string? FindExecutable()
    {
        string file = OperatingSystem.IsWindows() ? "soffice.exe" : "soffice";
        var candidates = new List<string>();
        if (Environment.GetEnvironmentVariable("FOXSUITE_LIBREOFFICE") is string configured && configured.Length != 0) candidates.Add(configured);
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "tools", file));
        if (OperatingSystem.IsWindows())
        {
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "LibreOffice", "program", file));
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "LibreOffice", "program", file));
        }
        if (Environment.GetEnvironmentVariable("PATH") is string path)
            foreach (string directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)) candidates.Add(Path.Combine(directory, file));
        return candidates.FirstOrDefault(File.Exists);
    }

    private static void TryDeleteDirectory(string path) { try { Directory.Delete(path, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
