using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game;
using Dalamud.Interface.Textures;
using FF14HotbarIconExporter.Models;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel;

namespace FF14HotbarIconExporter.Services;

internal sealed class HotbarIconExporterService
{
    private const uint StandardHotbarCount = 10;
    private const uint StandardSlotCount = 12;
    private const uint CrossHotbarCount = 8;
    private const uint CrossSlotCount = 16;
    private const uint CrossHotbarBaseIndex = 10;
    private const int MacroIconsPerPage = 25;

    private static readonly HashSet<string> KnownRoleActionNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Rampart", "Low Blow", "Provoke", "Interject", "Reprisal", "Arm's Length", "Shirk",
        "Second Wind", "Leg Sweep", "Bloodbath", "Feint", "True North",
        "Peloton", "Head Graze", "Foot Graze", "Leg Graze", "Tactician", "Dismantle",
        "Addle", "Sleep", "Swiftcast", "Lucid Dreaming", "Surecast", "Esuna", "Rescue",
    };

    private readonly Configuration configuration;

    public HotbarIconExporterService(Configuration configuration)
    {
        this.configuration = configuration;
    }

    public string OutputDirectory => configuration.OutputDirectory;

    public bool IsExporting { get; private set; }
    public string LastStatus { get; private set; } = "Ready.";
    public IReadOnlyList<HotbarIconExportItem> LastItems { get; private set; } = Array.Empty<HotbarIconExportItem>();

    public IReadOnlyList<HotbarIconExportItem> Inspect(uint hotbarNo)
    {
        return InspectRange("hotbar", hotbarNo, hotbarNo, StandardSlotCount, 0);
    }

    public IReadOnlyList<HotbarIconExportItem> InspectAllStandardHotbars()
    {
        return InspectRange("hotbar", 1, StandardHotbarCount, StandardSlotCount, 0);
    }

    public IReadOnlyList<HotbarIconExportItem> InspectCross(uint crossHotbarNo)
    {
        return InspectRange("cross", crossHotbarNo, crossHotbarNo, CrossSlotCount, CrossHotbarBaseIndex);
    }

    public IReadOnlyList<HotbarIconExportItem> InspectAllCrossHotbars()
    {
        return InspectRange("cross", 1, CrossHotbarCount, CrossSlotCount, CrossHotbarBaseIndex);
    }

    public async Task ExportStandardHotbarAsync(uint hotbarNo, bool exportAllStandardHotbars, CancellationToken cancellationToken = default)
    {
        var items = exportAllStandardHotbars ? InspectAllStandardHotbars() : Inspect(hotbarNo);
        await ExportItemsAsync(items, "standard hotbar", cancellationToken);
    }

    public async Task ExportCrossHotbarAsync(uint crossHotbarNo, bool exportAllCrossHotbars, CancellationToken cancellationToken = default)
    {
        var items = exportAllCrossHotbars ? InspectAllCrossHotbars() : InspectCross(crossHotbarNo);
        await ExportItemsAsync(items, "cross hotbar", cancellationToken);
    }

    public async Task ExportCatalogAsync(string catalogKey, CancellationToken cancellationToken = default)
    {
        var items = catalogKey switch
        {
            "actions" => ReadCatalog<Lumina.Excel.Sheets.Action>("actions", "action"),
            "role_actions" => ReadCatalog<Lumina.Excel.Sheets.Action>(
                "role_actions",
                "role_action",
                row => KnownRoleActionNames.Contains(GetBestName(row))),
            "general_actions" => ReadCatalog<Lumina.Excel.Sheets.GeneralAction>("general_actions", "general"),
            "emotes" => ReadCatalog<Lumina.Excel.Sheets.Emote>("emotes", "emote"),
            "items" => ReadCatalog<Lumina.Excel.Sheets.Item>("items", "item"),
            "mounts" => ReadMounts(),
            "minions" => ReadMinions(),
            "mounts_minions" => ReadMounts()
                .Concat(ReadMinions())
                .ToList(),
            "macro_icons" => ReadMacroIconSelection(),
            "visible_action_menu" => ReadVisibleActionMenu(),
            "job_icons" => ReadJobIcons(),
            _ => Array.Empty<HotbarIconExportItem>(),
        };

        await ExportItemsAsync(items, catalogKey.Replace('_', ' '), cancellationToken);
    }

    private async Task ExportItemsAsync(
        IReadOnlyList<HotbarIconExportItem> items,
        string label,
        CancellationToken cancellationToken)
    {
        if (IsExporting)
        {
            return;
        }

        IsExporting = true;
        LastStatus = $"Exporting {label}...";

        try
        {
            Directory.CreateDirectory(OutputDirectory);
            LastItems = items;

            if (items.Count == 0)
            {
                LastStatus = $"No exportable {label} icons found.";
                return;
            }

            var pngCodec = Plugin.TextureReadbackProvider
                .GetSupportedImageEncoderInfos()
                .FirstOrDefault(codec =>
                    codec.MimeTypes.Any(mime => string.Equals(mime, "image/png", StringComparison.OrdinalIgnoreCase)) ||
                    codec.Extensions.Any(ext => string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase)));

            if (pngCodec == null)
            {
                LastStatus = "PNG encoder was not found in Dalamud texture readback provider.";
                return;
            }

            var saved = 0;
            var skippedExisting = 0;
            foreach (var item in items)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(Path.GetDirectoryName(item.OutputPath) ?? OutputDirectory);

                try
                {
                    if (File.Exists(item.OutputPath))
                    {
                        skippedExisting++;
                        continue;
                    }

                    var sharedTexture = Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup((uint)item.IconId));
                    using var wrap = await sharedTexture.RentAsync(cancellationToken);
                    await Plugin.TextureReadbackProvider.SaveToFileAsync(
                        wrap,
                        pngCodec.ContainerGuid,
                        item.OutputPath,
                        leaveWrapOpen: true,
                        cancellationToken: cancellationToken);

                    saved++;
                }
                catch (Exception ex)
                {
                    Plugin.Log.Warning(ex, "Skipped icon {IconId} for {Name}.", item.IconId, item.ActionName);
                }
            }

            WriteNameIndexes(items);
            LastStatus = $"Exported {saved} {label} PNG file(s), skipped {skippedExisting} existing file(s), to {OutputDirectory}";
            Plugin.Log.Information("{Status}", LastStatus);
        }
        catch (Exception ex)
        {
            LastStatus = $"Export failed: {ex.Message}";
            Plugin.Log.Error(ex, "Failed to export icons.");
        }
        finally
        {
            IsExporting = false;
        }
    }

    private unsafe IReadOnlyList<HotbarIconExportItem> InspectRange(
        string source,
        uint firstHotbarNo,
        uint lastHotbarNo,
        uint slotCount,
        uint hotbarIndexOffset)
    {
        var result = new List<HotbarIconExportItem>();

        try
        {
            var hotbarModule = RaptureHotbarModule.Instance();
            if (hotbarModule == null || !hotbarModule->ModuleReady)
            {
                LastStatus = "Hotbar module is not ready yet.";
                return result;
            }

            for (var hotbarNo = firstHotbarNo; hotbarNo <= lastHotbarNo; hotbarNo++)
            {
                for (uint slotNo = 1; slotNo <= slotCount; slotNo++)
                {
                    var moduleHotbarId = hotbarNo + hotbarIndexOffset - 1;
                    var slot = hotbarModule->GetSlotById(moduleHotbarId, slotNo - 1);
                    if (slot == null)
                    {
                        continue;
                    }

                    var slotType = slot->ApparentSlotType;
                    var actionId = slot->ApparentActionId;
                    if (actionId == 0)
                    {
                        continue;
                    }

                    var iconId = slot->GetIconIdForSlot(slotType, actionId);
                    if (iconId <= 0)
                    {
                        continue;
                    }

                    var actionName = slot->GetDisplayNameForSlot(slotType, actionId).ToString();
                    if (string.IsNullOrWhiteSpace(actionName))
                    {
                        actionName = $"Action {actionId}";
                    }

                    var fileName = source == "cross"
                        ? $"cross_hotbar_{hotbarNo}_slot_{slotNo}_action_{actionId}_icon_{iconId}.png"
                        : $"hotbar_{hotbarNo}_slot_{slotNo}_action_{actionId}_icon_{iconId}.png";

                    result.Add(new HotbarIconExportItem(
                        source,
                        hotbarNo,
                        slotNo,
                        actionId,
                        iconId,
                        actionName,
                        Path.Combine(OutputDirectory, source, fileName)));
                }
            }

            LastStatus = $"Found {result.Count} exportable {source} icon(s).";
        }
        catch (Exception ex)
        {
            LastStatus = $"Inspect failed: {ex.Message}";
            Plugin.Log.Error(ex, "Failed to inspect hotbar icons.");
        }

        return result;
    }

    private IReadOnlyList<HotbarIconExportItem> ReadCatalog<T>(
        string folder,
        string prefix,
        Func<object, bool>? filter = null)
        where T : struct, IExcelRow<T>
    {
        var result = new List<HotbarIconExportItem>();

        try
        {
            var language = configuration.UseJapaneseNames ? ClientLanguage.Japanese : (ClientLanguage?)null;
            foreach (var row in Plugin.DataManager.GetExcelSheet<T>(language))
            {
                var boxed = (object)row;
                if (filter != null && !filter(boxed))
                {
                    continue;
                }

                var iconId = GetIconId(boxed);
                if (iconId <= 0)
                {
                    continue;
                }

                var rowId = GetRowId(boxed);
                var name = GetBestName(boxed);
                var safeName = ToSafeFileToken(name);
                var fileName = $"{prefix}_{rowId}_icon_{iconId}_{safeName}.png";

                result.Add(new HotbarIconExportItem(
                    folder,
                    rowId,
                    0,
                    rowId,
                    iconId,
                    name,
                    Path.Combine(OutputDirectory, folder, fileName)));
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Failed to read catalog {Folder}.", folder);
            LastStatus = $"Failed to read catalog {folder}: {ex.Message}";
        }

        return result;
    }

    private IReadOnlyList<HotbarIconExportItem> ReadGroupedCatalog<T>(
        string folder,
        string prefix,
        Func<object, bool>? filter = null)
        where T : struct, IExcelRow<T>
    {
        return ReadCatalog<T>(folder, prefix, filter)
            .GroupBy(item => item.IconId)
            .Select(group =>
            {
                var first = group.First();
                var names = group
                    .Select(item => item.ActionName)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var safeName = ToSafeFileToken(names.FirstOrDefault() ?? first.ActionName);

                return first with
                {
                    ActionName = string.Join(" / ", names),
                    OutputPath = Path.Combine(OutputDirectory, folder, $"{prefix}_icon_{first.IconId}_{safeName}.png"),
                };
            })
            .ToList();
    }

    private IReadOnlyList<HotbarIconExportItem> ReadMounts()
    {
        var result = new List<HotbarIconExportItem>();

        try
        {
            var language = configuration.UseJapaneseNames ? ClientLanguage.Japanese : (ClientLanguage?)null;
            foreach (var row in Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Mount>(language))
            {
                if (row.RowId == 0 || row.Icon <= 0)
                {
                    continue;
                }

                var name = row.Singular.ToString();
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = $"mount_{row.RowId}";
                }

                result.Add(new HotbarIconExportItem(
                    "mounts",
                    row.RowId,
                    0,
                    row.RowId,
                    (int)row.Icon,
                    name,
                    Path.Combine(OutputDirectory, "mounts", $"mount_icon_{row.Icon}_{ToSafeFileToken(name)}.png")));
            }

            LastStatus = $"マウントを {result.Count} 件見つけました。";
        }
        catch (Exception ex)
        {
            LastStatus = $"マウントの取得に失敗しました: {ex.Message}";
            Plugin.Log.Error(ex, "Failed to read mounts.");
        }

        return GroupByIcon(result, "mount", "mounts");
    }

    private IReadOnlyList<HotbarIconExportItem> ReadMinions()
    {
        var result = new List<HotbarIconExportItem>();

        try
        {
            var language = configuration.UseJapaneseNames ? ClientLanguage.Japanese : (ClientLanguage?)null;
            foreach (var row in Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Companion>(language))
            {
                if (row.RowId == 0 || row.Icon <= 0)
                {
                    continue;
                }

                var name = row.Singular.ToString();
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = $"minion_{row.RowId}";
                }

                result.Add(new HotbarIconExportItem(
                    "minions",
                    row.RowId,
                    0,
                    row.RowId,
                    (int)row.Icon,
                    name,
                    Path.Combine(OutputDirectory, "minions", $"minion_icon_{row.Icon}_{ToSafeFileToken(name)}.png")));
            }

            LastStatus = $"ミニオンを {result.Count} 件見つけました。";
        }
        catch (Exception ex)
        {
            LastStatus = $"ミニオンの取得に失敗しました: {ex.Message}";
            Plugin.Log.Error(ex, "Failed to read minions.");
        }

        return GroupByIcon(result, "minion", "minions");
    }

    private IReadOnlyList<HotbarIconExportItem> GroupByIcon(
        IReadOnlyList<HotbarIconExportItem> items,
        string prefix,
        string folder)
    {
        return items
            .GroupBy(item => item.IconId)
            .Select(group =>
            {
                var first = group.First();
                var names = group
                    .Select(item => item.ActionName)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var safeName = ToSafeFileToken(names.FirstOrDefault() ?? first.ActionName);

                return first with
                {
                    ActionName = string.Join(" / ", names),
                    OutputPath = Path.Combine(OutputDirectory, folder, $"{prefix}_icon_{first.IconId}_{safeName}.png"),
                };
            })
            .ToList();
    }

    private static void WriteNameIndexes(IReadOnlyList<HotbarIconExportItem> items)
    {
        foreach (var directoryGroup in items.GroupBy(item => Path.GetDirectoryName(item.OutputPath)))
        {
            if (string.IsNullOrWhiteSpace(directoryGroup.Key))
            {
                continue;
            }

            Directory.CreateDirectory(directoryGroup.Key);
            var lines = new List<string> { "icon_id,action_id,file_name,names" };
            foreach (var item in directoryGroup.OrderBy(item => item.IconId).ThenBy(item => item.ActionId))
            {
                lines.Add(string.Join(
                    ",",
                    item.IconId.ToString(),
                    item.ActionId.ToString(),
                    Csv(Path.GetFileName(item.OutputPath)),
                    Csv(item.ActionName)));
            }

            File.WriteAllLines(Path.Combine(directoryGroup.Key, "_names.csv"), lines, Encoding.UTF8);
        }
    }

    private static string Csv(string value)
    {
        return $"\"{value.Replace("\"", "\"\"")}\"";
    }

    private unsafe IReadOnlyList<HotbarIconExportItem> ReadMacroIconSelection()
    {
        var result = new List<HotbarIconExportItem>();

        try
        {
            var agent = AgentMacro.Instance();
            if (agent == null)
            {
                LastStatus = "マクロ選択アイコンを取得できませんでした。ゲーム内でマクロ画面を一度開いてから再試行してください。";
                return result;
            }

            var icons = agent->MacroIcons;
            var count = Math.Min(agent->MacroIconCount, icons.Length);
            for (var i = 0; i < count; i++)
            {
                var iconId = (int)icons[i];
                if (iconId <= 0)
                {
                    continue;
                }

                var page = (i / MacroIconsPerPage) + 1;
                var pageSlot = (i % MacroIconsPerPage) + 1;
                result.Add(new HotbarIconExportItem(
                    "macro_icons",
                    (uint)page,
                    (uint)pageSlot,
                    (uint)iconId,
                    iconId,
                    $"マクロアイコン {page}-{pageSlot}",
                    Path.Combine(OutputDirectory, "macro_icons", $"macro_page_{page}_slot_{pageSlot:00}_icon_{iconId}.png")));
            }

            LastStatus = $"マクロアイコン選択画面の標準アイコンを {result.Count} 件見つけました。";
        }
        catch (Exception ex)
        {
            LastStatus = $"マクロ選択アイコンの取得に失敗しました: {ex.Message}";
            Plugin.Log.Error(ex, "Failed to read macro icon selection.");
        }

        return result;
    }

    private IReadOnlyList<HotbarIconExportItem> ReadJobIcons()
    {
        var result = new List<HotbarIconExportItem>();

        try
        {
            var language = configuration.UseJapaneseNames ? ClientLanguage.Japanese : (ClientLanguage?)null;
            foreach (var row in Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>(language))
            {
                if (row.RowId == 0 || row.Abbreviation.ToString().Length == 0)
                {
                    continue;
                }

                var name = row.Name.ToString();
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = row.Abbreviation.ToString();
                }

                var iconId = (int)(62100 + row.RowId);
                var safeName = ToSafeFileToken(name);
                var abbreviation = ToSafeFileToken(row.Abbreviation.ToString());

                result.Add(new HotbarIconExportItem(
                    "job_icons",
                    row.RowId,
                    0,
                    row.RowId,
                    iconId,
                    name,
                    Path.Combine(OutputDirectory, "job_icons", $"job_{row.RowId:000}_{abbreviation}_icon_{iconId}_{safeName}.png")));
            }

            LastStatus = $"ジョブアイコンを {result.Count} 件見つけました。";
        }
        catch (Exception ex)
        {
            LastStatus = $"ジョブアイコンの取得に失敗しました: {ex.Message}";
            Plugin.Log.Error(ex, "Failed to read job icons.");
        }

        return result;
    }

    private unsafe IReadOnlyList<HotbarIconExportItem> ReadVisibleActionMenu()
    {
        var result = new List<HotbarIconExportItem>();

        try
        {
            var addon = Plugin.GameGui.GetAddonByName<AddonActionMenu>("ActionMenu");
            if (addon == null || !addon->IsReady)
            {
                LastStatus = "アクションリスト画面が開いていません。FF14側でACTION LISTを開き、カテゴリを選んでから再実行してください。";
                return result;
            }

            var categoryFolder = GetActionMenuCategoryFolder(addon);
            var jobFolder = GetCurrentJobFolder();
            var isJobSpecific = categoryFolder is "actions" or "role";
            var categoryPath = isJobSpecific
                ? Path.Combine("action_menu", jobFolder, categoryFolder)
                : Path.Combine("action_menu", "common", categoryFolder);
            var filePrefix = isJobSpecific ? $"{jobFolder}_{categoryFolder}" : $"common_{categoryFolder}";
            var actionCount = categoryFolder == "actions"
                ? addon->Actions.Length
                : addon->ActionList != null
                    ? Math.Clamp(addon->ActionList->GetItemCount(), 0, addon->Actions.Length)
                    : addon->Actions.Length;
            var index = 1;
            foreach (var action in addon->Actions[..actionCount])
            {
                if (action.IconId == 0 || action.ActionId == 0)
                {
                    continue;
                }

                var name = action.ActionText.ToString();
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = GetActionMenuFallbackName(action);
                }

                var safeName = ToSafeFileToken(name);
                result.Add(new HotbarIconExportItem(
                    categoryPath.Replace('\\', '/'),
                    (uint)index,
                    0,
                    action.ActionId,
                    (int)action.IconId,
                    name,
                    Path.Combine(OutputDirectory, categoryPath, $"{filePrefix}_{index:000}_action_{action.ActionId}_icon_{action.IconId}_{safeName}.png")));
                index++;
            }

            var statusFolder = isJobSpecific ? $"{jobFolder}/{categoryFolder}" : $"common/{categoryFolder}";
            LastStatus = $"表示中のアクションリスト({statusFolder})から {result.Count} 件見つけました。";
        }
        catch (Exception ex)
        {
            LastStatus = $"表示中アクションリストの取得に失敗しました: {ex.Message}";
            Plugin.Log.Error(ex, "Failed to read visible ActionMenu.");
        }

        return result;
    }

    private static string GetCurrentJobFolder()
    {
        if (Plugin.PlayerState.IsLoaded && Plugin.PlayerState.ClassJob.IsValid)
        {
            var name = Plugin.PlayerState.ClassJob.Value.Name.ToString();
            if (!string.IsNullOrWhiteSpace(name))
            {
                return ToSafeFileToken(name);
            }

            var abbreviation = Plugin.PlayerState.ClassJob.Value.Abbreviation.ToString();
            if (!string.IsNullOrWhiteSpace(abbreviation))
            {
                return ToSafeFileToken(abbreviation);
            }
        }

        return "unknown_job";
    }

    private static unsafe string GetActionMenuCategoryFolder(AddonActionMenu* addon)
    {
        if (IsSelected(addon->ActionsRadioButton))
        {
            return "actions";
        }

        if (IsSelected(addon->RoleRadioButton))
        {
            return "role";
        }

        if (IsSelected(addon->GeneralRadioButton))
        {
            return "general";
        }

        if (IsSelected(addon->MainCommandsRadioButton))
        {
            return "main_commands";
        }

        if (IsSelected(addon->OrdersRadioButton))
        {
            return "orders";
        }

        if (IsSelected(addon->ExtrasRadioButton))
        {
            return "extra";
        }

        if (IsSelected(addon->PerformanceRadioButton))
        {
            return "perform";
        }

        if (IsSelected(addon->DutiesRadioButton))
        {
            return "contents";
        }

        if (IsSelected(addon->GathererRoleRadioButton))
        {
            return "gatherer_role";
        }

        if (IsSelected(addon->TraitsRadioButton))
        {
            return "traits";
        }

        return "current";
    }

    private static unsafe bool IsSelected(AtkComponentRadioButton* button)
    {
        return button != null && button->IsSelected;
    }

    private string GetActionMenuFallbackName(ActionInfo action)
    {
        var language = configuration.UseJapaneseNames ? ClientLanguage.Japanese : (ClientLanguage?)null;
        if (Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>(language).TryGetRow(action.ActionId, out var actionRow))
        {
            var name = actionRow.Name.ToString();
            if (!string.IsNullOrWhiteSpace(name))
            {
                return name;
            }
        }

        if (Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.GeneralAction>(language).TryGetRow(action.ActionId, out var generalRow))
        {
            var name = generalRow.Name.ToString();
            if (!string.IsNullOrWhiteSpace(name))
            {
                return name;
            }
        }

        return $"action_{action.ActionId}";
    }

    private static uint GetRowId(object row)
    {
        return Convert.ToUInt32(GetPropertyValue(row, "RowId") ?? 0);
    }

    private static int GetIconId(object row)
    {
        var value = GetPropertyValue(row, "Icon") ?? GetPropertyValue(row, "IconId");
        return value == null ? 0 : Convert.ToInt32(value);
    }

    private static string GetBestName(object row)
    {
        foreach (var propertyName in new[] { "Name", "Singular", "Text", "Description" })
        {
            var value = GetPropertyValue(row, propertyName)?.ToString();
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return $"row_{GetRowId(row)}";
    }

    private static object? GetPropertyValue(object instance, string propertyName)
    {
        return instance.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)?.GetValue(instance);
    }

    private static string ToSafeFileToken(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(c);
            }
            else if (builder.Length == 0 || builder[^1] != '_')
            {
                builder.Append('_');
            }
        }

        var token = builder.ToString().Trim('_');
        if (token.Length == 0)
        {
            return "unnamed";
        }

        return token.Length > 48 ? token[..48] : token;
    }
}
