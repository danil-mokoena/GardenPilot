using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using GardenPilot.Core;
using System.Globalization;
using System.Numerics;
using System.Text;
using NativeObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace GardenPilot;

// What GardenPilot reads from the client, shown raw so the first in-game test can confirm (or correct) every
// assumption: which object is which bed, what each bed's data looks like, which objects are flowerpots, and what
// the bed menus say. Nothing here acts in the game, and the report holds no character or account data.
internal sealed unsafe partial class GardenGame
{
    public string? LastMenuHeader { get; private set; }
    public IReadOnlyList<string> LastMenuOptions { get; private set; } = [];
    public DateTime? LastMenuAt { get; private set; }
    public int MenuTextCount => menuTexts.Count;

    public string Report()
    {
        var s = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;
        s.AppendLine($"GardenPilot {typeof(Plugin).Assembly.GetName().Version} · diagnostics · {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC");
        s.AppendLine($"Client language: {Services.Client.ClientLanguage} · territory {Services.Client.TerritoryType} · blocked: {Blocked ?? "no"}");
        var housing = HousingManager.Instance();
        if (housing == null) { s.AppendLine("HousingManager: null"); return s.ToString(); }
        s.AppendLine($"Outdoor: {housing->OutdoorTerritory != null} · indoor: {housing->IndoorTerritory != null} · ward {housing->GetCurrentWard()} · plot {housing->GetCurrentPlot()} · room {housing->GetCurrentRoom()}");
        var agent = AgentHousingPlant.Instance();
        s.AppendLine($"Menu texts loaded: {menuTexts.Count} ({string.Join(", ", menuTexts.Select(p => p.Key + "=" + p.Value))})");
        s.AppendLine($"AgentHousingPlant: {(agent == null ? "null" : "PlotType " + agent->PlotType)} · learned beds: {learnedBed.Count}");
        var player = Services.Objects.LocalPlayer?.Position ?? Vector3.Zero;

        s.AppendLine();
        s.AppendLine($"Recognised: {patches.Count} (patches and pots)");
        foreach (var p in patches)
        {
            s.AppendLine($"- {p.View.Key} · {p.View.Shape} · furniture #{p.FurnitureIndex} · patch number {p.View.PatchNumber} · {p.View.Distance.ToString("0.0", inv)} y · in reach {InReach(p.View.Key)}");
            foreach (var b in p.Beds.OrderBy(b => b.GimmickId >> 24))
            {
                var learned = learnedBed.TryGetValue(b.ObjectId, out var l) ? (l + 1).ToString(inv) : "-";
                s.AppendLine($"    object {b.ObjectId:X} · gimmick {b.GimmickId:X8} (bed byte {b.GimmickId >> 24}, patch byte {(b.GimmickId >> 16) & 0xFF}) · learned bed {learned} · {Vector3.Distance(player, b.Position).ToString("0.0", inv)} y");
            }
            foreach (var line in RawValues(housing, p)) s.AppendLine("    " + line);
            foreach (var slot in p.View.Slots)
                s.AppendLine($"    slot {slot.Bed + 1}: row {slot.GardeningRow} ({slot.Crop ?? (slot.Empty ? "empty" : "unknown")}) stage {slot.Stage}{(slot.Wilted ? " wilted" : "")}");
        }

        // Everything nearby that could be a bed or a pot, recognised or not, to catch wrong ids.
        s.AppendLine();
        s.AppendLine("Nearby event and housing objects (30 y):");
        foreach (var o in Services.Objects.Where(o => o.Address != 0 && Vector3.Distance(player, o.Position) <= 30
                     && o.ObjectKind is Dalamud.Game.ClientState.Objects.Enums.ObjectKind.EventObj or Dalamud.Game.ClientState.Objects.Enums.ObjectKind.HousingEventObject)
                 .OrderBy(o => Vector3.Distance(player, o.Position)).Take(60))
        {
            var native = (NativeObject*)o.Address;
            var extra = "";
            if (o.ObjectKind == Dalamud.Game.ClientState.Objects.Enums.ObjectKind.HousingEventObject)
            {
                var index = ((HousingObject*)o.Address)->HousingFurnitureIndex;
                extra = $" · furniture #{index}{FirstValues(housing, index)}";
            }
            s.AppendLine($"  {o.ObjectKind} base {o.BaseId} · gimmick {native->GimmickId:X8} · {Vector3.Distance(player, o.Position).ToString("0.0", inv)} y{extra}");
        }

        s.AppendLine();
        s.AppendLine($"Last menu ({LastMenuAt?.ToString("HH:mm:ss", inv) ?? "none yet"}): title \"{LastMenuHeader}\"");
        foreach (var option in LastMenuOptions) s.AppendLine("  " + option);
        return s.ToString();
    }

    private static HousingObjectManager* Manager(HousingManager* housing, bool indoor) =>
        indoor ? (housing->IndoorTerritory == null ? null : &housing->IndoorTerritory->FurnitureManager.ObjectManager)
               : (housing->OutdoorTerritory == null ? null : &housing->OutdoorTerritory->FurnitureManager.ObjectManager);

    private static List<string> RawValues(HousingManager* housing, PatchFound p)
    {
        var manager = Manager(housing, p.Indoor);
        if (manager == null || !manager->DataMap.TryGetValuePointer((ushort)p.FurnitureIndex, out var data) || data == null)
            return ["raw: no data entry"];
        var lines = new List<string>();
        var values = data->ValueSets;
        for (var i = 0; i < values.Length; i++)
            lines.Add($"raw {i + 1}: {values[i].Value1} {values[i].Value2} {values[i].Value3} {values[i].Value4} {values[i].Value5}");
        return lines;
    }

    private static string FirstValues(HousingManager* housing, short index)
    {
        foreach (var indoor in new[] { true, false })
        {
            var manager = Manager(housing, indoor);
            if (manager == null || !manager->DataMap.TryGetValuePointer((ushort)index, out var data) || data == null) continue;
            var v = data->ValueSets[0];
            return $" · data {v.Value1} {v.Value2} {v.Value3} {v.Value4} {v.Value5}";
        }
        return "";
    }
}
