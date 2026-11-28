namespace GardenPilot.Core;

// A deluxe garden patch: 8 beds around an empty centre. The game numbers them clockwise from the
// top-left corner (the number shown in each bed's menu, "Nth Bed"):
//   1 2 3
//   8 · 4
//   7 6 5
// A newly planted seed looks for a partner in a fixed order — right, down, up, left — and takes the
// first neighbour with a different crop it can intercross with. Empty beds, identical crops and invalid
// pairs are skipped. Only what is next to the seed at the moment it is planted matters.
// Bed indexes here are the game's bed number minus one.
public static class BedLayout
{
    public const int Beds = 8;
    private static readonly (int X, int Y)[] Grid = [(0, 0), (1, 0), (2, 0), (2, 1), (2, 2), (1, 2), (0, 2), (0, 1)];
    private static readonly (int X, int Y)[] Priority = [(1, 0), (0, 1), (0, -1), (-1, 0)]; // right, down, up, left

    public static (int X, int Y) Position(int bed) => Grid[bed];

    public static int? At(int x, int y)
    {
        var i = Array.IndexOf(Grid, (x, y));
        return i < 0 ? null : i;
    }

    // Neighbours of a bed in the order the game checks them.
    public static IEnumerable<int> Neighbours(int bed)
    {
        var (x, y) = Grid[bed];
        foreach (var (dx, dy) in Priority)
            if (At(x + dx, y + dy) is { } n) yield return n;
    }

    // Walking once around the ring (clockwise, the game's own numbering) visits each bed right after one of its neighbours.
    public static readonly IReadOnlyList<int> RingOrder = [0, 1, 2, 3, 4, 5, 6, 7];

    // The standard two-parent layout: A on the corners, B on the edges, planted alternately around the
    // ring so that every seed except the first is planted next to a crop of the other parent (7 of 8).
    public static IReadOnlyList<Planting> TwoParent(string a, string b) =>
        RingOrder.Select((bed, step) => new Planting(step + 1, bed, step % 2 == 0 ? a : b)).ToList();

    // Replays a planting order and reports, for each seed, which neighbour it crosses with and what it can yield.
    public static IReadOnlyList<PlantingOutcome> Simulate(IEnumerable<Planting> order, IEnumerable<CrossRule> rules)
    {
        var ruleList = rules.ToList();
        var beds = new string?[Beds];
        var outcomes = new List<PlantingOutcome>();
        foreach (var p in order.OrderBy(p => p.Step))
        {
            if (beds[p.Bed] != null) throw new InvalidOperationException($"Bed {p.Bed + 1} is already planted.");
            int? partner = null;
            string[] results = [];
            foreach (var n in Neighbours(p.Bed))
            {
                var other = beds[n];
                if (other == null || other == p.Seed) continue;
                var found = ruleList.Where(r => r.Involves(p.Seed, other)).Select(r => r.Result).Distinct().ToArray();
                if (found.Length == 0) continue;
                partner = n; results = found;
                break;
            }
            beds[p.Bed] = p.Seed;
            outcomes.Add(new(p, partner, results));
        }
        return outcomes;
    }
}

public sealed record Planting(int Step, int Bed, string Seed);

public sealed record PlantingOutcome(Planting Planting, int? PartnerBed, IReadOnlyList<string> PossibleResults)
{
    public bool Crosses => PartnerBed != null;
}
