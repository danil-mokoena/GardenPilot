using System.Globalization;
using System.Reflection;

namespace GardenPilot.Core;

// One possible outcome of intercrossing A with B. A pair can have one or two outcomes (the site's
// "primary" and "alternate" cross); Efficiency is the site's efficiency score (0 = only listed as alternate).
public sealed record CrossRule(string A, string B, string Result, int Efficiency = 0)
{
    public bool Involves(string x, string y) => (A == x && B == y) || (A == y && B == x);
}

// SeedItemId is the client's seed item; GardeningRow is the client's GardeningSeed row (what a bed reports).
public sealed record SeedData(int Id, string Name, string Type, double GrowDays, int? WiltHours, string Source, string NodeLevel, int ItemLevel,
    uint SeedItemId = 0, int GardeningRow = 0)
{
    public bool CrossbreedOnly => Source.StartsWith("Crossbreed Only", StringComparison.Ordinal);
    public bool Flowerpot => Type == "Flowerpot";
    // Seeds you can get without crossing: vendors, gathering, hunts, seals, ventures.
    public bool Obtainable => !CrossbreedOnly || Source.Contains("Airship", StringComparison.Ordinal);
}

// Data from ffxivgardening.com (seed list + every seed's "Confirmed crosses" table), bundled locally.
// Names are the site's crop names ("Thavnairian Onion"); the plugin maps them to the client's seed items.
public static class CrossData
{
    public static IReadOnlyDictionary<string, SeedData> Seeds => seeds ??= LoadSeeds();
    public static IReadOnlyList<CrossRule> Rules => rules ??= LoadRules();
    private static Dictionary<string, SeedData>? seeds;
    private static List<CrossRule>? rules;

    public static SeedData? Seed(string name) => Seeds.GetValueOrDefault(name);
    public static SeedData? ByGardeningRow(int row) => row <= 0 ? null : (byRow ??= Seeds.Values.Where(s => s.GardeningRow > 0).ToDictionary(s => s.GardeningRow)).GetValueOrDefault(row);
    private static Dictionary<int, SeedData>? byRow;

    // Topsoil items (client ids). Thanalan raises the intercross chance (~90% at grade 3, ~50% at grade 2).
    public static readonly IReadOnlyList<uint> CrossSoils = [7766, 7765, 7764];
    public static readonly IReadOnlyList<uint> AllSoils = [7766, 7765, 7764, 7763, 7762, 7761, 7760, 7759, 7758];
    // Shroud raises how much a harvest gives (not for Blood Pepper, Broombush, Glazenut, Jute, Thavnairian Onion).
    public static readonly IReadOnlyList<uint> YieldSoils = [7763, 7762, 7761, 7766, 7765, 7764, 7760, 7759, 7758];
    public static readonly IReadOnlySet<string> NoShroudBonus = new HashSet<string> { "Blood Pepper", "Broombush", "Glazenut", "Jute", "Thavnairian Onion" };
    public static double GrowDays(string name) => Seed(name)?.GrowDays ?? 5;

    public static IEnumerable<string> AllSeeds(IEnumerable<CrossRule> list) =>
        list.SelectMany(r => new[] { r.A, r.B, r.Result }).Distinct().Order(StringComparer.Ordinal);

    public static IEnumerable<string> Results(IEnumerable<CrossRule> list) => list.Select(r => r.Result).Distinct();

    private static IEnumerable<string> Lines(string resource)
    {
        using var stream = typeof(CrossData).Assembly.GetManifestResourceStream("GardenPilot.Core.Data." + resource)
            ?? throw new InvalidOperationException("Missing bundled data: " + resource);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
            if (line.Length > 0 && line[0] != '#') yield return line;
    }

    private static Dictionary<string, SeedData> LoadSeeds()
    {
        var result = new Dictionary<string, SeedData>(StringComparer.Ordinal);
        foreach (var line in Lines("seeds.txt"))
        {
            var f = line.Split('|');
            var grow = double.Parse(f[3].Split(' ')[0], CultureInfo.InvariantCulture);
            int? wilt = int.TryParse(f[4].Split(' ')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var w) ? w : null;
            result[f[1]] = new(int.Parse(f[0], CultureInfo.InvariantCulture), f[1], f[2], grow, wilt, f[5], f[6], int.Parse(f[7], CultureInfo.InvariantCulture),
                f.Length > 8 ? uint.Parse(f[8], CultureInfo.InvariantCulture) : 0, f.Length > 9 ? int.Parse(f[9], CultureInfo.InvariantCulture) : 0);
        }
        return result;
    }

    private static List<CrossRule> LoadRules()
    {
        var byId = Seeds.Values.ToDictionary(s => s.Id, s => s.Name);
        var list = new List<CrossRule>();
        foreach (var token in Lines("crosses.txt").SelectMany(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
        {
            var (pair, outcomes) = (token[..token.IndexOf(':')], token[(token.IndexOf(':') + 1)..]);
            var ids = pair.Split(',');
            var a = byId[int.Parse(ids[0], CultureInfo.InvariantCulture)];
            var b = byId[int.Parse(ids[1], CultureInfo.InvariantCulture)];
            foreach (var outcome in outcomes.Split(';'))
            {
                var parts = outcome.Split('/');
                list.Add(new(a, b, byId[int.Parse(parts[0], CultureInfo.InvariantCulture)], int.Parse(parts[1], CultureInfo.InvariantCulture)));
            }
        }
        return list;
    }
}
