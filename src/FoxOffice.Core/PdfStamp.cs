using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace FoxOffice.Core;

public static class PdfStamp
{
    private static int resolverInstalled;
    public static void Apply(string input, string output, string watermark, bool addWatermark, bool addPageNumbers, string? password = null, byte opacity = 72)
    {
        var file = new FileInfo(input); if (!file.Exists || file.Length > 128 * 1024 * 1024) throw new InvalidDataException("PDF missing or exceeds 128 MiB."); if (File.Exists(output)) throw new IOException("Output already exists."); if (!addWatermark && !addPageNumbers) throw new ArgumentException("Select watermark and/or page numbers."); if (addWatermark && (string.IsNullOrWhiteSpace(watermark) || watermark.Length > 256 || opacity < 16)) throw new ArgumentException("Watermark must be 1–256 characters with opacity at least 16."); InstallResolver();
        using var source = password is null ? PdfReader.Open(input, PdfDocumentOpenMode.Import) : PdfReader.Open(input, password, PdfDocumentOpenMode.Import); if (source.PageCount > 4096) throw new InvalidDataException("PDF exceeds 4096 pages."); using var result = new PdfDocument(); foreach (var page in source.Pages) result.AddPage(page);
        var options = new XPdfFontOptions(PdfFontEncoding.Unicode); for (int i = 0; i < result.PageCount; i++) { var page = result.Pages[i]; using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append); double width = page.Width.Point, height = page.Height.Point; if (addWatermark) { double size = Math.Clamp(width / Math.Max(4, watermark.Length * 0.7), 10, 72); var font = new XFont("FoxSans", size, XFontStyleEx.Regular, options); var brush = new XSolidBrush(XColor.FromArgb(opacity, 100, 100, 100)); var state = gfx.Save(); gfx.TranslateTransform(width / 2, height / 2); gfx.RotateTransform(-45); gfx.DrawString(watermark, font, brush, new XPoint(0, 0), new XStringFormat { Alignment = XStringAlignment.Center, LineAlignment = XLineAlignment.Center }); gfx.Restore(state); } if (addPageNumbers) { var font = new XFont("FoxSans", 10, XFontStyleEx.Regular, options); gfx.DrawString($"{i + 1} / {result.PageCount}", font, XBrushes.DimGray, new XRect(0, height - 28, width - 24, 16), new XStringFormat { Alignment = XStringAlignment.Far, LineAlignment = XLineAlignment.Center }); } }
        string full = Path.GetFullPath(output); Directory.CreateDirectory(Path.GetDirectoryName(full)!); string temp = full + ".tmp." + Guid.NewGuid().ToString("N") + ".pdf"; try { result.Save(temp); File.Move(temp, full, false); } finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    private static void InstallResolver() { if (Interlocked.Exchange(ref resolverInstalled, 1) == 0) GlobalFontSettings.FontResolver = new FoxFontResolver(); }
    private sealed class FoxFontResolver : IFontResolver
    {
        private const string Face = "FoxSans";
        public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic) => new(Face, isBold, isItalic);
        public byte[] GetFont(string faceName)
        {
            string[] paths = OperatingSystem.IsWindows() ? [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", "segoeui.ttf"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", "arial.ttf")] : OperatingSystem.IsMacOS() ? ["/System/Library/Fonts/Supplemental/Arial.ttf"] : ["/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", "/usr/share/fonts/truetype/liberation2/LiberationSans-Regular.ttf", "/usr/share/fonts/truetype/freefont/FreeSans.ttf"]; string path = paths.FirstOrDefault(File.Exists) ?? throw new FileNotFoundException("No supported system sans-serif font was found."); if (new FileInfo(path).Length > 32 * 1024 * 1024) throw new InvalidDataException("Font exceeds 32 MiB."); return File.ReadAllBytes(path);
        }
    }
}
