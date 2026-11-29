using Dalamud.Configuration;

namespace GardenPilot;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public string Language { get; set; } = "auto";
    public string Theme { get; set; } = "gridania";
    // Crop the planner aims for (ffxivgardening.com name; the seed item is resolved from the client).
    public string Target { get; set; } = "Thavnairian Onion";
    // Seeds counted as available even when they are not in the inventory (e.g. kept by a retainer).
    public HashSet<string> Owned { get; set; } = [];
    // Count seeds in the inventory as available.
    public bool UseInventory { get; set; } = true;
    // Assume seeds that no cross produces (vendor/gathering seeds) can be obtained.
    public bool AssumeSourceSeeds { get; set; } = true;
    // Harvest ripe crops during care. Off by default (0.7.1): a ripe crossbreed parent was harvested in game
    // before the player had marked it. Beds marked as parents are never harvested, even when this is on.
    public bool HarvestOnCare { get; set; }
    // Care options: sow the same seed again right after a harvest; use Fish Meal on growing crops.
    public bool ReplantAfterHarvest { get; set; } = true;
    public bool FertilizeOnCare { get; set; }
    // Replant soil: false = Thanalan first (helps intercrossing), true = Shroud first (bigger harvests).
    public bool ReplantForYield { get; set; }
    // Numbered, coloured pins over each bed of the patch whose crop is targeted (or every patch nearby).
    public bool ShowMarkers { get; set; } = true;
    public bool MarkersAlways { get; set; }
    // Planner: how many seeds of the target the plan should produce.
    public int WantedSeeds { get; set; } = 4;
    // The garden journal: patches seen, what each bed holds and when it was last cared for (UTC). Local only.
    public List<GardenPilot.Core.PatchRecord> Patches { get; set; } = [];
    public void Save() => Services.Plugin.SavePluginConfig(this);
}
