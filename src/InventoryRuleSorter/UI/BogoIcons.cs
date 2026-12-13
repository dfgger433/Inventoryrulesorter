using System;
using System.IO;
using System.IO.Compression;

namespace InventoryRuleSorter;

// Optional local artwork only. Never load code or extract files from the mod.
internal static class BogoIcons
{
    internal static (byte[]? Settings, byte[]? Sort) Read(string path, Action<string>? warn)
    {
        if (string.IsNullOrWhiteSpace(path)) return default;
        try
        {
            using var file = File.OpenRead(path);
            using var archive = new ZipArchive(file, ZipArchiveMode.Read);
            return (ReadImage("settings"), ReadImage("sort"));

            byte[]? ReadImage(string name)
            {
                var entry = archive.GetEntry($"assets/bogosorter/textures/gui/{name}.png");
                if (entry == null || entry.Length is < 24 or > 65536) return null;
                using var input = entry.Open();
                using var reader = new BinaryReader(input);
                var bytes = reader.ReadBytes((int)entry.Length);
                return bytes.Length == entry.Length ? bytes : null;
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            warn?.Invoke($"Could not read local Bogo Sorter icons: {error.Message}");
            return default;
        }
    }
}
