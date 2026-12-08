using System.Text;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace FoxOffice.Core;

public sealed record PdfStudioInfo(int Pages, string? Title, string? Author, string? Subject, long Bytes);

/// <summary>Non-destructive PDF operations. Every operation writes a new file and never overwrites the source.</summary>
public static class PdfStudio
{
    private const long MaximumInputBytes = 128 * 1024 * 1024;
    public static PdfStudioInfo GetInfo(string path, string? password = null)
    {
        ValidateInput(path); using var document = OpenPig(path, password); if (document.NumberOfPages > 4096) throw new InvalidDataException("PDF exceeds 4096 pages."); var info = document.Information; return new PdfStudioInfo(document.NumberOfPages, info.Title, info.Author, info.Subject, new FileInfo(path).Length);
    }
    public static string ExtractText(string path, string? password = null)
    {
        ValidateInput(path); using var document = OpenPig(path, password); if (document.NumberOfPages > 4096) throw new InvalidDataException("PDF exceeds 4096 pages."); var text = new StringBuilder();
        for (int number = 1; number <= document.NumberOfPages; number++) { string page = document.GetPage(number).Text ?? ""; if (text.Length + page.Length + 32 > 16 * 1024 * 1024) throw new InvalidDataException("Extracted PDF text exceeds 16 MiB."); text.Append("\n\n--- Page ").Append(number).Append(" ---\n").Append(page); }
        return text.ToString();
    }
    public static void Merge(IEnumerable<string> inputs, string output)
    {
        ArgumentNullException.ThrowIfNull(inputs); var paths = inputs.ToList(); if (paths.Count is 0 or > 64) throw new ArgumentException("Merge requires 1–64 PDF files."); ValidateOutput(output); if (paths.Sum(path => new FileInfo(path).Length) > 512 * 1024 * 1024) throw new ArgumentException("Combined PDF input exceeds 512 MiB."); using var result = new PdfDocument();
        foreach (string path in paths) { ValidateInput(path); using var source = PdfReader.Open(path, PdfDocumentOpenMode.Import); if (result.PageCount + source.PageCount > 4096) throw new InvalidDataException("Merged PDF exceeds 4096 pages."); for (int i = 0; i < source.PageCount; i++) result.AddPage(source.Pages[i]); }
        if (result.PageCount == 0) throw new InvalidDataException("No pages to merge."); SaveNew(result, output);
    }
    public static void ExtractPages(string input, string output, IEnumerable<int> pages, string? password = null)
    {
        ValidateInput(input); ValidateOutput(output); var selected = pages?.ToList() ?? throw new ArgumentNullException(nameof(pages)); if (selected.Count is 0 or > 4096 || selected.Any(page => page < 1)) throw new ArgumentException("Invalid page selection."); using var source = OpenSharp(input, PdfDocumentOpenMode.Import, password); if (selected.Any(page => page > source.PageCount)) throw new ArgumentException("Page selection exceeds document length."); using var result = new PdfDocument(); foreach (int page in selected) result.AddPage(source.Pages[page - 1]); SaveNew(result, output);
    }
    public static void Rotate(string input, string output, IEnumerable<int> pages, int angle, string? password = null)
    {
        ValidateInput(input); ValidateOutput(output); if (angle % 90 != 0) throw new ArgumentException("Rotation must be a multiple of 90 degrees."); var selected = pages?.ToHashSet() ?? throw new ArgumentNullException(nameof(pages)); if (selected.Count == 0 || selected.Any(page => page < 1)) throw new ArgumentException("Invalid page selection."); using var source = OpenSharp(input, PdfDocumentOpenMode.Import, password); if (selected.Any(page => page > source.PageCount)) throw new ArgumentException("Page selection exceeds document length."); using var result = new PdfDocument();
        for (int i = 0; i < source.PageCount; i++) { var page = result.AddPage(source.Pages[i]); if (selected.Contains(i + 1)) page.Rotate = ((page.Rotate + angle) % 360 + 360) % 360; } SaveNew(result, output);
    }
    public static void Protect(string input, string output, string userPassword, string ownerPassword, string? inputPassword = null)
    {
        ValidateInput(input); ValidateOutput(output); ValidatePassword(userPassword); ValidatePassword(ownerPassword); using var document = OpenSharp(input, PdfDocumentOpenMode.Modify, inputPassword); document.SecuritySettings.UserPassword = userPassword; document.SecuritySettings.OwnerPassword = ownerPassword; document.SecuritySettings.PermitPrint = true; document.SecuritySettings.PermitExtractContent = false; document.SecuritySettings.PermitModifyDocument = false; document.SecuritySettings.PermitAnnotations = false; document.SecuritySettings.PermitAssembleDocument = false; SaveNew(document, output);
    }
    private static UglyToad.PdfPig.PdfDocument OpenPig(string path, string? password)
    {
        var options = new UglyToad.PdfPig.ParsingOptions { UseLenientParsing = false }; if (password is not null) options.Password = password; return UglyToad.PdfPig.PdfDocument.Open(path, options);
    }
    private static PdfDocument OpenSharp(string path, PdfDocumentOpenMode mode, string? password) { var document = password is null ? PdfReader.Open(path, mode) : PdfReader.Open(path, password, mode); if (document.PageCount > 4096) { document.Dispose(); throw new InvalidDataException("PDF exceeds 4096 pages."); } return document; }
    private static void ValidateInput(string path) { ArgumentException.ThrowIfNullOrWhiteSpace(path); var file = new FileInfo(path); if (!file.Exists) throw new FileNotFoundException("PDF not found.", path); if (file.Length > MaximumInputBytes) throw new InvalidDataException("PDF exceeds the 128 MiB input limit."); }
    private static void ValidateOutput(string path) { ArgumentException.ThrowIfNullOrWhiteSpace(path); string full = Path.GetFullPath(path); if (File.Exists(full)) throw new IOException("Output already exists; PDF tools never overwrite files."); Directory.CreateDirectory(Path.GetDirectoryName(full)!); }
    private static void ValidatePassword(string password) { if (Encoding.UTF8.GetByteCount(password) is < 8 or > 1024) throw new ArgumentException("PDF passwords must contain 8–1024 UTF-8 bytes."); }
    private static void SaveNew(PdfDocument document, string output)
    {
        string full = Path.GetFullPath(output); if (File.Exists(full)) throw new IOException("Output already exists."); string temporary = full + ".tmp." + Guid.NewGuid().ToString("N") + ".pdf"; try { document.Save(temporary); File.Move(temporary, full, false); } finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
