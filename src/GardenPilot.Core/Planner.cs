namespace GardenPilot.Core;

// One generation of crossing: plant A and B in the two-parent layout to obtain Result.
// Days is the wait until the first crossing crop can be harvested (the faster of the two parents).
public sealed record CrossStep(int Generation, string A, string B, string Result, int Efficiency, double Days, IReadOnlyList<string> OtherResults)
{
    public bool Ambiguous => OtherResults.Count > 0;
}

public sealed record CrossPlan(string Target, bool Reachable, IReadOnlyList<CrossStep> Steps, IReadOnlyList<string> SourceSeeds, double TotalDays, string? Reason)
{
    public int Generations => Steps.Count == 0 ? 0 : Steps.Max(s => s.Generation);
    public bool HasAmbiguity => Steps.Any(s => s.Ambiguous);
}

// Finds the best chain of crosses from the seeds you can get to the target. Ranking, most important first:
// fewer generations; then a pair with a single possible result; then less waiting; then the site's efficiency.
public static class Planner
{
    private const double GenerationCost = 1000, AmbiguityCost = 300, DayCost = 10, DeadCost = 900;

    public static IReadOnlySet<string> SourceSeeds(IEnumerable<CrossRule> rules)
    {
        var all = CrossData.AllSeeds(rules).ToHashSet();
        var known = CrossData.Seeds;
        // With the bundled data, "obtainable" comes from the site; for ad-hoc rule lists (tests), seeds that no rule produces.
        if (all.All(known.ContainsKey)) return all.Where(s => known[s].Obtainable).ToHashSet();
        var results = CrossData.Results(rules).ToHashSet();
        return all.Where(s => !results.Contains(s)).ToHashSet();
    }

    public static IReadOnlyList<string> ResultsOf(IEnumerable<CrossRule> rules, string a, string b) =>
        rules.Where(r => r.Involves(a, b)).Select(r => r.Result).Distinct().ToList();

    private static string Key(string a, string b) => string.CompareOrdinal(a, b) < 0 ? a + "|" + b : b + "|" + a;

    public static CrossPlan Plan(string target, IEnumerable<CrossRule> rules, IEnumerable<string> owned, bool assumeSourceSeeds = true)
    {
        var list = rules.ToList();
        var outcomes = list.GroupBy(r => Key(r.A, r.B)).ToDictionary(g => g.Key, g => g.Select(r => r.Result).Distinct().ToList());
        var have = owned.ToHashSet();
        if (assumeSourceSeeds) have.UnionWith(SourceSeeds(list));
        if (have.Contains(target)) return new(target, true, [], [target], 0, null);
        if (!CrossData.AllSeeds(list).Contains(target)) return new(target, false, [], [], 0, L.T("Semente desconhecida."));

        var score = have.ToDictionary(s => s, _ => 0.0);
        var days = have.ToDictionary(s => s, _ => 0.0);
        var recipe = new Dictionary<string, CrossRule>();
        var useful = list.Where(r => r.Result != r.A && r.Result != r.B).ToList();
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var rule in useful)
            {
                if (!score.TryGetValue(rule.A, out var sa) || !score.TryGetValue(rule.B, out var sb)) continue;
                var wait = Math.Min(CrossData.GrowDays(rule.A), CrossData.GrowDays(rule.B));
                var ambiguous = outcomes[Key(rule.A, rule.B)].Count > 1;
                // Pairs the community also lists as dead (no seed in tests) are a last resort.
                var s = Math.Max(sa, sb) + GenerationCost + (ambiguous ? AmbiguityCost : 0) + DayCost * wait + (100 - rule.Efficiency) / 10.0
                    + (Knowledge.IsDead(rule.A, rule.B) ? DeadCost : 0);
                if (score.TryGetValue(rule.Result, out var current) && current <= s + 1e-9) continue;
                score[rule.Result] = s;
                days[rule.Result] = Math.Max(days[rule.A], days[rule.B]) + wait;
                recipe[rule.Result] = rule;
                changed = true;
            }
        }
        if (!recipe.ContainsKey(target)) return new(target, false, [], [], 0, L.T("Nenhuma combinação conhecida leva a esta semente com o que você tem."));

        var steps = new List<CrossStep>();
        var sources = new SortedSet<string>(StringComparer.Ordinal);
        var generation = new Dictionary<string, int>();
        int Expand(string seed)
        {
            if (generation.TryGetValue(seed, out var known)) return known;
            if (!recipe.TryGetValue(seed, out var rule)) { sources.Add(seed); return generation[seed] = 0; }
            generation[seed] = int.MaxValue; // guards against cycles while expanding
            var g = Math.Max(Expand(rule.A), Expand(rule.B)) + 1;
            var wait = Math.Min(CrossData.GrowDays(rule.A), CrossData.GrowDays(rule.B));
            steps.Add(new(g, rule.A, rule.B, seed, rule.Efficiency, wait, outcomes[Key(rule.A, rule.B)].Where(r => r != seed).ToList()));
            return generation[seed] = g;
        }
        Expand(target);
        return new(target, true, steps.OrderBy(s => s.Generation).ThenBy(s => s.Result, StringComparer.Ordinal).ToList(), sources.ToList(), days[target], null);
    }
}
