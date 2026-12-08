using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FoxOffice.Core;

namespace FoxOffice.App;

public static class SealImageAnalyzer
{
    public static SealOverlapReport Analyze(string path, PixelRegion paper, PixelRegion red, PixelRegion black, PixelRegion overlap)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan); var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.Default); if (decoder.Frames.Count != 1) throw new InvalidDataException("Only single-frame images are supported."); var frame = decoder.Frames[0]; long count = (long)frame.PixelWidth * frame.PixelHeight; if (count is <= 0 or > 40_000_000) throw new InvalidDataException("Image dimensions exceed the 40-megapixel analysis limit.");
        var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgr24, null, 0); int stride = checked(converted.PixelWidth * 3); byte[] pixels = new byte[checked(stride * converted.PixelHeight)]; converted.CopyPixels(pixels, stride, 0); int width = converted.PixelWidth;
        return SealOverlapAnalyzer.Analyze(Read(pixels, width, paper), Read(pixels, width, red), Read(pixels, width, black), Read(pixels, width, overlap));
    }
    private static List<RgbPixel> Read(byte[] pixels, int width, PixelRegion region)
    {
        int height = pixels.Length / (width * 3); if (region.X < 0 || region.Y < 0 || region.Width <= 0 || region.Height <= 0 || region.X > width - region.Width || region.Y > height - region.Height || (long)region.Width * region.Height > 4_000_000) throw new ArgumentException($"Invalid region {region.X},{region.Y},{region.Width},{region.Height}."); var result = new List<RgbPixel>(region.Width * region.Height);
        for (int y = region.Y; y < region.Y + region.Height; y++) for (int x = region.X; x < region.X + region.Width; x++) { int offset = (y * width + x) * 3; result.Add(new(pixels[offset + 2], pixels[offset + 1], pixels[offset])); } return result;
    }
}
