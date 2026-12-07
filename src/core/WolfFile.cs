using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WolfMTX.Core;

public sealed record Channel(string Name, long Offset, long Length);
public sealed record Texture(
    string Name, int Width, int Height, string ColorSpace,
    string? NormalY, IReadOnlyList<Channel> Channels);
public sealed record ChannelData(string Name, byte[] Pixels);
public sealed record TextureData(
    string Name, int Width, int Height, string ColorSpace,
    string? NormalY, List<ChannelData> Channels);

public sealed class WolfFile : IDisposable
{
    private static ReadOnlySpan<byte> Magic => "WOLFMTX\0"u8;
    private const int HeaderSize = 24;
    private const int MaxDirectoryBytes = 4 * 1024 * 1024;
    public const int MaxDimension = 16384;
    public const int Version = 1;

    private sealed record DirectoryData(string SampleType, List<Texture> Textures);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly FileStream stream;
    public IReadOnlyList<Texture> Textures { get; }
    public bool HasUnrecognizedChannels => Textures.Any(texture =>
        texture.Channels.Any(channel => !ChannelCatalog.Contains(texture.Name, channel.Name)));

    private WolfFile(FileStream stream, List<Texture> textures)
    {
        this.stream = stream;
        Textures = textures.Select(texture =>
            texture with { Channels = texture.Channels.ToList().AsReadOnly() }).ToList().AsReadOnly();
    }

