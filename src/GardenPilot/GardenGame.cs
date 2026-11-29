using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Memory;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GardenPilot.Core;
using Lumina.Excel;
using System.Numerics;
using System.Text.RegularExpressions;
using NativeObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace GardenPilot;

// The client side of the garden: finds outdoor patches next to the player, reads each bed from the client's
// housing memory, and drives the bed menus exactly like a player would (one option at a time).
// Game facts verified against the client's own data: bed objects 2003755/2003756/2003757 (round/oblong/deluxe),
// the garden patch furniture 131128, menu texts from "custom/001/CmnDefHousingGardeningPlant_00151".
internal sealed unsafe partial class GardenGame : IGardenGame
{
    private const uint PatchFurnitureBaseId = 131128;
    private static readonly Dictionary<uint, PatchShape> BedObjects = new() { [2003755] = PatchShape.Round, [2003756] = PatchShape.Oblong, [2003757] = PatchShape.Deluxe };
    private const float BedToPatchRadius = 5f, ReachDistance = 4.5f;

    private sealed record BedObject(ulong ObjectId, uint GimmickId, Vector3 Position);
    private sealed record PatchFound(PatchView View, short FurnitureIndex, List<BedObject> Beds, bool Indoor = false);

    private readonly Dictionary<string, MenuKind> menuTexts = new(StringComparer.Ordinal);
    private List<PatchFound> patches = [];
    // Which game object answers as which bed, learned from each menu's title ("Nth Bed").
    private readonly Dictionary<ulong, int> learnedBed = [];
    private readonly Dictionary<string, int> learnedPatch = []; // patch key -> "Nth Patch" read from a menu title
    private (string Patch, ulong Object, int Bed)? lastInteraction;

    public GardenGame() => LoadMenuTexts();

    public DateTime Now => DateTime.UtcNow;
    public IReadOnlyList<PatchView> Patches => patches.Select(p => p.View).ToList();

    // Where each bed stands in the world, numbered like the menus (learned from a title when one was read).
    public sealed record BedPin(string PatchKey, int Bed, ulong ObjectId, Vector3 Position, bool Pot);
    public IReadOnlyList<BedPin> Pins => patches.SelectMany(p => p.Beds.Select(b => new BedPin(p.View.Key,
        p.Indoor ? 0 : learnedBed.TryGetValue(b.ObjectId, out var known) ? known : (int)(b.GimmickId >> 24), b.ObjectId, b.Position, p.Indoor))).ToList();
    public uint Territory => Services.Client.TerritoryType;

    // ---- safety ----

    public string? Blocked
    {
        get
        {
            var c = Services.Conditions;
            if (!Services.Client.IsLoggedIn || Services.Objects.LocalPlayer == null) return L.T("personagem indisponível");
            if (c[ConditionFlag.BetweenAreas] || c[ConditionFlag.BetweenAreas51]) return L.T("carregando a área");
            if (c[ConditionFlag.InCombat]) return L.T("em combate");
            if (c[ConditionFlag.Mounted]) return L.T("montado");
            if (c[ConditionFlag.Crafting] || c[ConditionFlag.Gathering] || c[ConditionFlag.Fishing]) return L.T("ocupado com outra atividade");
            if (c[ConditionFlag.WatchingCutscene] || c[ConditionFlag.OccupiedInCutSceneEvent]) return L.T("assistindo a uma cena");
            var housing = HousingManager.Instance();
            if (housing == null || (housing->OutdoorTerritory == null && housing->IndoorTerritory == null)) return L.T("fora do terreno de uma casa");
            return null;
        }
    }

    // ---- reading the garden ----

