using System.Buffers.Binary;
using System.Text.Json.Nodes;
using WolfMTX.Core;

var root = Directory.CreateTempSubdirectory("WolfMTX-format-tests-");
const int headerSize = 24;
try
{
    static TextureData Group(string name, int width, int height, string space, string? normalY, params string[] channels) =>
        new(name, width, height, space, normalY, channels.Select((channel, index) =>
            new ChannelData(channel, Enumerable.Range(0, width * height)
                .Select(pixel => (byte)(1 + pixel + index * 20)).ToArray())).ToList());

    TextureData[] material =
    [
        Group("BaseColor", 3, 2, "srgb", null, "R", "G", "B", "A"),
        Group("Normal", 3, 2, "linear", "down", "X", "Y", "Z"),
        Group("Metalic", 2, 2, "linear", null, "Metalic"),
        Group("Roughness", 2, 2, "linear", null, "Roughness"),
        Group("MatCap", 2, 1, "srgb", null, "MatCapR", "MatCapG", "MatCapB"),
        Group("AO", 1, 1, "linear", null, "AO")
    ];

    string full = Path.Combine(root.FullName, "material.wolfmtx");
    WolfFile.Write(full, material);
    using (var file = WolfFile.Open(full))
    {
        Check(file.Textures.Select(texture => texture.Name).SequenceEqual(material.Select(texture => texture.Name)),
            "Texture order must survive.");
        foreach (var (expected, actual) in material.Zip(file.Textures))
        {
            Check((actual.Width, actual.Height, actual.ColorSpace, actual.NormalY) ==
                (expected.Width, expected.Height, expected.ColorSpace, expected.NormalY), "Texture metadata must survive.");
            Check(actual.Channels.Select(channel => channel.Name).SequenceEqual(expected.Channels.Select(channel => channel.Name)),
                "Channel names and order must survive.");
            foreach (var channel in expected.Channels)
                Check(file.ReadChannel(expected.Name, channel.Name).SequenceEqual(channel.Pixels), "Channel bytes must survive.");
        }
        var row = new byte[3];
        file.ReadRow("BaseColor", "G", 1, row);
        Check(row.SequenceEqual(material[0].Channels[1].Pixels[3..]), "ReadRow returned the wrong row.");
        Check(ChannelCatalog.Slots.Count == 13 &&
            ChannelCatalog.Slots.All(slot => file.GetChannel(slot.Group, slot.Name) is not null),
            "Full material must populate the 13 fixed slots.");
    }

    string partial = Path.Combine(root.FullName, "partial.wolfmtx");
    WolfFile.Write(partial, [Group("Normal", 1, 2, "linear", null, "X")]);
    using (var file = WolfFile.Open(partial))
    {
        Check(file.GetChannel("Normal", "X") is not null, "Filled slot is missing.");
        Check(file.GetChannel("Normal", "Y") is null, "An empty slot in a present group must resolve to null.");
        Check(file.GetChannel("AO", "AO") is null, "A slot in an absent group must resolve to null.");
    }

    string empty = Path.Combine(root.FullName, "empty.wolfmtx");
    WolfFile.Write(empty, []);
    using (var file = WolfFile.Open(empty))
        Check(file.Textures.Count == 0 && ChannelCatalog.Slots.All(slot => file.GetChannel(slot.Group, slot.Name) is null),
            "An empty file must resolve all 13 slots to null.");

    try
    {
        WolfFile.Write(Path.Combine(root.FullName, "custom.wolfmtx"), [Group("AO", 1, 1, "linear", null, "Height")]);
        throw new InvalidOperationException("Writer accepted an unknown channel.");
    }
    catch (InvalidDataException) { }

    byte[] original = File.ReadAllBytes(full);
    try
    {
        WolfFile.Write(full, [material[^1]]);
        throw new InvalidOperationException("Default writes must not overwrite existing files.");
    }
    catch (IOException)
    {
        Check(File.ReadAllBytes(full).SequenceEqual(original), "Failed create changed the existing file.");
    }
    var invalidTexture = material[^1] with { Width = 0 };
    try
    {
        WolfFile.Write(full, [invalidTexture], overwrite: true);
        throw new InvalidOperationException("Overwrite accepted invalid texture data.");
    }
    catch (InvalidDataException)
    {
        Check(File.ReadAllBytes(full).SequenceEqual(original), "Failed edit changed the existing file.");
    }
    WolfFile.Write(full, [material[^1]], overwrite: true);
    using (var replaced = WolfFile.Open(full))
        Check(replaced.Textures.Single().Name == "AO", "Edit did not replace the existing file.");

    string invalid = Path.Combine(root.FullName, "invalid.wolfmtx");
    Reject(original[..12], "truncated header");
    Reject(original[..^1], "truncated directory");
    byte[] future = (byte[])original.Clone();
    BinaryPrimitives.WriteInt32LittleEndian(future.AsSpan(8), WolfFile.Version + 1);
    Reject(future, "unsupported version");

    int directoryOffset = checked((int)BinaryPrimitives.ReadInt64LittleEndian(original.AsSpan(12)));
    var directory = JsonNode.Parse(original.AsSpan(directoryOffset))!;
    var channels = directory["textures"]![0]!["channels"]!;
    var first = channels[0]!;
    var second = channels[1]!;
    first["offset"] = headerSize - 1;
    RejectDirectory("offset inside header");
    first["offset"] = directoryOffset;
    RejectDirectory("offset inside directory");
    first["offset"] = headerSize;
    second["offset"] = headerSize;
    RejectDirectory("overlapping channel planes");
    second["offset"] = headerSize + 6;
    second["name"] = "R";
    RejectDirectory("duplicate channel name");
    second["name"] = "Legacy";
    string legacy = Path.Combine(root.FullName, "legacy.wolfmtx");
    File.WriteAllBytes(legacy, DirectoryWithUpdatedJson());
    using (var legacyFile = WolfFile.Open(legacy))
        Check(legacyFile.HasUnrecognizedChannels && legacyFile.ReadChannel("BaseColor", "Legacy").Length == 6 &&
            legacyFile.GetChannel("BaseColor", "G") is null, "Legacy data must remain readable.");
    second["name"] = "G";
    directory["sampleType"] = "uint16";
    RejectDirectory("unsupported sample type");

    Console.WriteLine("WolfMTX format checks passed.");

    void RejectDirectory(string scenario) => Reject(DirectoryWithUpdatedJson(), scenario);

    byte[] DirectoryWithUpdatedJson()
    {
        byte[] json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(directory);
        byte[] bytes = [.. original[..directoryOffset], .. json];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(20), json.Length);
        return bytes;
    }

    void Reject(byte[] bytes, string scenario)
    {
        File.WriteAllBytes(invalid, bytes);
        try
        {
            using var file = WolfFile.Open(invalid);
        }
        catch (Exception error) when (error is InvalidDataException or EndOfStreamException)
        {
            return;
        }
        throw new InvalidOperationException($"Reader accepted {scenario}.");
    }
}
finally
{
    root.Delete(recursive: true);
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}
