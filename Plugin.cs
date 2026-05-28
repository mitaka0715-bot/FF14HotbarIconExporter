using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FF14HotbarIconExporter.Services;
using FF14HotbarIconExporter.Windows;

namespace FF14HotbarIconExporter;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/fficonexport";

    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static ITextureReadbackProvider TextureReadbackProvider { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    internal Configuration Configuration { get; }
    internal HotbarIconExporterService Exporter { get; }
    internal WindowSystem WindowSystem { get; } = new("FF14HotbarIconExporter");

    private readonly MainWindow mainWindow;

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Configuration.EnsureDefaults();
        Exporter = new HotbarIconExporterService(Configuration);
        mainWindow = new MainWindow(this) { IsOpen = Configuration.MainWindowVisible };

        WindowSystem.AddWindow(mainWindow);
        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open the FF14 hotbar icon exporter."
        });

        PluginInterface.UiBuilder.Draw += WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleMainUi;

        Log.Information("FF14 Hotbar Icon Exporter loaded. Use /fficonexport to open.");
    }

    public void Dispose()
    {
        Configuration.MainWindowVisible = mainWindow.IsOpen;
        Configuration.Save();

        PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleMainUi;

        CommandManager.RemoveHandler(CommandName);
        WindowSystem.RemoveAllWindows();
        mainWindow.Dispose();
    }

    internal void ToggleMainUi()
    {
        mainWindow.Toggle();
        Configuration.MainWindowVisible = mainWindow.IsOpen;
        Configuration.Save();
    }

    private void OnCommand(string command, string args)
    {
        ToggleMainUi();
    }
}