    public void Refresh()
    {
        patches = [];
        var housing = HousingManager.Instance();
        var player = Services.Objects.LocalPlayer;
        if (housing == null || player == null) return;
        if (housing->IndoorTerritory != null) RefreshPots(housing, player.Position);
        if (housing->OutdoorTerritory == null) { patches.Sort((a, b) => a.View.Distance.CompareTo(b.View.Distance)); return; }
        var outdoor = housing->OutdoorTerritory;
        var furniture = new List<(short Index, Vector3 Position)>();
        foreach (var pointer in outdoor->FurnitureManager.ObjectManager.ObjectArray.Objects)
        {
            var obj = pointer.Value;
            if (obj == null || obj->ObjectKind != FFXIVClientStructs.FFXIV.Client.Game.Object.ObjectKind.HousingEventObject || obj->BaseId != PatchFurnitureBaseId) continue;
            furniture.Add((((HousingObject*)obj)->HousingFurnitureIndex, obj->Position));
        }
        var beds = new List<(PatchShape Shape, BedObject Bed)>();
        foreach (var o in Services.Objects)
        {
            if (o.Address == 0 || o.ObjectKind != Dalamud.Game.ClientState.Objects.Enums.ObjectKind.EventObj || !BedObjects.TryGetValue(o.BaseId, out var shape)) continue;
            beds.Add((shape, new(o.GameObjectId, ((NativeObject*)o.Address)->GimmickId, o.Position)));
        }
        var house = HouseKey(housing);
        var found = new List<(short Index, Vector3 Center, PatchShape Shape, int Ordinal, List<BedObject> Beds)>();
        foreach (var group in beds.GroupBy(b => furniture.Count == 0 ? (short)-1 : furniture.MinBy(f => Vector3.Distance(f.Position, b.Bed.Position)).Index))
        {
            if (group.Key < 0) continue;
            var center = furniture.First(f => f.Index == group.Key).Position;
            var members = group.Where(b => Vector3.Distance(center, b.Bed.Position) <= BedToPatchRadius).ToList();
            if (members.Count == 0 || members.Select(m => m.Shape).Distinct().Count() != 1) continue;
            var shapeOf = members[0].Shape;
            if (members.Count != (int)shapeOf) continue; // a partly loaded patch is not guessed
            found.Add((group.Key, center, shapeOf, (int)((members[0].Bed.GimmickId >> 16) & 0xFF), members.Select(m => m.Bed).ToList()));
        }
        // The key is the placed furniture's index: unique per house and stable while the patch stays put.
        // The gimmick byte is only trusted as the game's patch number when every patch has a different one
        // (two patches both reporting 0 were seen in game); otherwise the menu-title check is skipped.
        var ordinalsUnique = found.Select(f => f.Ordinal).Distinct().Count() == found.Count;
        var number = 0;
        foreach (var patch in found.OrderBy(f => f.Index))
        {
            number++;
            var slots = ReadSlots(outdoor, patch.Index, (int)patch.Shape);
            var key = $"{house}|f{patch.Index}";
            var patchNumber = learnedPatch.TryGetValue(key, out var learned) ? learned : ordinalsUnique ? patch.Ordinal + 1 : 0;
            var view = new PatchView(key, L.T("Jardim {0}", number), patch.Shape, patch.Center.X, patch.Center.Y, patch.Center.Z,
                slots, Vector3.Distance(player.Position, patch.Center), patchNumber);
            patches.Add(new(view, patch.Index, patch.Beds));
        }
        patches.Sort((a, b) => a.View.Distance.CompareTo(b.View.Distance));
    }

    // Flowerpots inside a house, apartment or room: one plant each, read from the indoor furniture data.
    private void RefreshPots(HousingManager* housing, Vector3 player)
    {
        var indoor = housing->IndoorTerritory;
        var house = $"{Services.Client.TerritoryType}|in|{housing->GetCurrentIndoorHouseId().Id}|{housing->GetCurrentRoom()}";
        var found = new List<(short Index, ulong Id, Vector3 Position)>();
        foreach (var o in Services.Objects)
        {
            if (o.Address == 0 || o.ObjectKind != Dalamud.Game.ClientState.Objects.Enums.ObjectKind.HousingEventObject || !Flowers.PotFurniture.Contains(o.BaseId)) continue;
            found.Add((((HousingObject*)o.Address)->HousingFurnitureIndex, o.GameObjectId, o.Position));
        }
        var number = 0;
        foreach (var pot in found.OrderBy(p => p.Index))
        {
            number++;
            var slots = ReadPot(indoor, pot.Index);
            var view = new PatchView($"{house}|pot{pot.Index}", L.T("Vaso {0}", number), PatchShape.Flowerpot, pot.Position.X, pot.Position.Y, pot.Position.Z,
                slots, Vector3.Distance(player, pot.Position), 0);
            patches.Add(new(view, pot.Index, [new(pot.Id, 0, pot.Position)], Indoor: true));
        }
    }

