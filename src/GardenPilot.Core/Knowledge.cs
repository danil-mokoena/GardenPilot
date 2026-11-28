using System.Globalization;

namespace GardenPilot.Core;

public sealed record Topsoil(uint ItemId, int Grade, string Type, string Effect, int NodeLevel, string Location, string Node, int SpawnHour);

// Extra gardening knowledge from ffxivgardening.com: dead crosses, topsoil gathering, intercross odds.
public static class Knowledge
{
    private static HashSet<string>? dead;
    private static List<Topsoil>? soils;

    private static string Key(string a, string b) => string.CompareOrdinal(a, b) < 0 ? a + "|" + b : b + "|" + a;

    private static IEnumerable<string> Lines(string resource)
    {
        using var stream = typeof(Knowledge).Assembly.GetManifestResourceStream("GardenPilot.Core.Data." + resource)
            ?? throw new InvalidOperationException("Missing bundled data: " + resource);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
            if (line.Length > 0 && line[0] != '#') yield return line;
    }

    // Pairs the community planted side by side and never got a crossbred seed from.
    public static IReadOnlySet<string> DeadPairs => dead ??= LoadDead();
    public static bool IsDead(string a, string b) => DeadPairs.Contains(Key(a, b));
    public static IEnumerable<(string A, string B)> Dead => DeadPairs.Select(k => k.Split('|')).Select(p => (p[0], p[1]));

    private static HashSet<string> LoadDead()
    {
        var byId = CrossData.Seeds.Values.ToDictionary(s => s.Id, s => s.Name);
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var token in Lines("dead.txt").SelectMany(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
        {
            var ids = token.Split(',');
            if (byId.TryGetValue(int.Parse(ids[0], CultureInfo.InvariantCulture), out var a) && byId.TryGetValue(int.Parse(ids[1], CultureInfo.InvariantCulture), out var b))
                set.Add(Key(a, b));
        }
        return set;
    }

    public static IReadOnlyList<Topsoil> Topsoils => soils ??= Lines("topsoil.txt").Select(l => l.Split('|')).Select(f => new Topsoil(
        uint.Parse(f[0], CultureInfo.InvariantCulture), int.Parse(f[1], CultureInfo.InvariantCulture), f[2], f[3], int.Parse(f[4], CultureInfo.InvariantCulture),
        f[5], f[6], int.Parse(f[7], CultureInfo.InvariantCulture))).ToList();

    // Community-measured intercross chance by topsoil (non-elemental seeds): Thanalan 3/2/1 ≈ 89/71/50%, other soils ≈ 6%.
    public static double CrossChance(uint soilItem) => soilItem switch
    {
        7766 => .89, 7765 => .71, 7764 => .50, _ => .06,
    };

    // ---- Eorzea time: 1 Eorzean hour = 175 real seconds ----
    public const double EorzeaPerReal = 3600.0 / 175.0;

    public static double EorzeaSeconds(DateTime utc) => (utc - DateTime.UnixEpoch).TotalSeconds * EorzeaPerReal;

    public static (int Hour, int Minute) EorzeaClock(DateTime utc)
    {
        var seconds = EorzeaSeconds(utc) % 86400;
        return ((int)(seconds / 3600), (int)(seconds % 3600 / 60));
    }

    // Real time until the next time the Eorzean clock reads hour:00 (zero if it is that hour right now).
    public static TimeSpan UntilEorzeaHour(int hour, DateTime utc)
    {
        var now = EorzeaSeconds(utc) % 86400;
        var wait = (hour * 3600 - now + 86400) % 86400;
        if (now >= hour * 3600 && now < (hour + 1) * 3600) return TimeSpan.Zero;
        return TimeSpan.FromSeconds(wait / EorzeaPerReal);
    }
}

// How many seeds and rounds one cross of a plan takes. Model: each round plants the two-parent layout
// (4 + 4 seeds); 7 of the 8 beds sit next to the other parent; each crossing bed gives a crossbred seed with the
// soil's chance, split evenly between the pair's possible results.
public sealed record StepSize(CrossStep Step, int Needed, int Rounds, double PerRound, int SeedsA, int SeedsB, double Days);

public static class CrossSizing
{
    public const int CrossingBeds = 7, SeedsPerParent = 4;

    public static IReadOnlyList<StepSize> Size(CrossPlan plan, int wanted, double chance)
    {
        var need = new Dictionary<string, int> { [plan.Target] = Math.Max(1, wanted) };
        var sizes = new Dictionary<CrossStep, StepSize>();
        foreach (var step in plan.Steps.OrderByDescending(s => s.Generation))
        {
            var needed = need.GetValueOrDefault(step.Result, SeedsPerParent);
            var perRound = CrossingBeds * chance / (1 + step.OtherResults.Count);
            var rounds = Math.Max(1, (int)Math.Ceiling(needed / Math.Max(.01, perRound)));
            var size = new StepSize(step, needed, rounds, perRound, SeedsPerParent * rounds, SeedsPerParent * rounds, rounds * step.Days);
            sizes[step] = size;
            foreach (var parent in new[] { step.A, step.B })
                need[parent] = need.GetValueOrDefault(parent) + SeedsPerParent * rounds;
        }
        return plan.Steps.Select(s => sizes[s]).ToList();
    }

    // Seeds of each starting seed the whole plan uses.
    public static IReadOnlyDictionary<string, int> SourceNeeds(CrossPlan plan, IReadOnlyList<StepSize> sizes)
    {
        var result = new Dictionary<string, int>();
        foreach (var size in sizes)
            foreach (var (parent, count) in new[] { (size.Step.A, size.SeedsA), (size.Step.B, size.SeedsB) })
                if (plan.SourceSeeds.Contains(parent)) result[parent] = result.GetValueOrDefault(parent) + count;
        return result;
    }
}
