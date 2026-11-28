using FFXIVClientStructs.FFXIV.Client.Game;
using GardenPilot.Core;
using Lumina.Excel.Sheets;

namespace GardenPilot;

// Icon is the seed item's; CropIcon is the harvested produce's (what the bed grows), both from the client.
internal sealed record SeedInfo(string Key, uint ItemId, string Name, uint Icon, uint CropIcon);

// Resolves the planner's crop names to the client's own items (localized name, icons) and counts them
// in the inventory. The seed item id and GardeningSeed row of each crop are bundled (checked against the client).
internal sealed class SeedCatalog
{
    private readonly Dictionary<string, SeedInfo> seeds = new(StringComparer.Ordinal);
    public bool Ready { get; private set; }

    public void EnsureBuilt()
    {
        if (Ready) return;
        var items = Services.Data.GetExcelSheet<Item>();
        var gardening = Services.Data.GetExcelSheet<GardeningSeed>();
        foreach (var data in CrossData.Seeds.Values)
        {
            var item = data.SeedItemId == 0 ? null : items.GetRowOrDefault(data.SeedItemId);
            var crop = data.GardeningRow == 0 ? null : gardening.GetRowOrDefault((uint)data.GardeningRow)?.Item.ValueNullable;
            var name = item?.Name.ExtractText();
            seeds[data.Name] = new(data.Name, data.SeedItemId, string.IsNullOrEmpty(name) ? data.Name : name, item?.Icon ?? 0, crop?.Icon ?? item?.Icon ?? 0);
        }
        Ready = true;
    }

    public SeedInfo Get(string key) => seeds.GetValueOrDefault(key) ?? new(key, 0, key, 0, 0);
    public string Name(string key) => Get(key).Name;
    public string ItemName(uint itemId) => Services.Data.GetExcelSheet<Item>().GetRowOrDefault(itemId)?.Name.ExtractText() ?? itemId.ToString();
    public uint ItemIcon(uint itemId) => Services.Data.GetExcelSheet<Item>().GetRowOrDefault(itemId)?.Icon ?? 0;
    public int MissingCount => CrossData.AllSeeds(CrossData.Rules).Count(s => Get(s).ItemId == 0);

    public static unsafe int InventoryCount(uint itemId)
    {
        if (itemId == 0) return 0;
        var inventory = InventoryManager.Instance();
        return inventory == null ? 0 : inventory->GetInventoryItemCount(itemId, false, false, false) + inventory->GetInventoryItemCount(itemId, true, false, false);
    }
}