    // A pot's entry: seed row, then a byte with the growth stage (low 4 bits) and pigments (high 4 bits),
    // and a wilted flag two bytes later.
    private static List<BedSlot> ReadPot(IndoorTerritory* indoor, short furnitureIndex)
    {
        if (!indoor->FurnitureManager.ObjectManager.DataMap.TryGetValuePointer((ushort)furnitureIndex, out var data) || data == null) return [new(0, 0, 0)];
        var value = data->ValueSets[0];
        return [new(0, value.Value1, value.Value2 & 0xF, value.Value4 != 0)];
    }

    private static string HouseKey(HousingManager* housing)
    {
        var id = housing->GetCurrentHouseId();
        return $"{Services.Client.TerritoryType}|{housing->GetCurrentWard()}|{housing->GetCurrentPlot()}|{id.Id}";
    }

    private static List<BedSlot> ReadSlots(OutdoorTerritory* outdoor, short furnitureIndex, int beds)
    {
        var slots = new List<BedSlot>();
        if (!outdoor->FurnitureManager.ObjectManager.DataMap.TryGetValuePointer((ushort)furnitureIndex, out var data) || data == null) return slots;
        var values = data->ValueSets;
        for (var i = 0; i < beds && i < values.Length; i++) slots.Add(new(i, values[i].Value1, values[i].Value2));
        return slots;
    }

    public IReadOnlyList<BedSlot>? Read(string patchKey)
    {
        var housing = HousingManager.Instance();
        var found = patches.FirstOrDefault(p => p.View.Key == patchKey);
        if (found == null || housing == null) return null;
        if (found.Indoor) return housing->IndoorTerritory == null ? null : ReadPot(housing->IndoorTerritory, found.FurnitureIndex);
        if (housing->OutdoorTerritory == null) return null;
        return ReadSlots(housing->OutdoorTerritory, found.FurnitureIndex, (int)found.View.Shape);
    }

    public bool InReach(string patchKey)
    {
        var player = Services.Objects.LocalPlayer;
        var found = patches.FirstOrDefault(p => p.View.Key == patchKey);
        return player != null && found != null && Vector3.Distance(player.Position, new(found.View.X, found.View.Y, found.View.Z)) <= ReachDistance;
    }

    // ---- acting ----

    public bool Interact(string patchKey, int bed)
    {
        var found = patches.FirstOrDefault(p => p.View.Key == patchKey);
        if (found == null) return false;
        // Learned mapping first; otherwise the bed number carried in the object's gimmick id.
        var target = found.Beds.FirstOrDefault(b => learnedBed.TryGetValue(b.ObjectId, out var known) && known == bed)
            ?? found.Beds.FirstOrDefault(b => !learnedBed.ContainsKey(b.ObjectId) && (int)(b.GimmickId >> 24) == bed);
        if (target == null) return false;
        var obj = Services.Objects.FirstOrDefault(o => o.GameObjectId == target.ObjectId);
        var system = TargetSystem.Instance();
        if (obj == null || system == null) return false;
        Services.Targets.Target = obj;
        system->InteractWithObject((NativeObject*)obj.Address, false);
        lastInteraction = (patchKey, target.ObjectId, bed);
        return true;
    }

    private static AtkUnitBase* Addon(string name)
    {
        var addon = (AtkUnitBase*)Services.GameGui.GetAddonByName(name).Address;
        return addon != null && addon->IsVisible && addon->IsReady ? addon : null;
    }

