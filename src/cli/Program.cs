using System.IO;
using System.Text.Json;
using System.Windows;
using WolfMTX.Core;
using WolfMTX.Viewer;

namespace WolfMTX.Cli;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            switch (args)
            {
                case ["pack", var manifest, var output]:
                    WolfFile.Write(output, ManifestCommands.Import(manifest));
                    return 0;
                case ["info", var input]:
                    using (var file = WolfFile.Open(input))
                        Console.WriteLine(JsonSerializer.Serialize(
                            new { version = WolfFile.Version, sampleType = "uint8", file.Textures },
                            ManifestCommands.JsonOptions));
                    return 0;
                case ["unpack", var input, var directory]:
                    using (var file = WolfFile.Open(input))
                        ManifestCommands.Export(file, directory);
                    return 0;
                case []:
                case ["view"]:
                case ["view", _]:
                    var app = new Application();
                    return app.Run(new ViewerWindow(args.Length == 2 ? args[1] : null));
                case ["--help"]:
                case ["-h"]:
                    PrintUsage(Console.Out);
                    return 0;
                default:
                    PrintUsage(Console.Error);
                    return 2;
            }
        }
        catch (Exception error) when (IsFileError(error))
        {
            Console.Error.WriteLine($"WolfMTX: {error.Message}");
            return 1;
        }
    }

    internal static bool IsFileError(Exception error) =>
        error is IOException or InvalidDataException or JsonException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.IO.FileFormatException
            or System.Runtime.InteropServices.COMException;

    private static void PrintUsage(TextWriter output)
    {
        output.WriteLine("WolfMTX pack <manifest.json> <output.wolfmtx>");
        output.WriteLine("WolfMTX info <input.wolfmtx>");
        output.WriteLine("WolfMTX unpack <input.wolfmtx> <new-directory>");
        output.WriteLine("WolfMTX view [input.wolfmtx]");
    }
}
