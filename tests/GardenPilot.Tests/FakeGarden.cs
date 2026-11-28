using GardenPilot.Core;

// A small simulated garden patch that behaves like the game's bed menus, for runner tests.
internal sealed class FakeGarden : IGardenGame
{
    public DateTime Now { get; set; } = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
    public string? Blocked { get; set; }
    public bool Reach { get; set; } = true;
    public readonly Dictionary<int, (string? Crop, int Stage)> Beds = [];
    public readonly Dictionary<uint, int> Bag = [];
    public readonly List<string> Actions = [];
    public int? WrongHeaderBed { get; set; }
    private int? openBed;
    private string mode = "";                  // "", "menu", "harvest?", "plant", "plant?", "talk"
    private MenuKind[] options = [];
    private (uint Seed, uint Soil) pendingPlant;

    public bool InReach(string patchKey) => Reach;

    public bool Interact(string patchKey, int bed)
    {
        openBed = bed;
        var (crop, stage) = Beds.GetValueOrDefault(bed);
        options = crop == null ? [MenuKind.PlantSeeds, MenuKind.Quit]
            : stage >= 4 ? [MenuKind.Harvest, MenuKind.Remove, MenuKind.Quit]
            : [MenuKind.Fertilize, MenuKind.Tend, MenuKind.Remove, MenuKind.Quit];
        mode = "talk";
        Actions.Add($"open {bed + 1}");
        return true;
    }

    public bool MenuOpen => mode == "menu";
    public IReadOnlyList<MenuKind> MenuOptions => options;
    public IReadOnlyList<int> MenuHeaderNumbers => openBed == null ? [] : [(WrongHeaderBed ?? openBed.Value + 1), 1];
    public bool TalkOpen => mode == "talk";
    public void AdvanceTalk() { if (mode == "talk") mode = "menu"; }

    public void Choose(int index)
    {
        var kind = options[index];
        Actions.Add($"{kind} {openBed + 1}");
        mode = kind switch { MenuKind.Harvest => "harvest?", MenuKind.PlantSeeds => "plant", MenuKind.Fertilize => "fert", _ => "" };
        if (kind == MenuKind.Tend) mode = "";
    }

    public bool YesNoOpen => mode is "harvest?" or "plant?";

    public void AnswerYesNo(bool yes)
    {
        if (yes && mode == "harvest?") Beds[openBed!.Value] = (null, 0);
        if (yes && mode == "plant?")
        {
            var seed = CrossData.Seeds.Values.First(s => s.SeedItemId == pendingPlant.Seed);
            Beds[openBed!.Value] = (seed.Name, 1);
            Bag[pendingPlant.Seed]--;
            Actions.Add($"planted {seed.Name} {openBed + 1}");
        }
        mode = "";
    }

    public bool PlantWindowOpen => mode == "plant";

    public string? FillPlantWindow(uint seedItem, uint soilItem)
    {
        if (Bag.GetValueOrDefault(seedItem) <= 0) return "no seed";
        pendingPlant = (seedItem, soilItem);
        mode = "plant?";
        return null;
    }

    public void ClosePlantWindow() => mode = "";
    public bool FertilizeMode => mode == "fert";
    public string? UseFertilizer(uint itemId)
    {
        if (Bag.GetValueOrDefault(itemId) <= 0) return "none";
        if (!Fertilized.Add(openBed!.Value)) { mode = ""; return null; } // refused: count unchanged
        Bag[itemId]--; mode = ""; Actions.Add($"fertilized {openBed + 1}"); return null;
    }
    public readonly HashSet<int> Fertilized = [];

    public IReadOnlyList<BedSlot>? Read(string patchKey) =>
        Enumerable.Range(0, 8).Select(b =>
        {
            var (crop, stage) = Beds.GetValueOrDefault(b);
            return new BedSlot(b, crop == null ? 0 : CrossData.Seed(crop)!.GardeningRow, stage);
        }).ToList();

    public int ItemCount(uint itemId) => Bag.GetValueOrDefault(itemId);

    public PatchView View() => new("house|1", "Patch 1", PatchShape.Deluxe, 0, 0, 0, Read("house|1")!, 1, PatchNumber: 1);

    // Runs the runner until it is idle (or a safety limit), advancing the clock like frames do.
    public void Run(GardenRunner runner, int maxTicks = 2000)
    {
        for (var i = 0; i < maxTicks && runner.Busy; i++) { runner.Tick(); Now = Now.AddMilliseconds(250); }
    }
}
