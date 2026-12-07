using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WolfMTX.Core;

namespace WolfMTX.Cli;

internal static class ManifestCommands
{
    private sealed record Manifest(List<Group> Textures);
    private sealed record Group(string Name, string ColorSpace, string? NormalY, List<Source> Sources);
    private sealed record Source(string File, List<Mapping> Channels);
    private sealed record Mapping(string Name, string Band);

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    public static List<TextureData> Import(string path)
    {
        using var input = File.OpenRead(path);
        var manifest = JsonSerializer.Deserialize<Manifest>(input, JsonOptions);
        if (manifest?.Textures is not { Count: > 0 })
            throw new InvalidDataException("Manifest requires a non-empty textures array.");

        string root = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var textures = new List<TextureData>();
        foreach (var group in manifest.Textures)
        {
            if (group is null || string.IsNullOrWhiteSpace(group.Name) || group.Sources is not { Count: > 0 })
                throw new InvalidDataException("Each texture requires a name and at least one source.");

            var planes = new List<ChannelData>();
            int width = 0;
            int height = 0;
            foreach (var source in group.Sources)
            {
                if (source is null || string.IsNullOrWhiteSpace(source.File) || source.Channels is not { Count: > 0 })
                    throw new InvalidDataException($"Each source in {group.Name} needs a file and channel mappings.");
                var image = ReadImage(Path.GetFullPath(source.File, root));
                if (width != 0 && (width != image.PixelWidth || height != image.PixelHeight))
                    throw new InvalidDataException($"Source image dimensions differ within {group.Name}.");
                width = image.PixelWidth;
                height = image.PixelHeight;
                AppendPlanes(source, image, planes);
            }
            textures.Add(new TextureData(group.Name, width, height, group.ColorSpace, group.NormalY, planes));
        }
        return textures;
    }

    private static BitmapSource ReadImage(string path)
    {
        using var input = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(input,
            BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
            BitmapCacheOption.OnDemand);
        if (decoder.Frames.Count != 1)
            throw new InvalidDataException($"Expected a single image in {path}.");
        BitmapSource frame = decoder.Frames[0];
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

    private static void AppendPlanes(Source source, BitmapSource image, List<ChannelData> planes)
    {
        bool gray = image.Format == PixelFormats.Gray8;
        int step = gray ? 1 : 4;
        int count = checked(image.PixelWidth * image.PixelHeight);
        var mappings = new List<(int Band, byte[] Pixels)>();
        foreach (var mapping in source.Channels)
        {
            if (mapping is null || string.IsNullOrWhiteSpace(mapping.Name))
                throw new InvalidDataException($"Missing channel name in {source.File}.");
            int band = mapping.Band switch
            {
                "L" when gray => 0,
                "R" when !gray => 2,
                "G" when !gray => 1,
                "B" when !gray => 0,
                "A" when image.Format == PixelFormats.Bgra32 => 3,
                "opaque" => -1,
                _ => throw new InvalidDataException($"Band '{mapping.Band}' is unavailable in {source.File}.")
            };
            var samples = new byte[count];
            if (band < 0)
                Array.Fill(samples, byte.MaxValue);
            else
                mappings.Add((band, samples));
            planes.Add(new ChannelData(mapping.Name, samples));
        }

        if (mappings.Count == 0)
            return;
        int stride = image.PixelWidth * step;
        var row = new byte[stride];
        for (int y = 0; y < image.PixelHeight; y++)
        {
            image.CopyPixels(new System.Windows.Int32Rect(0, y, image.PixelWidth, 1), row, stride, 0);
            foreach (var (band, samples) in mappings)
                for (int x = 0; x < image.PixelWidth; x++)
                    samples[y * image.PixelWidth + x] = row[x * step + band];
        }
    }

    public static void Export(WolfFile file, string path)
    {
        string destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string parent = Path.GetDirectoryName(destination)
            ?? throw new ArgumentException("Unpack destination must be a new directory.");
        if (Path.Exists(destination))
            throw new IOException($"Unpack destination already exists: {destination}.");

        string temporary = Path.Combine(parent, $"{Guid.NewGuid():N}.tmp");
        Directory.CreateDirectory(temporary);
        try
        {
            var groups = new List<Group>();
            foreach (var texture in file.Textures)
            {
                var sources = new List<Source>();
                foreach (var channel in texture.Channels)
                {
                    // Numbered paths keep arbitrary channel names out of the filesystem.
                    string name = $"texture-{groups.Count + 1:D3}-channel-{sources.Count + 1:D3}.png";
                    byte[] pixels = file.ReadChannel(texture.Name, channel.Name);
                    var bitmap = BitmapSource.Create(texture.Width, texture.Height, 96, 96,
                        PixelFormats.Gray8, null, pixels, texture.Width);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using (var output = File.Create(Path.Combine(temporary, name)))
                        encoder.Save(output);
                    sources.Add(new Source(name, [new Mapping(channel.Name, "L")]));
                }
                groups.Add(new Group(texture.Name, texture.ColorSpace, texture.NormalY, sources));
            }
            File.WriteAllText(Path.Combine(temporary, "manifest.json"),
                JsonSerializer.Serialize(new Manifest(groups), JsonOptions));
            Directory.Move(temporary, destination);
        }
        finally
        {
            if (Directory.Exists(temporary))
                Directory.Delete(temporary, recursive: true);
        }
    }
}
