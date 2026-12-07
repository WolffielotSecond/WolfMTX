using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WolfMTX.Core;

namespace WolfMTX.Imaging;

internal static class ChannelImage
{
    public static BitmapSource Read(string path, bool squareOnly = false)
    {
        using var input = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(input,
            BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
            BitmapCacheOption.OnDemand);
        if (decoder.Frames.Count != 1)
            throw new InvalidDataException($"Expected a single image in {path}.");
        BitmapSource frame = decoder.Frames[0];
        if (squareOnly && frame.PixelWidth != frame.PixelHeight)
            throw new InvalidDataException("Choose a square image. The width and height must match.");
        if (frame.PixelWidth is <= 0 or > WolfFile.MaxDimension ||
            frame.PixelHeight is <= 0 or > WolfFile.MaxDimension)
            throw new InvalidDataException($"Image dimensions are out of range in {path}.");
        if (frame.Format != PixelFormats.Gray8 && frame.Format != PixelFormats.Bgr24 &&
            frame.Format != PixelFormats.Rgb24 && frame.Format != PixelFormats.Bgr32 &&
            frame.Format != PixelFormats.Bgra32)
            throw new InvalidDataException($"Unsupported pixel format {frame.Format} in {path}. Use 8-bit grayscale, RGB or RGBA.");

        // Material maps carry numeric samples. Color space is recorded in the manifest.
        bool gray = frame.Format == PixelFormats.Gray8;
        BitmapSource pixels = gray || frame.Format == PixelFormats.Bgra32
            ? frame : new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        int stride = checked(pixels.PixelWidth * (gray ? 1 : 4));
        var data = new byte[checked(stride * pixels.PixelHeight)];
        pixels.CopyPixels(data, stride, 0);
        // Preserve whether an alpha channel actually existed before conversion.
        PixelFormat format = gray ? PixelFormats.Gray8 : frame.Format == PixelFormats.Bgra32
            ? PixelFormats.Bgra32 : PixelFormats.Bgr32;
        return BitmapSource.Create(pixels.PixelWidth, pixels.PixelHeight, 96, 96, format, null, data, stride);
    }

    public static string[] EditableBands(BitmapSource image) =>
        image.Format == PixelFormats.Gray8 ? ["Grayscale"]
        : image.Format == PixelFormats.Bgra32 ? ["Grayscale", "Red", "Green", "Blue", "Alpha"]
        : ["Grayscale", "Red", "Green", "Blue"];

    public static byte[] ReadPlane(BitmapSource image, string band)
    {
        int width = image.PixelWidth;
        var plane = new byte[width * image.PixelHeight];
        if (image.Format == PixelFormats.Gray8)
        {
            image.CopyPixels(plane, width, 0);
            return plane;
        }

        int component = band switch { "Red" => 2, "Green" => 1, "Blue" => 0, "Alpha" => 3, _ => -1 };
        var row = new byte[width * 4];
        for (int y = 0; y < image.PixelHeight; y++)
        {
            image.CopyPixels(new System.Windows.Int32Rect(0, y, width, 1), row, row.Length, 0);
            for (int x = 0; x < width; x++)
            {
                int start = x * 4;
                plane[y * width + x] = component >= 0 ? row[start + component]
                    : (byte)((299 * row[start + 2] + 587 * row[start + 1] + 114 * row[start] + 500) / 1000);
            }
        }
        return plane;
    }
}
