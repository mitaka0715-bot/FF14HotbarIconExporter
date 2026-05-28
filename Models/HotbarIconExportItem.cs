namespace FF14HotbarIconExporter.Models;

internal sealed record HotbarIconExportItem(
    string Source,
    uint HotbarNo,
    uint SlotNo,
    uint ActionId,
    int IconId,
    string ActionName,
    string OutputPath);
