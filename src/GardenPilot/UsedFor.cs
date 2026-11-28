using GardenPilot.Core;
using Lumina.Excel.Sheets;

namespace GardenPilot;

internal sealed record CraftUse(uint ItemId, string Name, uint Icon, string Job, int Level);

// What each crop (or its seed) is used for, read from the client's own recipes: minions, furniture, food...
// Built once, lazily, in the client's language.
internal static class UsedFor
{
    private static Dictionary<string, List<CraftUse>>? uses;

    public static IReadOnlyList<CraftUse> Of(string crop)
    {
        uses ??= Build();
        return uses.GetValueOrDefault(crop) ?? [];
    }

    private static Dictionary<string, List<CraftUse>> Build()
    {
        var result = new Dictionary<string, List<CraftUse>>(StringComparer.Ordinal);
        var gardening = Services.Data.GetExcelSheet<GardeningSeed>();
        var byItem = new Dictionary<uint, string>();
        foreach (var seed in CrossData.Seeds.Values)
        {
            if (seed.SeedItemId != 0) byItem[seed.SeedItemId] = seed.Name;
            var produce = seed.GardeningRow == 0 ? 0 : gardening.GetRowOrDefault((uint)seed.GardeningRow)?.Item.RowId ?? 0;
            if (produce > 10) byItem[produce] = seed.Name; // rows 1-10 are shards (elemental seeds), not crops
        }
        foreach (var recipe in Services.Data.GetExcelSheet<Recipe>())
        {
            var output = recipe.ItemResult.ValueNullable;
            if (output == null || output.Value.RowId == 0) continue;
            foreach (var ingredient in recipe.Ingredient)
            {
                if (!byItem.TryGetValue(ingredient.RowId, out var crop)) continue;
                var list = result.TryGetValue(crop, out var l) ? l : result[crop] = [];
                if (list.Any(u => u.ItemId == output.Value.RowId)) continue;
                list.Add(new(output.Value.RowId, output.Value.Name.ExtractText(), output.Value.Icon,
                    recipe.CraftType.ValueNullable?.Name.ExtractText() ?? "", recipe.RecipeLevelTable.ValueNullable?.ClassJobLevel ?? 0));
            }
        }
        foreach (var list in result.Values) list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCulture));
        return result;
    }
}