    public static WolfFile Open(string path)
    {
        var stream = File.OpenRead(path);
        try
        {
            Span<byte> header = stackalloc byte[HeaderSize];
            stream.ReadExactly(header);
            if (!header[..8].SequenceEqual(Magic))
                throw new InvalidDataException("File signature is not WolfMTX.");
            int version = BinaryPrimitives.ReadInt32LittleEndian(header[8..]);
            if (version != Version)
                throw new InvalidDataException($"Unsupported WolfMTX version: {version}.");
            long offset = BinaryPrimitives.ReadInt64LittleEndian(header[12..]);
            int length = BinaryPrimitives.ReadInt32LittleEndian(header[20..]);
            if (length is <= 0 or > MaxDirectoryBytes || offset < HeaderSize ||
                offset != stream.Length - length)
                throw new InvalidDataException("Invalid WolfMTX directory range.");

            stream.Position = offset;
            byte[] json = new byte[length];
            stream.ReadExactly(json);
            var directory = JsonSerializer.Deserialize<DirectoryData>(json, JsonOptions)
                ?? throw new InvalidDataException("Missing WolfMTX directory.");
            Validate(directory, offset);
            return new WolfFile(stream, directory.Textures);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    public static void Write(string path, IReadOnlyList<TextureData> textures, bool overwrite = false)
    {
        long offset = HeaderSize;
        var entries = new List<Texture>();
        foreach (var texture in textures)
        {
            var channels = new List<Channel>();
            foreach (var channel in texture.Channels)
            {
                if (!ChannelCatalog.Contains(texture.Name, channel.Name))
                    throw new InvalidDataException($"Unknown channel slot: {texture.Name} / {channel.Name}.");
                channels.Add(new Channel(channel.Name, offset, channel.Pixels.LongLength));
                offset = checked(offset + channel.Pixels.LongLength);
            }
            entries.Add(new Texture(texture.Name, texture.Width, texture.Height,
                texture.ColorSpace, texture.NormalY, channels));
        }

        var directory = new DirectoryData("uint8", entries);
        Validate(directory, offset);
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(directory, JsonOptions);
        if (json.Length > MaxDirectoryBytes)
            throw new InvalidDataException("WolfMTX directory is larger than 4 MiB.");

        Span<byte> header = stackalloc byte[HeaderSize];
        Magic.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header[8..], Version);
        BinaryPrimitives.WriteInt64LittleEndian(header[12..], offset);
        BinaryPrimitives.WriteInt32LittleEndian(header[20..], json.Length);

        string destination = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(destination)!, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                output.Write(header);
                foreach (var texture in textures)
                    foreach (var channel in texture.Channels)
                        output.Write(channel.Pixels);
                output.Write(json);
            }
            File.Move(temporary, destination, overwrite);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    public byte[] ReadChannel(string texture, string channel)
    {
        var entry = FindChannel(texture, channel);
        var pixels = new byte[checked((int)entry.Length)];
        ReadAt(entry.Offset, pixels);
        return pixels;
    }

    public Channel? GetChannel(string texture, string channel) =>
        Textures.FirstOrDefault(entry => entry.Name == texture)?.Channels.FirstOrDefault(entry => entry.Name == channel);

    public void ReadRow(string texture, string channel, int row, Span<byte> pixels)
    {
        var group = Textures.FirstOrDefault(entry => entry.Name == texture)
            ?? throw new KeyNotFoundException($"Unknown texture: {texture}.");
        var plane = FindChannel(group, channel);
        if (row < 0 || row >= group.Height || pixels.Length != group.Width)
            throw new ArgumentException("Requested row is outside the texture or has the wrong span size.");
        ReadAt(plane.Offset + (long)group.Width * row, pixels);
    }

    private Channel FindChannel(string texture, string channel)
    {
        return GetChannel(texture, channel)
            ?? throw new KeyNotFoundException($"No pixel data for {texture}/{channel}.");
    }

    private static Channel FindChannel(Texture texture, string channel) =>
        texture.Channels.FirstOrDefault(entry => entry.Name == channel)
            ?? throw new KeyNotFoundException($"Unknown channel: {texture.Name}/{channel}.");

    private void ReadAt(long offset, Span<byte> pixels)
    {
        lock (stream)
        {
            stream.Position = offset;
            stream.ReadExactly(pixels);
        }
    }

    private static void Validate(DirectoryData directory, long directoryOffset)
    {
        if (directory.SampleType != "uint8" || directory.Textures is null)
            throw new InvalidDataException("WolfMTX v1 requires uint8 samples and a textures array.");

        var names = new HashSet<string>(StringComparer.Ordinal);
        var ranges = new List<Channel>();
        foreach (var texture in directory.Textures)
        {
            if (texture is null || string.IsNullOrWhiteSpace(texture.Name) || !names.Add(texture.Name))
                throw new InvalidDataException("Missing or duplicate texture name.");
            if (texture.Width is <= 0 or > MaxDimension || texture.Height is <= 0 or > MaxDimension)
                throw new InvalidDataException($"Invalid dimensions for {texture.Name}.");
            if (texture.ColorSpace is not ("srgb" or "linear" or "unspecified") ||
                texture.NormalY is not (null or "up" or "down"))
                throw new InvalidDataException($"Invalid color space or normal Y direction for {texture.Name}.");
            if (texture.Channels is not { Count: > 0 })
                throw new InvalidDataException($"No channels in {texture.Name}.");
            var channelNames = new HashSet<string>(StringComparer.Ordinal);
            long expectedLength = (long)texture.Width * texture.Height;
            foreach (var channel in texture.Channels)
            {
                if (channel is null || string.IsNullOrWhiteSpace(channel.Name) || !channelNames.Add(channel.Name))
                    throw new InvalidDataException($"Missing or duplicate channel name in {texture.Name}.");
                if (channel.Length != expectedLength || channel.Offset < HeaderSize ||
                    channel.Offset > directoryOffset - channel.Length)
                    throw new InvalidDataException($"Invalid range for {texture.Name}/{channel.Name}.");
                ranges.Add(channel);
            }
        }

        long previousEnd = HeaderSize;
        foreach (var channel in ranges.OrderBy(channel => channel.Offset))
        {
            if (channel.Offset < previousEnd)
                throw new InvalidDataException("Overlapping channel data.");
            previousEnd = channel.Offset + channel.Length;
        }
    }

    public void Dispose() => stream.Dispose();
}
