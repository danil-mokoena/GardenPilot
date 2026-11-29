namespace GardenPilot.Core;

public enum PatchShape { Flowerpot = 1, Round = 4, Oblong = 6, Deluxe = 8 }

// What one bed reports right now (client memory): the GardeningSeed row planted there and its growth stage.
// Stage 0 = empty, 1–3 growing, 4 = mature (the Harvest option is the final word).
// Flowerpots also report a wilted flag (beds do not).
public sealed record BedSlot(int Bed, int GardeningRow, int Stage, bool Wilted = false)
{
    public bool Empty => GardeningRow == 0;
    public string? Crop => CrossData.ByGardeningRow(GardeningRow)?.Name;
    public bool Mature => !Empty && Stage >= 4;
}

// One garden patch the player is standing at. Key is stable across sessions (house + furniture index).
public sealed record PatchView(string Key, string Label, PatchShape Shape, float X, float Y, float Z, IReadOnlyList<BedSlot> Slots, float Distance, int PatchNumber = 0);

// What GardenPilot remembers about one bed. Times are UTC. Stored only in the plugin's own config.
public sealed class BedRecord
{
    public int Bed { get; set; }                 // 0-based; the game's "Nth Bed" is Bed + 1
    public string? Crop { get; set; }            // ffxivgardening crop name; null = empty
    public DateTime? PlantedAt { get; set; }     // null when planted outside GardenPilot's sight
    public DateTime? LastTendedAt { get; set; }
    public bool Ready { get; set; }
    public bool KeepUnharvested { get; set; }    // a crossbreed parent that must stay in the ground
    public string? ExpectedCross { get; set; }   // what this bed should yield, when planted from a plan
    public bool Wilted { get; set; }             // flowerpots only: the game says the flower is wilting
    public List<uint> Pomace { get; set; } = []; // flowerpots: pomace already taken by this flower
    public FlowerColor TargetColor { get; set; } // flowerpots: colour the player wants (kept across replants)
}

public sealed class PatchRecord
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public PatchShape Shape { get; set; } = PatchShape.Deluxe;
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public uint Territory { get; set; }
    public List<BedRecord> Beds { get; set; } = [];
    public DateTime? LastSeenAt { get; set; }

    public BedRecord Bed(int bed)
    {
        var record = Beds.FirstOrDefault(b => b.Bed == bed);
        if (record == null) { record = new() { Bed = bed }; Beds.Add(record); Beds.Sort((x, y) => x.Bed.CompareTo(y.Bed)); }
        return record;
    }
}

public enum CareKind { Tend, Harvest }

// Empty = grey, Healthy and Ready = green, NeedsCare = yellow, Kept (parent, never harvested) = blue, Dead = red.
public enum BedCondition { Empty, Healthy, Ready, NeedsCare, Kept, Dead }

public sealed record CareNeed(PatchRecord Patch, BedRecord Bed, CareKind Kind, DateTime? Deadline);

// The journal: what the game shows plus the care GardenPilot (or the player, when seen) performs.
public static class GardenJournal
{
    public static PatchRecord Observe(List<PatchRecord> patches, PatchView view, uint territory, DateTime now)
    {
        // Up to 0.6.2 a patch was keyed "house|n" by a byte that two patches can share, so their beds were mixed
        // in one record. Those records are dropped as soon as the same house is seen with the new keys.
        var house = view.Key.LastIndexOf('|') is var cut and > 0 ? view.Key[..(cut + 1)] : null;
        if (house != null) patches.RemoveAll(p => p.Key.StartsWith(house, StringComparison.Ordinal) && p.Key.Length > house.Length && p.Key[house.Length..].All(char.IsAsciiDigit));
        var patch = patches.FirstOrDefault(p => p.Key == view.Key);
        if (patch == null) { patch = new() { Key = view.Key }; patches.Add(patch); }
        patch.Label = view.Label; patch.Shape = view.Shape; patch.X = view.X; patch.Y = view.Y; patch.Z = view.Z;
        patch.Territory = territory; patch.LastSeenAt = now;
        foreach (var slot in view.Slots)
        {
            var bed = patch.Bed(slot.Bed);
            if (slot.Empty) { Clear(bed); continue; }
            var crop = slot.Crop ?? "?";
            if (bed.Crop != crop) { Clear(bed); bed.Crop = crop; }
            if (slot.Mature) bed.Ready = true;
            bed.Wilted = slot.Wilted;
        }
        return patch;
    }

