namespace WolfMTX.Core;

public sealed record ChannelGroup(string Name, string ColorSpace, IReadOnlyList<string> Channels);

public sealed record ChannelSlot(string Group, string Name)
{
    public override string ToString() => $"{Group} / {Name}";
}

public static class ChannelCatalog
{
    public static IReadOnlyList<ChannelGroup> Groups { get; } = Array.AsReadOnly<ChannelGroup>(
    [
        Group("BaseColor", "srgb", "R", "G", "B", "A"),
        Group("Normal", "linear", "X", "Y", "Z"),
        Group("Metalic", "linear", "Metalic"),
        Group("Roughness", "linear", "Roughness"),
        Group("MatCap", "unspecified", "MatCapR", "MatCapG", "MatCapB"),
        Group("AO", "linear", "AO")
    ]);

    public static IReadOnlyList<ChannelSlot> Slots { get; } = Array.AsReadOnly(
        Groups.SelectMany(group => group.Channels.Select(channel => new ChannelSlot(group.Name, channel))).ToArray());

    public static ChannelGroup? FindGroup(string name) => Groups.FirstOrDefault(group => group.Name == name);

    public static bool Contains(string group, string channel) => FindGroup(group)?.Channels.Contains(channel) == true;

    private static ChannelGroup Group(string name, string colorSpace, params string[] channels) =>
        new(name, colorSpace, Array.AsReadOnly(channels));
}