    public bool MenuOpen => Addon("SelectString") != null && MenuOptions.Any(o => o != MenuKind.Unknown);

    public IReadOnlyList<MenuKind> MenuOptions
    {
        get
        {
            var addon = (AddonSelectString*)Addon("SelectString");
            if (addon == null) return [];
            var menu = addon->PopupMenu.PopupMenu;
            var list = new List<MenuKind>();
            var texts = new List<string>();
            for (var i = 0; i < menu.EntryCount && i < 16; i++)
            {
                var text = MemoryHelper.ReadSeStringNullTerminated((nint)menu.EntryNames[i].Value).TextValue.Trim();
                list.Add(menuTexts.GetValueOrDefault(text, MenuKind.Unknown));
                texts.Add(text);
            }
            LastMenuOptions = texts.Zip(list).Select(p => $"{p.First} → {p.Second}").ToList();
            LastMenuAt = DateTime.Now;
            return list;
        }
    }

    public IReadOnlyList<int> MenuHeaderNumbers
    {
        get
        {
            var addon = Addon("SelectString");
            if (addon == null) return [];
            foreach (var value in addon->AtkValuesSpan)
            {
                if (value.Type is not (AtkValueType.String or AtkValueType.ManagedString or AtkValueType.ConstString)) continue;
                var text = MemoryHelper.ReadSeStringNullTerminated((nint)value.String.Value).TextValue;
                if (text.Length > 0) LastMenuHeader = text;
                var numbers = Digits().Matches(text).Select(m => int.Parse(m.Value)).Where(n => n is > 0 and <= 8).ToList();
                if (numbers.Count == 2) { Learn(numbers); return numbers; }
            }
            return [];
        }
    }