    private static void Clear(BedRecord bed)
    {
        bed.Crop = null; bed.PlantedAt = null; bed.LastTendedAt = null; bed.Ready = false; bed.ExpectedCross = null; bed.Wilted = false; bed.Pomace = [];
    }

    public static void Tended(BedRecord bed, DateTime now) => bed.LastTendedAt = now;
    public static void Harvested(BedRecord bed) { Clear(bed); bed.KeepUnharvested = false; }
    public static void Planted(BedRecord bed, string crop, DateTime now, string? expectedCross)
    {
        Clear(bed);
        bed.Crop = crop; bed.PlantedAt = now; bed.LastTendedAt = now; bed.ExpectedCross = expectedCross;
    }
}

// Deadlines and summaries for the whole garden; pure logic, testable without the game.
public static class GardenClock
{
    // A crop wilts when it is not tended within its wilt window (24/36/48 h) and withers 24 h after that.
    // GardenPilot aims for the wilt deadline. Ready crops do not wither.
    public static readonly TimeSpan WitherAfterWilt = TimeSpan.FromHours(24);

    public static DateTime? WiltDeadline(BedRecord bed)
    {
        if (bed.Crop == null || bed.Ready) return null;
        var hours = CrossData.Seed(bed.Crop)?.WiltHours;
        var since = bed.LastTendedAt ?? bed.PlantedAt;
        return hours == null || since == null ? null : since.Value.AddHours(hours.Value);
    }

    public static DateTime? ExpectedReady(BedRecord bed)
    {
        if (bed.Crop == null || bed.PlantedAt == null) return null;
        var days = CrossData.Seed(bed.Crop)?.GrowDays;
        return days == null ? null : bed.PlantedAt.Value.AddDays(days.Value);
    }

    public static bool IsReady(BedRecord bed, DateTime now) => bed.Crop != null && (bed.Ready || ExpectedReady(bed) <= now);

    // Care is due when the wilt deadline is this close (or unknown, or already passed).
    public static readonly TimeSpan CareDueWithin = TimeSpan.FromHours(3);

    // One colour per bed, shared by the window and the pins drawn over the garden.
    // Dead is an estimate from the journal: no care seen before the wilt deadline plus the 24 h until withering.
    public static BedCondition Condition(BedRecord bed, DateTime now)
    {
        if (bed.Crop == null) return BedCondition.Empty;
        var ready = IsReady(bed, now);
        var deadline = WiltDeadline(bed);
        if (!ready && deadline is { } wilt && now > wilt + WitherAfterWilt) return BedCondition.Dead;
        if (bed.KeepUnharvested) return BedCondition.Kept;
        if (ready) return BedCondition.Ready;
        if (bed.Wilted || deadline == null || deadline.Value - now < CareDueWithin) return BedCondition.NeedsCare;
        return BedCondition.Healthy;
    }

    public static IEnumerable<CareNeed> Needs(IEnumerable<PatchRecord> patches, DateTime now)
    {
        foreach (var patch in patches)
            foreach (var bed in patch.Beds.Where(b => b.Crop != null))
            {
                if (IsReady(bed, now)) { if (!bed.KeepUnharvested) yield return new(patch, bed, CareKind.Harvest, null); }
                else yield return new(patch, bed, CareKind.Tend, WiltDeadline(bed));
            }
    }

    // When the garden next needs the player: now if a harvest is waiting, else the earliest tend deadline.
    // Crops never tended in GardenPilot's sight have no known deadline and are reported separately.
    public static DateTime? NextDeadline(IEnumerable<PatchRecord> patches, DateTime now)
    {
        var needs = Needs(patches, now).ToList();
        if (needs.Any(n => n.Kind == CareKind.Harvest)) return now;
        var deadlines = needs.Where(n => n.Deadline != null).Select(n => n.Deadline!.Value).ToList();
        return deadlines.Count == 0 ? null : deadlines.Min();
    }

    public static int ReadyCount(IEnumerable<PatchRecord> patches, DateTime now) => Needs(patches, now).Count(n => n.Kind == CareKind.Harvest);
    public static int UnknownDeadlines(IEnumerable<PatchRecord> patches, DateTime now) => Needs(patches, now).Count(n => n.Kind == CareKind.Tend && n.Deadline == null);
}
