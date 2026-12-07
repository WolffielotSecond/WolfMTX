using System.IO;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using WolfMTX.Cli;
using WolfMTX.Core;

namespace WolfMTX.Viewer;

internal sealed partial class ViewerWindow : Window
{
    private readonly Dictionary<string, Brush> defaultPalette;
    private WolfFile? file;
    private string? filePath;
    private TextureEditSession? editor;

    private delegate void ReadRow(string channel, int row, Span<byte> pixels);

    private sealed record DisplayTexture(ChannelGroup Definition, int Width, int Height, string ColorSpace,
        string? NormalY, IReadOnlyList<string> Channels, ReadRow? Read)
    {
        public string Name => Definition.Name;
    }

    private sealed record Selection(DisplayTexture Texture, string? Channel)
    {
        public bool HasImage => Channel is null ? Texture.Channels.Count > 0 : Texture.Channels.Contains(Channel);
        public ChannelSlot? Slot => Channel is null ? null : new ChannelSlot(Texture.Name, Channel);
    }

    private Selection? CurrentSelection => (Textures.SelectedItem as TreeViewItem)?.Tag as Selection;

    public ViewerWindow(string? initialPath)
    {
        InitializeComponent();
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Open, (_, _) => OpenFile()));
        defaultPalette = Resources.Keys.OfType<string>()
            .Where(key => Resources[key] is Brush)
            .ToDictionary(key => key, key => (Brush)Resources[key]);
        ApplyPalette();
        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
        Closing += (_, args) => args.Cancel = !ConfirmLeaving();
        PreviewKeyDown += OnEditorShortcut;
        if (initialPath is not null)
            Loaded += (_, _) => LoadFile(initialPath);
        RefreshTree();
        Closed += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;
            file?.Dispose();
        };
    }

    private void OnSystemParametersChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(SystemParameters.HighContrast))
            ApplyPalette();
    }

    private void ApplyPalette()
    {
        if (!SystemParameters.HighContrast)
        {
            foreach (var (key, brush) in defaultPalette)
                Resources[key] = brush;
            return;
        }

        Resources["ViewerWindowBackground"] = SystemColors.WindowBrush;
        Resources["ViewerSurface"] = SystemColors.WindowBrush;
        Resources["ViewerBorder"] = SystemColors.WindowTextBrush;
        Resources["ViewerText"] = SystemColors.WindowTextBrush;
        Resources["ViewerSecondaryText"] = SystemColors.WindowTextBrush;
        Resources["ViewerAccent"] = SystemColors.HighlightBrush;
        Resources["ViewerOnAccent"] = SystemColors.HighlightTextBrush;
        Resources["ViewerAccentHover"] = SystemColors.HighlightBrush;
        Resources["ViewerAccentPressed"] = SystemColors.HighlightBrush;
        Resources["ViewerSelection"] = SystemColors.HighlightBrush;
        Resources["ViewerSelectionText"] = SystemColors.HighlightTextBrush;
        Resources["ViewerHover"] = SystemColors.WindowBrush;
        Resources["ViewerCanvas"] = SystemColors.WindowBrush;
    }

    private void OpenFile()
    {
        var dialog = new OpenFileDialog { Filter = "WolfMTX files (*.wolfmtx)|*.wolfmtx|All files (*.*)|*.*" };
        if (dialog.ShowDialog(this) == true)
            LoadFile(dialog.FileName);
    }

    private void LoadFile(string path, bool confirmEdits = true)
    {
        if (confirmEdits && !ConfirmLeaving())
            return;

        try
        {
            string fullPath = Path.GetFullPath(path);
            var next = WolfFile.Open(fullPath);
            file?.Dispose();
            file = next;
            filePath = fullPath;
            editor = null;
            RefreshTree();
            RefreshEditControls(resetResolution: true);
        }
        catch (Exception error) when (Program.IsFileError(error))
        {
            MessageBox.Show(this, error.Message, "Could not open WolfMTX file", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RefreshTree(string? textureName = null, string? channelName = null)
    {
        var selected = CurrentSelection;
        textureName ??= selected?.Texture.Name;
        channelName ??= selected?.Channel;
        bool restoreTreeFocus = Textures.IsKeyboardFocusWithin;
        var expanded = Textures.Items.Cast<TreeViewItem>().ToDictionary(
            row => ((Selection)row.Tag).Texture.Name, row => row.IsExpanded);
        Textures.Items.Clear();
        TreeViewItem? nextSelection = null;
        foreach (var texture in DisplayTextures())
        {
            var group = new TreeViewItem
            {
                Header = texture.Name,
                Tag = new Selection(texture, null),
                IsExpanded = expanded.GetValueOrDefault(texture.Name, true)
            };
            TreeViewItem? childSelection = null;
            foreach (string channel in texture.Definition.Channels)
            {
                var selection = new Selection(texture, channel);
                var child = new TreeViewItem
                {
                    Header = selection.HasImage ? channel : $"{channel} · Empty",
                    Tag = selection
                };
                System.Windows.Automation.AutomationProperties.SetName(child,
                    selection.HasImage ? channel : $"{channel}, empty");
                group.Items.Add(child);
                if (channel == channelName)
                    childSelection = child;
            }
            Textures.Items.Add(group);
            if (texture.Name == textureName)
            {
                nextSelection = childSelection ?? group;
                if (childSelection is not null)
                    group.IsExpanded = true;
            }
        }
        var item = nextSelection ?? (TreeViewItem)Textures.Items[0];
        item.IsSelected = true;
        item.BringIntoView();
        if (restoreTreeFocus)
            item.Focus();
    }

    private IEnumerable<DisplayTexture> DisplayTextures()
    {
        WolfFile? source = file;
        foreach (var definition in ChannelCatalog.Groups)
        {
            var pending = editor?.Textures.FirstOrDefault(texture => texture.Name == definition.Name);
            if (pending is not null)
            {
                var planes = pending.Channels.ToDictionary(channel => channel.Name, channel => channel.Pixels);
                yield return new DisplayTexture(definition, pending.Width, pending.Height, pending.ColorSpace,
                    pending.NormalY, definition.Channels.Where(planes.ContainsKey).ToArray(),
                    (channel, row, pixels) => planes[channel].AsSpan(row * pending.Width, pending.Width).CopyTo(pixels));
                continue;
            }

            var stored = editor is null ? source?.Textures.FirstOrDefault(texture => texture.Name == definition.Name) : null;
            if (stored is not null)
            {
                var present = definition.Channels.Where(name => stored.Channels.Any(channel => channel.Name == name)).ToArray();
                yield return new DisplayTexture(definition, stored.Width, stored.Height, stored.ColorSpace,
                    stored.NormalY, present, (channel, row, pixels) => source!.ReadRow(stored.Name, channel, row, pixels));
                continue;
            }

            yield return new DisplayTexture(definition, 0, 0, definition.ColorSpace, null, [], null);
        }
    }

    private void ShowSelection(object sender, RoutedPropertyChangedEventArgs<object> args)
    {
        if (filePath is null || args.NewValue is not TreeViewItem { Tag: Selection selection })
            return;

        ReplaceChannelButton.IsEnabled = editor is not null && selection.Channel is not null && selection.HasImage;
        var (texture, channel) = selection;
        SelectionTitle.Text = channel is null ? texture.Name : $"{texture.Name} / {channel}";
        if (!selection.HasImage)
        {
            SelectionDetails.Visibility = Visibility.Collapsed;
            ShowPreviewMessage(channel is null ? "This texture has no assigned channels." : "This channel is empty.");
            return;
        }
        string normal = texture.NormalY is null ? "" : $"  ·  Normal Y {texture.NormalY}";
        SelectionDetails.Text = $"{texture.Width} × {texture.Height}  ·  {texture.ColorSpace}  ·  uint8{normal}";
        SelectionDetails.Visibility = Visibility.Visible;
        try
        {
            Preview.Source = Render(texture, channel);
            Canvas.Visibility = Visibility.Visible;
            PreviewMessage.Visibility = Visibility.Collapsed;
        }
        catch (Exception error) when (Program.IsFileError(error))
        {
            ShowPreviewMessage($"Could not read preview. {error.Message}");
        }
    }

    private void ShowPreviewMessage(string message)
    {
        Preview.Source = null;
        Canvas.Visibility = Visibility.Collapsed;
        PreviewMessageText.Text = message;
        PreviewMessage.Visibility = Visibility.Visible;
    }

    private static BitmapSource Render(DisplayTexture texture, string? channel)
    {
        string[] bands = channel is null ? DisplayChannels(texture) : [channel];
        double scale = Math.Min(1.0, 1280.0 / Math.Max(texture.Width, texture.Height));
        int width = Math.Max(1, (int)Math.Round(texture.Width * scale));
        int height = Math.Max(1, (int)Math.Round(texture.Height * scale));
        var pixels = new byte[width * height * 4];
        var rows = bands.Select(_ => new byte[texture.Width]).ToArray();
        for (int y = 0; y < height; y++)
        {
            int sourceY = y * texture.Height / height;
            for (int i = 0; i < bands.Length; i++)
                texture.Read!(bands[i], sourceY, rows[i]);
            for (int x = 0; x < width; x++)
            {
                int sourceX = x * texture.Width / width;
                int offset = (y * width + x) * 4;
                pixels[offset] = rows[bands.Length == 1 ? 0 : 2][sourceX];
                pixels[offset + 1] = rows[bands.Length == 1 ? 0 : 1][sourceX];
                pixels[offset + 2] = rows[0][sourceX];
                pixels[offset + 3] = bands.Length == 4 ? rows[3][sourceX] : byte.MaxValue;
            }
        }
        return BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
    }

    private static string[] DisplayChannels(DisplayTexture texture)
    {
        string[] color = texture.Name switch
        {
            "BaseColor" => ["R", "G", "B"],
            "Normal" => ["X", "Y", "Z"],
            "MatCap" => ["MatCapR", "MatCapG", "MatCapB"],
            _ => []
        };
        var names = texture.Channels.ToHashSet(StringComparer.Ordinal);
        if (color.Length == 0 || !color.All(names.Contains))
            return [texture.Channels[0]];
        return texture.Name == "BaseColor" && names.Contains("A") ? [.. color, "A"] : color;
    }
}
