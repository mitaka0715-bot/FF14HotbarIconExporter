using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace FF14HotbarIconExporter.Windows;

internal sealed class MainWindow : Window, IDisposable
{
    private readonly Plugin plugin;
    private int selectedHotbar;
    private int selectedCrossHotbar;
    private bool exportAllStandardHotbars;
    private bool exportAllCrossHotbars;
    private bool useJapaneseNames;
    private string outputDirectory = string.Empty;

    public MainWindow(Plugin plugin)
        : base("FF14 アイコン抽出##FF14HotbarIconExporter")
    {
        this.plugin = plugin;
        plugin.Configuration.EnsureDefaults();
        selectedHotbar = plugin.Configuration.SelectedHotbar;
        selectedCrossHotbar = plugin.Configuration.SelectedCrossHotbar;
        exportAllStandardHotbars = plugin.Configuration.ExportAllStandardHotbars;
        exportAllCrossHotbars = plugin.Configuration.ExportAllCrossHotbars;
        useJapaneseNames = plugin.Configuration.UseJapaneseNames;
        outputDirectory = plugin.Configuration.OutputDirectory;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(820, 600),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public void Dispose()
    {
    }

    public override void Draw()
    {
        ImGui.TextUnformatted("FF14のホットバーや表示中メニューから、アイコンをPNGで保存します。");
        ImGui.Spacing();

        DrawOutputDirectorySetting();

        if (ImGui.Checkbox("一覧名を日本語で保存", ref useJapaneseNames))
        {
            plugin.Configuration.UseJapaneseNames = useJapaneseNames;
            plugin.Configuration.Save();
        }

        ImGui.Separator();
        DrawVisibleMenuControls();
        ImGui.Separator();
        DrawHotbarControls();
        ImGui.Separator();
        DrawSupplementControls();
        ImGui.Separator();

        ImGui.TextUnformatted(plugin.Exporter.LastStatus);

        var previewItems = exportAllStandardHotbars
            ? plugin.Exporter.InspectAllStandardHotbars()
            : plugin.Exporter.Inspect((uint)selectedHotbar);

        if (ImGui.BeginTable("ExportPreviewTable", 6, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollY))
        {
            ImGui.TableSetupColumn("種類");
            ImGui.TableSetupColumn("バー");
            ImGui.TableSetupColumn("スロット");
            ImGui.TableSetupColumn("ActionID");
            ImGui.TableSetupColumn("IconID");
            ImGui.TableSetupColumn("名前");
            ImGui.TableHeadersRow();

            foreach (var item in previewItems)
            {
                ImGui.TableNextRow();
                DrawCell(item.Source);
                DrawCell(item.HotbarNo.ToString());
                DrawCell(item.SlotNo.ToString());
                DrawCell(item.ActionId.ToString());
                DrawCell(item.IconId.ToString());
                DrawCell(item.ActionName);
            }

            ImGui.EndTable();
        }
    }

    private void DrawOutputDirectorySetting()
    {
        ImGui.TextUnformatted("保存先フォルダ");
        ImGui.SetNextItemWidth(620 * ImGuiHelpers.GlobalScale);
        if (ImGui.InputText("##OutputDirectory", ref outputDirectory, 512))
        {
            plugin.Configuration.OutputDirectory = outputDirectory;
            plugin.Configuration.Save();
        }

        ImGui.SameLine();
        if (ImGui.Button("既定に戻す"))
        {
            outputDirectory = Configuration.DefaultOutputDirectory;
            plugin.Configuration.OutputDirectory = outputDirectory;
            plugin.Configuration.Save();
        }
    }

    private void DrawVisibleMenuControls()
    {
        ImGui.TextUnformatted("FF14で表示中のメニューから書き出し");
        ImGui.TextUnformatted("ACTION LISTやMACRO ICONSを開いてから押してください。");

        ImGui.BeginDisabled(plugin.Exporter.IsExporting);
        if (ImGui.Button("表示中アクションリストを書き出し", new Vector2(300 * ImGuiHelpers.GlobalScale, 30 * ImGuiHelpers.GlobalScale)))
        {
            _ = plugin.Exporter.ExportCatalogAsync("visible_action_menu");
        }

        ImGui.SameLine();
        if (ImGui.Button("表示中マクロアイコンを書き出し", new Vector2(300 * ImGuiHelpers.GlobalScale, 30 * ImGuiHelpers.GlobalScale)))
        {
            _ = plugin.Exporter.ExportCatalogAsync("macro_icons");
        }

        ImGui.EndDisabled();
    }

    private void DrawHotbarControls()
    {
        ImGui.TextUnformatted("ホットバーから書き出し");

        ImGui.BeginDisabled(exportAllStandardHotbars);
        ImGui.SetNextItemWidth(120 * ImGuiHelpers.GlobalScale);
        if (ImGui.InputInt("通常ホットバー", ref selectedHotbar))
        {
            selectedHotbar = Math.Clamp(selectedHotbar, 1, 10);
            plugin.Configuration.SelectedHotbar = selectedHotbar;
            plugin.Configuration.Save();
        }
        ImGui.EndDisabled();

        if (ImGui.Checkbox("通常ホットバーをすべて書き出し", ref exportAllStandardHotbars))
        {
            plugin.Configuration.ExportAllStandardHotbars = exportAllStandardHotbars;
            plugin.Configuration.Save();
        }

        ImGui.BeginDisabled(plugin.Exporter.IsExporting);
        if (ImGui.Button("通常ホットバーを書き出し", new Vector2(260 * ImGuiHelpers.GlobalScale, 30 * ImGuiHelpers.GlobalScale)))
        {
            _ = plugin.Exporter.ExportStandardHotbarAsync((uint)selectedHotbar, exportAllStandardHotbars);
        }
        ImGui.EndDisabled();

        ImGui.Spacing();

        ImGui.BeginDisabled(exportAllCrossHotbars);
        ImGui.SetNextItemWidth(120 * ImGuiHelpers.GlobalScale);
        if (ImGui.InputInt("クロスホットバー", ref selectedCrossHotbar))
        {
            selectedCrossHotbar = Math.Clamp(selectedCrossHotbar, 1, 8);
            plugin.Configuration.SelectedCrossHotbar = selectedCrossHotbar;
            plugin.Configuration.Save();
        }
        ImGui.EndDisabled();

        if (ImGui.Checkbox("クロスホットバーをすべて書き出し", ref exportAllCrossHotbars))
        {
            plugin.Configuration.ExportAllCrossHotbars = exportAllCrossHotbars;
            plugin.Configuration.Save();
        }

        ImGui.BeginDisabled(plugin.Exporter.IsExporting);
        if (ImGui.Button("クロスホットバーを書き出し", new Vector2(260 * ImGuiHelpers.GlobalScale, 30 * ImGuiHelpers.GlobalScale)))
        {
            _ = plugin.Exporter.ExportCrossHotbarAsync((uint)selectedCrossHotbar, exportAllCrossHotbars);
        }
        ImGui.EndDisabled();
    }

    private void DrawSupplementControls()
    {
        if (!ImGui.CollapsingHeader("補助: Excel全件から書き出し"))
        {
            return;
        }

        ImGui.TextUnformatted("FF14画面から取れない時の補助です。数が多くなる場合があります。");

        ImGui.BeginDisabled(plugin.Exporter.IsExporting);
        DrawCatalogButton("全アクション", "actions");
        ImGui.SameLine();
        DrawCatalogButton("ロール候補", "role_actions");
        ImGui.SameLine();
        DrawCatalogButton("全ジェネラル", "general_actions");

        DrawCatalogButton("全エモート", "emotes");
        ImGui.SameLine();
        DrawCatalogButton("全アイテム", "items");
        ImGui.SameLine();
        DrawCatalogButton("全マウント", "mounts");
        ImGui.SameLine();
        DrawCatalogButton("全ミニオン", "minions");
        ImGui.SameLine();
        DrawCatalogButton("ジョブアイコン", "job_icons");
        ImGui.EndDisabled();
    }

    private void DrawCatalogButton(string label, string key)
    {
        if (ImGui.Button(label, new Vector2(180 * ImGuiHelpers.GlobalScale, 28 * ImGuiHelpers.GlobalScale)))
        {
            _ = plugin.Exporter.ExportCatalogAsync(key);
        }
    }

    private static void DrawCell(string value)
    {
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(value);
    }
}
