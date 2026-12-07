using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using WolfMTX.Cli;
using WolfMTX.Core;
using WolfMTX.Imaging;

namespace WolfMTX.Viewer;

internal sealed partial class ViewerWindow
{
    private bool updatingResolution;

    private bool HasPendingResolution => editor is not null &&
        ResolutionWidth.Text != editor.Resolution.ToString(CultureInfo.InvariantCulture);

    private bool HasUnsavedChanges => editor?.IsDirty == true || HasPendingResolution;

    private void ToggleEditMode(object sender, RoutedEventArgs args)
    {
        if (editor is not null)
        {
            LoadFile(filePath!);
            return;
        }
        if (file is null)
            return;

        try
        {
            editor = new TextureEditSession(file, CurrentSelection?.Texture.Name);
            RefreshTree();
            RefreshEditControls(resetResolution: true);
        }
        catch (Exception error) when (Program.IsFileError(error))
        {
            ShowEditError("Could not enter edit mode", error);
        }
    }

    private void RefreshEditControls(bool resetResolution = false)
    {
        EditBar.Visibility = editor is null ? Visibility.Collapsed : Visibility.Visible;
        bool hasLegacyChannels = file?.HasUnrecognizedChannels == true;
        EditModeButton.IsEnabled = filePath is not null && !hasLegacyChannels;
        EditModeButton.ToolTip = hasLegacyChannels
            ? "This file contains legacy channels. Use the CLI to unpack them before migrating."
            : null;
        EditModeButton.Content = editor is null ? "_Edit" : "_Done";
        if (resetResolution && editor is not null)
        {
            updatingResolution = true;
            ResolutionWidth.Text = ResolutionHeight.Text = editor.Resolution.ToString(CultureInfo.InvariantCulture);
            updatingResolution = false;
        }
        SaveButton.IsEnabled = HasUnsavedChanges;
        UndoButton.IsEnabled = editor?.CanUndo == true || HasPendingResolution;
        RedoButton.IsEnabled = editor?.CanRedo == true;
        ReplaceChannelButton.IsEnabled = editor is not null && CurrentSelection is { Channel: not null, HasImage: true };
        AddChannelButton.IsEnabled = editor?.EmptySlots.Any() == true;
        ApplyResolutionButton.IsEnabled = editor is not null && (HasPendingResolution ||
            editor.Textures.Any(texture => texture.Width != editor.Resolution || texture.Height != editor.Resolution));
        if (filePath is not null)
        {
            string name = Path.GetFileName(filePath);
            FileNameText.Text = HasUnsavedChanges ? $"{name} *" : name;
            Title = $"WolfMTX · {FileNameText.Text}";
        }
    }

    private void ResolutionTextChanged(object sender, TextChangedEventArgs args)
    {
        if (updatingResolution || editor is null)
            return;
        updatingResolution = true;
        var changed = (TextBox)sender;
        (changed == ResolutionWidth ? ResolutionHeight : ResolutionWidth).Text = changed.Text;
        updatingResolution = false;
        RefreshEditControls();
    }

    private void ResolutionKeyDown(object sender, KeyEventArgs args)
    {
        if (args.Key == Key.Enter)
        {
            args.Handled = true;
            ApplyResolution(sender, args);
        }
    }

    private bool TryReadResolution(out int size)
    {
        if (int.TryParse(ResolutionWidth.Text, NumberStyles.None, CultureInfo.InvariantCulture, out size)
            && size is >= 1 and <= WolfFile.MaxDimension)
            return true;
        MessageBox.Show(this, $"Enter a resolution from 1 to {WolfFile.MaxDimension} pixels.",
            "Invalid resolution", MessageBoxButton.OK, MessageBoxImage.Warning);
        ResolutionWidth.Focus();
        ResolutionWidth.SelectAll();
        return false;
    }