    // The title names the bed and the patch; the patch number is known, so the other number is the bed.
    private void Learn(List<int> numbers)
    {
        if (lastInteraction is not { } last) return;
        var patch = patches.FirstOrDefault(p => p.View.Key == last.Patch)?.View.PatchNumber ?? 0;
        if (patch <= 0)
        {
            // Patch number not known yet: when the title names the bed we asked for, the other number is this
            // patch's. Kept only if no other patch of the house already claimed it.
            var expected = last.Bed + 1;
            if (!numbers.Contains(expected)) return;
            var other = numbers[0] == expected ? numbers[1] : numbers[0];
            if (!learnedPatch.Any(p => p.Key != last.Patch && p.Value == other)) learnedPatch[last.Patch] = other;
            return;
        }
        var bed = numbers[0] == patch ? numbers[1] : numbers[1] == patch ? numbers[0] : 0;
        if (bed > 0) learnedBed[last.Object] = bed - 1;
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    public void Choose(int index)
    {
        var addon = Addon("SelectString");
        if (addon != null) addon->FireCallbackInt(index);
    }

    public bool TalkOpen => Addon("Talk") != null;

    public void AdvanceTalk()
    {
        var talk = Addon("Talk");
        var stage = AtkStage.Instance();
        if (talk == null || stage == null) return;
        var evt = new AtkEvent
        {
            Target = &stage->AtkEventTarget, Listener = (AtkEventListener*)talk,
            State = new AtkEventState { StateFlags = AtkEventStateFlags.Pooled | AtkEventStateFlags.Unk3 },
        };
        var data = new AtkEventData();
        talk->ReceiveEvent(AtkEventType.MouseDown, 0, &evt, &data);
        talk->ReceiveEvent(AtkEventType.MouseClick, 0, &evt, &data);
        talk->ReceiveEvent(AtkEventType.MouseUp, 0, &evt, &data);
    }

    public bool YesNoOpen => Addon("SelectYesno") != null;

    public void AnswerYesNo(bool yes)
    {
        var addon = Addon("SelectYesno");
        if (addon != null) addon->FireCallbackInt(yes ? 0 : 1);
    }

    public bool PlantWindowOpen => Addon("HousingGardening") != null;

    // Same as picking the soil and the seed in the planting window, then pressing Plant.
    public string? FillPlantWindow(uint seedItem, uint soilItem)
    {
        var agent = AgentHousingPlant.Instance();
        if (agent == null) return L.T("Janela de plantio indisponível.");
        var seed = FindSlot(seedItem);
        var soil = soilItem == 0 ? null : FindSlot(soilItem);
        if (seed == null) return L.T("Semente não encontrada na bolsa.");
        if (soilItem != 0 && soil == null) return L.T("Terra não encontrada na bolsa.");
        var selected = agent->SelectedItems;
        if (soil is { } s) { selected[0].InventoryType = s.Type; selected[0].InventorySlot = s.Slot; selected[0].ItemId = soilItem; }
        selected[1].InventoryType = seed.Value.Type; selected[1].InventorySlot = seed.Value.Slot; selected[1].ItemId = seedItem;
        agent->ConfirmSeedAndSoilSelection();
        return null;
    }

    public void ClosePlantWindow()
    {
        var addon = Addon("HousingGardening");
        if (addon != null) addon->Close(true);
    }

    // After "Fertilize Crop" the game waits for a fertilizer (the planting agent switches to its fertilize mode).
    public bool FertilizeMode { get { var agent = AgentHousingPlant.Instance(); return agent != null && agent->PlotType == 15; } }

    // Same as using the fertilizer from its own item menu ("Fertilize").
    public string? UseFertilizer(uint itemId)
    {
        var slot = FindSlot(itemId);
        var context = AgentInventoryContext.Instance();
        if (slot == null) return L.T("Fish Meal não encontrado na bolsa.");
        if (context == null) return L.T("Menu de itens indisponível.");
        context->UseItem(itemId, slot.Value.Type, slot.Value.Slot, 0);
        return null;
    }

    private static readonly InventoryType[] Bags = [InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4];

    private static (InventoryType Type, ushort Slot)? FindSlot(uint itemId)
    {
        var inventory = InventoryManager.Instance();
        if (inventory == null) return null;
        foreach (var bag in Bags)
        {
            var container = inventory->GetInventoryContainer(bag);
            if (container == null) continue;
            for (var i = 0; i < container->Size; i++)
            {
                var item = container->GetInventorySlot(i);
                if (item != null && item->ItemId == itemId && item->Quantity > 0) return (bag, (ushort)i);
            }
        }
        return null;
    }

    public int ItemCount(uint itemId) => SeedCatalog.InventoryCount(itemId);

    // ---- menu texts, in the client's language ----

    private void LoadMenuTexts()
    {
        try
        {
            var sheet = Services.Data.Excel.GetSheet<RawRow>(null, "custom/001/CmnDefHousingGardeningPlant_00151");
            foreach (var row in sheet)
            {
                var key = row.ReadStringColumn(0).ExtractText();
                var text = row.ReadStringColumn(1).ExtractText().Trim();
                var kind = key switch
                {
                    _ when key.EndsWith("_END_EVENT", StringComparison.Ordinal) => MenuKind.Quit,
                    _ when key.EndsWith("_SET_SEED", StringComparison.Ordinal) => MenuKind.PlantSeeds,
                    _ when key.EndsWith("_SET_FERTILIZER", StringComparison.Ordinal) => MenuKind.Fertilize,
                    _ when key.EndsWith("_CARE", StringComparison.Ordinal) => MenuKind.Tend,
                    _ when key.EndsWith("_DISPOSE", StringComparison.Ordinal) => MenuKind.Remove,
                    _ when key.EndsWith("_HARVEST", StringComparison.Ordinal) => MenuKind.Harvest,
                    _ => MenuKind.Unknown,
                };
                if (kind != MenuKind.Unknown && text.Length > 0) menuTexts[text] = kind;
            }
        }
        catch (Exception ex) { Services.Log.Warning("GardenPilot: gardening menu texts unavailable: " + ex.Message); }
    }

    public bool MenuTextsReady => menuTexts.Count >= 5;
}
