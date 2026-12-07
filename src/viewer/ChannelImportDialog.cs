using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using WolfMTX.Core;
using WolfMTX.Imaging;

namespace WolfMTX.Viewer;

internal sealed class ChannelImportDialog : Window
{
    private readonly ComboBox slots;
    private readonly ComboBox bands;

    public ChannelSlot Target => (ChannelSlot)slots.SelectedItem;
    public string Band => (string)bands.SelectedItem;

    public ChannelImportDialog(BitmapSource image, IReadOnlyList<ChannelSlot> targets, ChannelSlot? selected,
        bool replacing, int outputSize)
    {
        Title = replacing ? "Replace channel" : "Add channel";
        Width = 360;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        FontSize = 14;
        Background = SystemColors.WindowBrush;
        Foreground = SystemColors.WindowTextBrush;

        slots = new ComboBox { ItemsSource = targets, SelectedItem = targets.Contains(selected) ? selected : targets[0] };
        string[] available = ChannelImage.EditableBands(image);
        bands = new ComboBox { ItemsSource = available };
        SelectDefaultBand();
        slots.SelectionChanged += (_, _) => SelectDefaultBand();

        var body = new StackPanel { Margin = new Thickness(20) };
        if (replacing)
        {
            body.Children.Add(new TextBlock
            {
                Text = Target.ToString(),
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            });
        }
        else
        {
            AddField("Empty channel slot", slots);
        }
        AddField("Source component", bands);
        body.Children.Add(new TextBlock
        {
            Text = $"{image.PixelWidth} × {image.PixelHeight} → {outputSize} × {outputSize}",
            Margin = new Thickness(0, 0, 0, 12)
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var accept = new Button { Content = replacing ? "Replace" : "Add", IsDefault = true, MinWidth = 80, MinHeight = 30 };
        accept.Click += (_, _) => DialogResult = true;
        buttons.Children.Add(accept);
        buttons.Children.Add(new Button
        {
            Content = "Cancel", IsCancel = true, MinWidth = 80, MinHeight = 30, Margin = new Thickness(8, 0, 0, 0)
        });
        body.Children.Add(buttons);
        Content = body;
        Loaded += (_, _) => (replacing ? bands : slots).Focus();

        void SelectDefaultBand()
        {
            string preferred = Target.Name switch
            {
                "R" or "X" or "MatCapR" => "Red",
                "G" or "Y" or "MatCapG" => "Green",
                "B" or "Z" or "MatCapB" => "Blue",
                "A" => "Alpha",
                _ => "Grayscale"
            };
            bands.SelectedItem = available.Contains(preferred) ? preferred : available[0];
        }

        void AddField(string name, Control control)
        {
            body.Children.Add(new TextBlock { Text = name, Margin = new Thickness(0, 0, 0, 5) });
            control.MinHeight = 30;
            control.Margin = new Thickness(0, 0, 0, 12);
            control.VerticalContentAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(control, name);
            body.Children.Add(control);
        }
    }
}
