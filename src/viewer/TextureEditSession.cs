using WolfMTX.Core;

namespace WolfMTX.Viewer;

internal sealed class TextureEditSession
{
    private sealed record State(List<TextureData> Textures, int Resolution);

    private const int HistoryLimit = 12;
    private readonly List<State> undo = [];
    private readonly Stack<State> redo = [];
    private State current;
    private State saved;

    public IReadOnlyList<TextureData> Textures => current.Textures;
    public int Resolution => current.Resolution;
    public bool IsDirty => !ReferenceEquals(current, saved);
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;
    public IEnumerable<ChannelSlot> EmptySlots => ChannelCatalog.Slots.Where(slot =>
        !Textures.Any(texture => texture.Name == slot.Group && texture.Channels.Any(channel => channel.Name == slot.Name)));

    public TextureEditSession(WolfFile file, string? selectedTexture)
    {
        if (file.HasUnrecognizedChannels)
            throw new ArgumentException("This file contains legacy channels. Use the CLI to unpack it before migrating.");

        var selected = file.Textures.FirstOrDefault(texture => texture.Name == selectedTexture) ?? file.Textures.FirstOrDefault();
        var textures = file.Textures.Select(texture => new TextureData(
            texture.Name, texture.Width, texture.Height, texture.ColorSpace, texture.NormalY,
            texture.Channels.Select(channel => new ChannelData(channel.Name,
                file.ReadChannel(texture.Name, channel.Name))).ToList())).ToList();
        current = saved = new State(textures, selected is null ? 1024 : Math.Max(selected.Width, selected.Height));
    }

    public void MarkSaved() => saved = current;

    public void Resize(int size)
    {
        if (size is < 1 or > WolfFile.MaxDimension)
            throw new ArgumentOutOfRangeException(nameof(size));
        if (size == Resolution && Textures.All(texture => texture.Width == size && texture.Height == size))
            return;

        var textures = Textures.Select(texture => ResizeTexture(texture, size)).ToList();
        Commit(new State(textures, size));
    }

    public void SetChannel(string textureName, string channelName, byte[] pixels, int size, bool replace)
    {
        var definition = ChannelCatalog.FindGroup(textureName);
        if (definition is null || !definition.Channels.Contains(channelName))
            throw new ArgumentException($"Unknown channel slot: {textureName} / {channelName}.");

        var textures = Textures.ToList();
        int groupIndex = textures.FindIndex(texture => texture.Name == textureName);
        var group = groupIndex < 0 ? null : textures[groupIndex];
        int channelIndex = group?.Channels.FindIndex(channel => channel.Name == channelName) ?? -1;
        if (replace && channelIndex < 0)
            throw new ArgumentException("Select a channel to replace.");
        if (!replace && channelIndex >= 0)
            throw new ArgumentException($"Channel '{channelName}' already exists in '{textureName}'. Use Replace Channel.");

        int targetSize = Resolution;
        var replacement = new ChannelData(channelName, ResizePlane(pixels, size, size, targetSize));
        if (group is null)
        {
            textures.Add(new TextureData(textureName, targetSize, targetSize, definition.ColorSpace, null, [replacement]));
        }
        else
        {
            var channels = group.Channels.Select((channel, index) => index == channelIndex
                ? replacement
                : ResizeChannel(channel, group.Width, group.Height, targetSize)).ToList();
            if (!replace)
                channels.Add(replacement);
            textures[groupIndex] = group with { Width = targetSize, Height = targetSize, Channels = channels };
        }
        Commit(new State(textures, targetSize));
    }

    public void Undo()
    {
        if (!CanUndo)
            return;
        redo.Push(current);
        current = undo[^1];
        undo.RemoveAt(undo.Count - 1);
    }

    public void Redo()
    {
        if (!redo.TryPop(out var state))
            return;
        undo.Add(current);
        current = state;
    }

    private void Commit(State state)
    {
        undo.Add(current);
        if (undo.Count > HistoryLimit)
            undo.RemoveAt(0);
        current = state;
        redo.Clear();
    }

    private static TextureData ResizeTexture(TextureData texture, int size)
    {
        if (texture.Width == size && texture.Height == size)
            return texture;
        var channels = texture.Channels.Select(channel =>
            ResizeChannel(channel, texture.Width, texture.Height, size)).ToList();
        return texture with { Width = size, Height = size, Channels = channels };
    }

    private static ChannelData ResizeChannel(ChannelData channel, int width, int height, int size) =>
        channel with { Pixels = ResizePlane(channel.Pixels, width, height, size) };

    private static byte[] ResizePlane(byte[] source, int width, int height, int size)
    {
        if (width == size && height == size)
            return source;

        var pixels = new byte[size * size];
        var columns = Enumerable.Range(0, size).Select(x => Sample(x, width, size)).ToArray();
        for (int y = 0; y < size; y++)
        {
            var (top, bottom, vertical) = Sample(y, height, size);
            for (int x = 0; x < size; x++)
            {
                var (left, right, horizontal) = columns[x];
                double a = source[top * width + left] * (1 - horizontal) + source[top * width + right] * horizontal;
                double b = source[bottom * width + left] * (1 - horizontal) + source[bottom * width + right] * horizontal;
                pixels[y * size + x] = (byte)Math.Round(a * (1 - vertical) + b * vertical);
            }
        }
        return pixels;
    }

    private static (int Start, int End, double Fraction) Sample(int index, int sourceSize, int targetSize)
    {
        double coordinate = Math.Clamp((index + 0.5) * sourceSize / targetSize - 0.5, 0, sourceSize - 1);
        int start = (int)coordinate;
        return (start, Math.Min(start + 1, sourceSize - 1), coordinate - start);
    }
}