    private void ApplyResolution(object sender, RoutedEventArgs args)
    {
        if (editor is null || !TryReadResolution(out int size))
            return;
        editor.Resize(size);
        RefreshTree();
        RefreshEditControls(resetResolution: true);
    }

    private void ReplaceChannel(object sender, RoutedEventArgs args) => ImportChannel(replace: true);

    private void AddChannel(object sender, RoutedEventArgs args) => ImportChannel(replace: false);

    private void ImportChannel(bool replace)
    {
        var selected = CurrentSelection;
        if (editor is null)
            return;
        ChannelSlot[] targets = replace
            ? selected is { Slot: { } slot, HasImage: true } ? [slot] : []
            : editor.EmptySlots.ToArray();
        if (targets.Length == 0 || !TryReadResolution(out int size))
            return;

        var picker = new OpenFileDialog
        {
            Title = replace ? "Choose a replacement image" : "Choose an image to add",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff|All files (*.*)|*.*"
        };
        if (picker.ShowDialog(this) != true)
            return;

        try
        {
            var image = ChannelImage.Read(picker.FileName, squareOnly: true);
            var settings = new ChannelImportDialog(image, targets, selected?.Slot, replace, size)
            {
                Owner = this
            };
            if (settings.ShowDialog() != true)
                return;
            byte[] pixels = ChannelImage.ReadPlane(image, settings.Band);
            if (HasPendingResolution)
                editor.Resize(size);
            var target = settings.Target;
            editor.SetChannel(target.Group, target.Name, pixels, image.PixelWidth, replace);
            RefreshTree(target.Group, target.Name);
            RefreshEditControls(resetResolution: true);
        }
        catch (Exception error) when (Program.IsFileError(error))
        {
            ShowEditError("Could not import image", error);
        }
    }

    private void OnEditorShortcut(object sender, KeyEventArgs args)
    {
        if (editor is null || Keyboard.Modifiers != ModifierKeys.Control)
            return;
        switch (args.Key)
        {
            case Key.S: SaveEdits(sender, args); break;
            case Key.Z: UndoEdit(sender, args); break;
            case Key.Y: RedoEdit(sender, args); break;
            default: return;
        }
        args.Handled = true;
    }

    private void UndoEdit(object sender, RoutedEventArgs args)
    {
        if (editor is null)
            return;
        if (!HasPendingResolution)
        {
            editor.Undo();
            RefreshTree();
        }
        RefreshEditControls(resetResolution: true);
    }

    private void RedoEdit(object sender, RoutedEventArgs args)
    {
        if (editor?.CanRedo != true)
            return;
        editor.Redo();
        RefreshTree();
        RefreshEditControls(resetResolution: true);
    }

    private void SaveEdits(object sender, RoutedEventArgs args) => SaveDocument();

    private bool SaveDocument()
    {
        if (editor is null || !HasUnsavedChanges)
            return true;

        if (HasPendingResolution)
        {
            if (!TryReadResolution(out int size))
                return false;
            editor.Resize(size);
            RefreshTree();
            RefreshEditControls(resetResolution: true);
        }
        if (!editor.IsDirty)
            return true;

        try
        {
            file?.Dispose();
            file = null;
            WolfFile.Write(filePath!, editor.Textures, overwrite: true);
            editor.MarkSaved();
            RefreshEditControls();
            return true;
        }
        catch (Exception error) when (Program.IsFileError(error))
        {
            ShowEditError("Could not save WolfMTX file", error);
            return false;
        }
    }

    private bool ConfirmLeaving()
    {
        if (!HasUnsavedChanges)
            return true;

        var result = MessageBox.Show(this, $"Save changes to {Path.GetFileName(filePath)}?", "Unsaved changes",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return result == MessageBoxResult.No || (result == MessageBoxResult.Yes && SaveDocument());
    }

    private void ShowEditError(string title, Exception error) =>
        MessageBox.Show(this, error.Message, title, MessageBoxButton.OK, MessageBoxImage.Error);
}
