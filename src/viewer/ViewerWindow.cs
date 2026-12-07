using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using WolfMTX.Cli;
using WolfMTX.Core;

namespace WolfMTX.Viewer;

internal sealed class ViewerWindow : Window
{
    private static readonly Brush PanelBrush = new SolidColorBrush(Color.FromRgb(245, 246, 248));
    private static readonly Brush PreviewBrush = new SolidColorBrush(Color.FromRgb(32, 35, 41));
    private readonly TreeView textures = new() { BorderThickness = new Thickness(0), Background = PanelBrush };
    private readonly Image preview = new() { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
    private readonly TextBlock detail = new() { Text = "Open a WolfMTX file to preview its textures." };
    private WolfFile? file;

    public ViewerWindow(string? initialPath)
    {
        Title = "WolfMTX";
        Width = 1080;
        Height = 720;
        MinWidth = 600;
        MinHeight = 400;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 14;
        Background = Brushes.White;
        Padding = new Thickness(0);

        var open = new Button { Content = "_Open file…", Padding = new Thickness(14, 6, 14, 6) };
        open.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Filter = "WolfMTX files (*.wolfmtx)|*.wolfmtx|All files (*.*)|*.*" };
            if (dialog.ShowDialog(this) == true)
                LoadFile(dialog.FileName);
        };
        InputBindings.Add(new System.Windows.Input.KeyBinding(
            new System.Windows.Input.RoutedCommand(), System.Windows.Input.Key.O, System.Windows.Input.ModifierKeys.Control));
        CommandBindings.Add(new System.Windows.Input.CommandBinding(InputBindings[0].Command,
            (_, _) => open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))));

        AutomationProperties.SetName(textures, "Textures and channels");
        AutomationProperties.SetName(preview, "Texture preview");
        textures.Margin = new Thickness(10);
        textures.SelectedItemChanged += (_, _) => ShowSelection();
        detail.Margin = new Thickness(14, 9, 14, 9);
        detail.TextWrapping = TextWrapping.Wrap;

        var toolbar = new Border { Padding = new Thickness(12, 10, 12, 10), Child = open };
        open.HorizontalAlignment = HorizontalAlignment.Left;
        var workspace = new Grid();
        workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        workspace.ColumnDefinitions.Add(new ColumnDefinition());
        workspace.Children.Add(new Border { Background = PanelBrush, Child = textures });
        var canvas = new Border { Background = PreviewBrush, Padding = new Thickness(12), Child = preview };
        Grid.SetColumn(canvas, 1);
        workspace.Children.Add(canvas);

        var layout = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        DockPanel.SetDock(detail, Dock.Bottom);
        layout.Children.Add(toolbar);
        layout.Children.Add(detail);
        layout.Children.Add(workspace);
        Content = layout;
        if (initialPath is not null)
            Loaded += (_, _) => LoadFile(initialPath);
        Closed += (_, _) => file?.Dispose();
    }

    private void LoadFile(string path)
    {
        try
        {
            var next = WolfFile.Open(path);
            file?.Dispose();
            file = next;
            textures.Items.Clear();
            foreach (var texture in file.Textures)
            {
                var group = new TreeViewItem
                {
                    Header = texture.Name,
                    Tag = (texture, (string?)null),
                    IsExpanded = true
                };
                foreach (var channel in texture.Channels)
                    group.Items.Add(new TreeViewItem { Header = channel.Name, Tag = (texture, channel.Name) });
                textures.Items.Add(group);
            }
            Title = $"WolfMTX · {Path.GetFileName(path)}";
            ((TreeViewItem)textures.Items[0]).IsSelected = true;
        }
        catch (Exception error) when (Program.IsFileError(error))
        {
            MessageBox.Show(this, error.Message, "Could not open WolfMTX file", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ShowSelection()
    {
        if (file is null || textures.SelectedItem is not TreeViewItem { Tag: ValueTuple<Texture, string?> selection })
            return;

        var (texture, channel) = selection;
        try
        {
            preview.Source = Render(file, texture, channel);
            string name = channel is null ? texture.Name : $"{texture.Name} / {channel}";
            string normal = texture.NormalY is null ? "" : $"   ·   Normal Y {texture.NormalY}";
            detail.Text = $"{name}   ·   {texture.Width} × {texture.Height}   ·   {texture.ColorSpace}   ·   uint8{normal}";
        }
        catch (Exception error) when (Program.IsFileError(error))
        {
            preview.Source = null;
            detail.Text = $"Could not read preview. {error.Message}";
        }
    }

    private static BitmapSource Render(WolfFile file, Texture texture, string? channel)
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
                file.ReadRow(texture.Name, bands[i], sourceY, rows[i]);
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

    private static string[] DisplayChannels(Texture texture)
    {
        string[] color = texture.Name switch
        {
            "BaseColor" => ["R", "G", "B"],
            "Normal" => ["X", "Y", "Z"],
            "MatCap" => ["MatCapR", "MatCapG", "MatCapB"],
            _ => []
        };
        var names = texture.Channels.Select(channel => channel.Name).ToHashSet(StringComparer.Ordinal);
        if (color.Length == 0 || !color.All(names.Contains))
            return [texture.Channels[0].Name];
        return texture.Name == "BaseColor" && names.Contains("A") ? [.. color, "A"] : color;
    }
}
