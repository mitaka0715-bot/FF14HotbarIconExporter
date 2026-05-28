using Dalamud.Configuration;
using System;
using System.IO;

namespace FF14HotbarIconExporter;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public bool MainWindowVisible { get; set; } = true;
    public int SelectedHotbar { get; set; } = 1;
    public bool ExportAllStandardHotbars { get; set; }
    public int SelectedCrossHotbar { get; set; } = 1;
    public bool ExportAllCrossHotbars { get; set; }
    public bool UseJapaneseNames { get; set; } = true;
    public string OutputDirectory { get; set; } = DefaultOutputDirectory;

    public static string DefaultOutputDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "FF14PcShortcutPad",
        "icons");

    public void EnsureDefaults()
    {
        if (string.IsNullOrWhiteSpace(OutputDirectory))
        {
            OutputDirectory = DefaultOutputDirectory;
        }

        OutputDirectory = Environment.ExpandEnvironmentVariables(OutputDirectory.Trim());
    }

    public void Save()
    {
        EnsureDefaults();
        Plugin.PluginInterface.SavePluginConfig(this);
    }
}
