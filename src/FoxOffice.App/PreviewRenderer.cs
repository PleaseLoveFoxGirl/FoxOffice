using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FoxOffice.App;

public static class PreviewRenderer
{
    public static BitmapSource Render(UIElement page, int depth, bool grayscale, double contrast)
    {
        int width = depth switch { 0 => 640, 1 => 320, 2 => 80, 3 => 20, _ => throw new ArgumentOutOfRangeException(nameof(depth)) }; int height = (int)Math.Round(width * 320.0 / 480); var view = new Viewbox { Width = 640, Height = 426, Stretch = Stretch.Fill, Child = page }; view.Measure(new Size(640, 426)); view.Arrange(new Rect(0, 0, 640, 426)); var full = new RenderTargetBitmap(640, 426, 96, 96, PixelFormats.Pbgra32); full.Render(view); BitmapSource sampled = depth == 0 ? full : new TransformedBitmap(full, new ScaleTransform(width / 640.0, height / 426.0)); var converted = new FormatConvertedBitmap(sampled, PixelFormats.Bgra32, null, 0); byte[] pixels = new byte[width * height * 4]; converted.CopyPixels(pixels, width * 4, 0); try { double amount = Math.Clamp(contrast, -95, 95); double factor = (100 + amount) / (100 - amount); var lut = new byte[256]; for (int i = 0; i < 256; i++) lut[i] = (byte)Math.Clamp(Math.Round((i - 128) * factor + 128), 0, 255); for (int i = 0; i < pixels.Length; i += 4) { if (grayscale) { int luma = (pixels[i + 2] * 54 + pixels[i + 1] * 183 + pixels[i] * 19) >> 8; byte value = lut[luma]; pixels[i] = pixels[i + 1] = pixels[i + 2] = value; } else { pixels[i] = lut[pixels[i]]; pixels[i + 1] = lut[pixels[i + 1]]; pixels[i + 2] = lut[pixels[i + 2]]; } } var output = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null); output.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0); output.Freeze(); return output; } finally { CryptographicOperations.ZeroMemory(pixels); }
    }
}
