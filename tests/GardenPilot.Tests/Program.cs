using GardenPilot.Core;

var tests = new List<(string, Action)>();
void Test(string name, Action run) => tests.Add((name, run));
void Assert(bool result, string message = "Assertion failed") { if (!result) throw new Exception(message); }
var rules = CrossData.Rules;

Test("Bundled data loads: 107 seeds, 2 793 pairs, 4 2xx outcomes, no self-pairs", () =>
{
    Assert(CrossData.Seeds.Count == 107, "seeds " + CrossData.Seeds.Count);
    var pairs = rules.Select(r => string.Join("|", new[] { r.A, r.B }.Order(StringComparer.Ordinal))).Distinct().Count();
    Assert(pairs == 2793, "pairs " + pairs);
    Assert(rules.All(r => r.A != r.B), "self-pair");
    Assert(rules.All(r => CrossData.Seeds.ContainsKey(r.Result)), "unknown result");
    Assert(rules.GroupBy(r => (r.A, r.B)).All(g => g.Select(r => r.Result).Distinct().Count() <= 3), "too many outcomes");
});
Test("Seed facts match the site: Thavnairian Onion grows 10 days, wilts in 24 h, crossbreed only", () =>
{
    var onion = CrossData.Seed("Thavnairian Onion")!;
    Assert(onion.GrowDays == 10 && onion.WiltHours == 24 && onion.CrossbreedOnly && !onion.Obtainable);
    Assert(CrossData.Seed("Krakka Root")!.Obtainable && CrossData.Seed("Almond")!.Obtainable);
    Assert(CrossData.Seed("Althyk Lavender")!.WiltHours == null);
});
Test("Sylkis Bud + Broombush can give Thavnairian Onion or Shroud Tea", () =>
{
    var results = Planner.ResultsOf(rules, "Broombush", "Sylkis Bud").Order(StringComparer.Ordinal).ToList();
    Assert(results.SequenceEqual(["Shroud Tea", "Thavnairian Onion"]), string.Join(",", results));
});
Test("Thavnairian Onion plan ends on the target and every parent comes from a source or an earlier generation", () =>
{
    var plan = Planner.Plan("Thavnairian Onion", rules, []);
    Assert(plan.Reachable, plan.Reason ?? "");
    Assert(plan.Steps[^1].Result == "Thavnairian Onion");
    foreach (var s in plan.Steps)
        foreach (var parent in new[] { s.A, s.B })
            Assert(plan.SourceSeeds.Contains(parent) || plan.Steps.Any(e => e.Result == parent && e.Generation < s.Generation), "orphan parent " + parent);
    Assert(plan.SourceSeeds.All(s => CrossData.Seed(s)!.Obtainable), "a source seed is crossbreed-only");
    Assert(plan.TotalDays > 0 && plan.Generations >= 2);
});
Test("With Sylkis Bud and Broombush in hand, Thavnairian Onion is one cross away", () =>
{
    var plan = Planner.Plan("Thavnairian Onion", rules, ["Sylkis Bud", "Broombush"], assumeSourceSeeds: false);
    Assert(plan.Reachable && plan.Steps.Count == 1 && plan.Generations == 1);
    Assert(plan.Steps[0].Ambiguous && plan.Steps[0].OtherResults.SequenceEqual(["Shroud Tea"]));
    Assert(plan.Steps[0].Days == 5, "waits for the faster parent (Sylkis Bud, 5 days)");
});
Test("Only owned seeds count when source seeds are not assumed", () =>
{
    Assert(!Planner.Plan("Thavnairian Onion", rules, [], assumeSourceSeeds: false).Reachable);
});
Test("A seed already owned needs no crossing; an unknown seed is refused", () =>
{
    var owned = Planner.Plan("Glazenut", rules, ["Glazenut"]);
    Assert(owned.Reachable && owned.Steps.Count == 0);
    Assert(!Planner.Plan("Not A Seed", rules, []).Reachable);
});
Test("A pair with a single result wins over a two-result pair of the same generation", () =>
{
    // Glazenut: Apricot + Royal Kukuru (single result) vs. nothing ambiguous needed.
    var plan = Planner.Plan("Glazenut", rules, ["Apricot", "Royal Kukuru", "Old World Fig", "Prickly Pineapple"], assumeSourceSeeds: false);
    Assert(plan.Steps.Count == 1 && !plan.Steps[0].Ambiguous, plan.Steps.FirstOrDefault()?.ToString() ?? "");
});
Test("Neighbours follow the game's order: right, down, up, left", () =>
{
    // Clockwise numbering: 1 2 3 / 8 · 4 / 7 6 5 (indexes are bed number − 1).
    Assert(BedLayout.Neighbours(0).SequenceEqual([1, 7]));          // bed 1: right = 2, down = 8
    Assert(BedLayout.Neighbours(3).SequenceEqual([4, 2]));          // bed 4: down = 5, up = 3 (centre is empty)
    Assert(BedLayout.Neighbours(5).SequenceEqual([4, 6]));          // bed 6: right = 5, left = 7
    Assert(BedLayout.Neighbours(7).SequenceEqual([6, 0]));          // bed 8: down = 7, up = 1
});
Test("The two-parent layout crosses 7 of 8 beds: corners A, edges B", () =>
{
    var order = BedLayout.TwoParent("Sylkis Bud", "Broombush");
    Assert(order.Count == 8 && order.Select(p => p.Bed).Distinct().Count() == 8);
    foreach (var p in order)
    {
        var (x, y) = BedLayout.Position(p.Bed);
        Assert(p.Seed == (x != 1 && y != 1 ? "Sylkis Bud" : "Broombush"), "bed " + (p.Bed + 1));
    }
    var outcome = BedLayout.Simulate(order, rules);
    Assert(!outcome[0].Crosses && outcome.Skip(1).All(o => o.Crosses && o.PossibleResults.Contains("Thavnairian Onion")));
});
Test("Simulation skips identical neighbours and refuses a bed planted twice", () =>
{
    var outcome = BedLayout.Simulate([new(1, 0, "Krakka Root"), new(2, 1, "Krakka Root"), new(3, 2, "Almond")], rules);
    Assert(!outcome[1].Crosses, "identical");
    Assert(outcome[2].Crosses && outcome[2].PartnerBed == 1 && outcome[2].PossibleResults.Contains("Sylkis Bud"));
    try { BedLayout.Simulate([new(1, 0, "Almond"), new(2, 0, "Linseed")], rules); throw new Exception("expected refusal"); }
    catch (InvalidOperationException) { }
});
Test("Right is preferred over a left partner (site example: Old World Fig + Honey Lemon → Umbrella Fig)", () =>
{
    // Old World Fig in bed 2 with Honey Lemon to its right and La Noscean Orange to its left.
    var outcome = BedLayout.Simulate([new(1, 0, "La Noscean Orange"), new(2, 2, "Honey Lemon"), new(3, 1, "Old World Fig")], rules);
    Assert(outcome[2].PartnerBed == 2 && outcome[2].PossibleResults.SequenceEqual(["Umbrella Fig"]), string.Join(",", outcome[2].PossibleResults));
});

Test("Care sweep harvests ripe beds, tends growing ones and skips empty beds", () =>
{
    var g = new FakeGarden();
    g.Beds[0] = ("Curiel Root", 4); g.Beds[1] = ("Royal Kukuru", 2); g.Beds[2] = (null, 0);
    var runner = new GardenRunner(g);
    runner.Start(CarePlan.Sweep(g.View(), null));
    g.Run(runner);
    Assert(!runner.Busy && runner.Results.All(r => r.Success), runner.Status);
    Assert(g.Actions.Contains("Harvest 1") && g.Actions.Contains("Tend 2") && !g.Actions.Any(a => a.EndsWith(" 3")), string.Join(";", g.Actions));
    Assert(g.Beds[0].Crop == null && g.Beds[1].Crop == "Royal Kukuru");
});
Test("A bed kept as a crossbreed parent is tended, never harvested", () =>
{
    var g = new FakeGarden();
    g.Beds[0] = ("Curiel Root", 4);
    var record = new PatchRecord { Key = "house|1" };
    record.Bed(0).KeepUnharvested = true;
    var runner = new GardenRunner(g);
    runner.Start(CarePlan.Sweep(g.View(), record));
    g.Run(runner);
    Assert(!g.Actions.Contains("Harvest 1") && g.Beds[0].Crop == "Curiel Root", string.Join(";", g.Actions));
});
Test("Planting a cross step sows A on the corners and B on the edges, clockwise, and checks each bed", () =>
{
    var g = new FakeGarden();
    var a = CrossData.Seed("Curiel Root")!; var b = CrossData.Seed("Royal Kukuru")!;
    g.Bag[a.SeedItemId] = 4; g.Bag[b.SeedItemId] = 4; g.Bag[7766] = 8;
    var step = new CrossStep(1, "Curiel Root", "Royal Kukuru", "Thavnairian Onion", 88, 5, ["Apricot"]);
    var (jobs, reason) = CarePlan.Cross(g.View(), step, id => g.ItemCount(id));
    Assert(reason == null && jobs.Count == 8 && jobs.All(j => j.Soil == 7766), reason ?? "");
    var runner = new GardenRunner(g);
    runner.Start(jobs);
    g.Run(runner);
    Assert(runner.Results.Count == 8 && runner.Results.All(r => r.Success), runner.Status);
    foreach (var bed in new[] { 0, 2, 4, 6 }) Assert(g.Beds[bed].Crop == "Curiel Root", "corner " + (bed + 1));
    foreach (var bed in new[] { 1, 3, 5, 7 }) Assert(g.Beds[bed].Crop == "Royal Kukuru", "edge " + (bed + 1));
    Assert(g.Bag[a.SeedItemId] == 0 && g.Bag[b.SeedItemId] == 0);
});
Test("A cross step refuses missing seeds, missing Thanalan soil and beds holding other crops", () =>
{
    var g = new FakeGarden();
    var step = new CrossStep(1, "Curiel Root", "Royal Kukuru", "Thavnairian Onion", 88, 5, []);
    Assert(CarePlan.Cross(g.View(), step, id => g.ItemCount(id)).Reason != null, "no seeds");
    g.Bag[CrossData.Seed("Curiel Root")!.SeedItemId] = 4; g.Bag[CrossData.Seed("Royal Kukuru")!.SeedItemId] = 4;
    Assert(CarePlan.Cross(g.View(), step, id => g.ItemCount(id)).Reason != null, "no soil");
    g.Bag[7765] = 8;
    g.Beds[3] = ("Glazenut", 2);
    Assert(CarePlan.Cross(g.View(), step, id => g.ItemCount(id)).Reason?.Contains("4") == true, "occupied bed 4");
    g.Beds[3] = ("Royal Kukuru", 2);
    var (jobs, reason) = CarePlan.Cross(g.View(), step, id => g.ItemCount(id));
    Assert(reason == null && jobs.Count == 7 && jobs.All(j => j.Soil == 7765), reason ?? "");
});
Test("The runner stops instead of guessing: wrong bed in the menu, out of reach, blocked too long", () =>
{
    var g = new FakeGarden { WrongHeaderBed = 5 };
    g.Beds[0] = ("Curiel Root", 2); g.Beds[1] = ("Curiel Root", 2);
    var runner = new GardenRunner(g);
    runner.Start(CarePlan.Sweep(g.View(), null));
    g.Run(runner);
    Assert(runner.StopReason != null && !g.Actions.Contains("Tend 1") && !g.Actions.Any(a => a == "open 2"), string.Join(";", g.Actions));
    g = new FakeGarden { Reach = false }; g.Beds[0] = ("Curiel Root", 2);
    runner = new GardenRunner(g); runner.Start(CarePlan.Sweep(g.View(), null)); g.Run(runner);
    Assert(runner.StopReason != null && g.Actions.Count == 0);
    g = new FakeGarden { Blocked = "in combat" }; g.Beds[0] = ("Curiel Root", 2);
    runner = new GardenRunner(g); runner.Start(CarePlan.Sweep(g.View(), null)); g.Run(runner);
    Assert(runner.StopReason == "in combat" && g.Actions.Count == 0, runner.Status);
});
Test("Journal: deadlines follow the last care; ready crops count once; unknown planting has no deadline", () =>
{
    var now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
    var patches = new List<PatchRecord>();
    var g = new FakeGarden(); g.Beds[0] = ("Thavnairian Onion", 2); g.Beds[1] = ("Curiel Root", 4);
    var patch = GardenJournal.Observe(patches, g.View(), 1, now);
    Assert(GardenClock.ReadyCount(patches, now) == 1 && GardenClock.NextDeadline(patches, now) == now);
    Assert(GardenClock.UnknownDeadlines(patches, now) == 1);
    GardenJournal.Harvested(patch.Bed(1));
    GardenJournal.Tended(patch.Bed(0), now);
    Assert(GardenClock.NextDeadline(patches, now) == now.AddHours(24), "Thavnairian Onion wilts after 24 h");
    GardenJournal.Planted(patch.Bed(2), "Curiel Root", now.AddHours(1), "Thavnairian Onion");
    Assert(GardenClock.ExpectedReady(patch.Bed(2)) == now.AddHours(1).AddDays(5));
    // The game showing the same crop again keeps the record; a different crop resets it.
    g.Beds[1] = (null, 0); g.Beds[2] = ("Curiel Root", 1);
    GardenJournal.Observe(patches, g.View(), 1, now.AddHours(2));
    Assert(patch.Bed(2).PlantedAt == now.AddHours(1) && patch.Bed(0).LastTendedAt == now);
});
Test("With harvesting off, a care sweep never harvests a ripe crop: it only opens the bed and quits", () =>
{
    var g = new FakeGarden(); g.Beds[0] = ("Curiel Root", 4); g.Beds[1] = ("Thavnairian Onion", 2);
    var jobs = CarePlan.Sweep(g.View(), null, harvestAllowed: false);
    Assert(jobs.All(j => !j.Harvest), "no job may harvest");
    var runner = new GardenRunner(g); runner.Start(jobs); g.Run(runner);
    Assert(g.Beds[0].Crop == "Curiel Root" && g.Beds[0].Stage == 4, "ripe crop must stay in the ground");
});
Test("Bed colours: kept is blue, ready and healthy green, due or unknown yellow, past wilt + 24 h dead", () =>
{
    var now = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
    BedRecord Bed(DateTime? tended, bool keep = false, bool ready = false) =>
        new() { Crop = "Thavnairian Onion", PlantedAt = now.AddDays(-2), LastTendedAt = tended, KeepUnharvested = keep, Ready = ready };
    Assert(GardenClock.Condition(new BedRecord(), now) == BedCondition.Empty);
    Assert(GardenClock.Condition(Bed(now.AddHours(-1)), now) == BedCondition.Healthy, "tended 1 h ago");
    Assert(GardenClock.Condition(Bed(now.AddHours(-22)), now) == BedCondition.NeedsCare, "2 h before the 24 h wilt");
    Assert(GardenClock.Condition(Bed(now.AddHours(-30)), now) == BedCondition.NeedsCare, "wilting, not yet withered");
    Assert(GardenClock.Condition(Bed(now.AddHours(-49)), now) == BedCondition.Dead, "24 h wilt + 24 h withering passed");
    Assert(GardenClock.Condition(Bed(now.AddHours(-1), keep: true), now) == BedCondition.Kept);
    Assert(GardenClock.Condition(Bed(now.AddHours(-1), ready: true), now) == BedCondition.Ready);
    Assert(GardenClock.Condition(new BedRecord { Crop = "Thavnairian Onion" }, now) == BedCondition.NeedsCare, "never seen tended");
});
Test("Journal: two patches of one house keep separate records; 0.6.2 keys of that house are dropped", () =>
{
    var now = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
    var patches = new List<PatchRecord>
    {
        new() { Key = "339|25|1|99|0" },        // old shared key: beds of both patches mixed
        new() { Key = "339|25|2|77|0" },        // another house: untouched
        new() { Key = "339|in|99|0|pot12", Shape = PatchShape.Flowerpot },
    };
    var a = new PatchView("339|25|1|99|f3", "Jardim 1", PatchShape.Deluxe, 0, 0, 0, [new(0, 1, 2)], 1);
    var b = new PatchView("339|25|1|99|f7", "Jardim 2", PatchShape.Deluxe, 9, 0, 0, [new(0, 0, 0)], 9);
    GardenJournal.Observe(patches, a, 339, now);
    GardenJournal.Observe(patches, b, 339, now);
    var keys = patches.Select(p => p.Key).Order(StringComparer.Ordinal).ToList();
    Assert(keys.SequenceEqual(["339|25|1|99|f3", "339|25|1|99|f7", "339|25|2|77|0", "339|in|99|0|pot12"]), string.Join(", ", keys));
});

Test("Replant after harvest sows the same seed with the best soil, only while seeds and soil last", () =>
{
    var g = new FakeGarden();
    var curiel = CrossData.Seed("Curiel Root")!;
    g.Beds[0] = ("Curiel Root", 4); g.Beds[2] = ("Curiel Root", 4); g.Beds[4] = ("Curiel Root", 4);
    g.Bag[curiel.SeedItemId] = 2; g.Bag[7766] = 1; g.Bag[7763] = 5;
    var jobs = CarePlan.Sweep(g.View(), null, g.ItemCount);
    Assert(jobs[0].ReplantSoil == 7766 && jobs[1].ReplantSoil == 7763 && jobs[2].ReplantSeed == null, string.Join(";", jobs));
    var runner = new GardenRunner(g); runner.Start(jobs); g.Run(runner);
    Assert(runner.Results.All(r => r.Success), runner.Status);
    Assert(g.Beds[0] == ("Curiel Root", 1) && g.Beds[2] == ("Curiel Root", 1) && g.Beds[4].Crop == null, string.Join(";", g.Actions));
    Assert(CarePlan.Sweep(g.View(), null, g.ItemCount, replant: false).All(j => j.ReplantSeed == null));
});
Test("Fertilizer goes only to growing crops, one dose each, and a refusal is not an error", () =>
{
    var g = new FakeGarden();
    g.Beds[0] = ("Curiel Root", 2); g.Beds[1] = ("Curiel Root", 4); g.Beds[2] = ("Royal Kukuru", 1);
    g.Bag[GardenRunner.FishMeal] = 5;
    g.Fertilized.Add(2); // bed 3 was fertilized moments ago
    var jobs = CarePlan.Sweep(g.View(), null, g.ItemCount, replant: false, fertilize: true);
    Assert(jobs.Count(j => j.Kind == JobKind.Fertilize) == 2 && !jobs.Any(j => j.Kind == JobKind.Fertilize && j.Bed == 1));
    var runner = new GardenRunner(g); runner.Start(jobs); g.Run(runner);
    Assert(runner.Results.All(r => r.Success), runner.Status + " " + string.Join(";", runner.Results.Select(r => r.Reason)));
    Assert(g.Bag[GardenRunner.FishMeal] == 4 && g.Actions.Contains("fertilized 1") && !g.Actions.Contains("fertilized 3"), string.Join(";", g.Actions));
    Assert(CarePlan.Sweep(g.View(), null, g.ItemCount).All(j => j.Kind != JobKind.Fertilize), "off by default");
});

Test("Flower colours: recipes, expected colour and what is still missing", () =>
{
    Assert(Flowers.Recipe(FlowerColor.Purple).SequenceEqual([Flowers.RedPomace, Flowers.BluePomace]));
    Assert(Flowers.Recipe(FlowerColor.Red).Count == 0 && Flowers.Random(FlowerColor.White));
    Assert(Flowers.Expected("Oldrose", []) == FlowerColor.Red && Flowers.Expected("Daisy", []) == FlowerColor.Yellow);
    Assert(Flowers.Expected("Oldrose", [Flowers.BluePomace, Flowers.MountainPomace]) == FlowerColor.Green);
    Assert(Flowers.Missing(FlowerColor.Orange, [Flowers.RedPomace]).SequenceEqual([Flowers.MountainPomace]));
});
Test("A flowerpot with a target colour gets the missing pomace (one per visit), and pots replant with Shroud", () =>
{
    var g = new FakeGarden();
    g.Beds[0] = ("Oldrose", 2);
    g.Bag[Flowers.RedPomace] = 1; g.Bag[Flowers.BluePomace] = 1; g.Bag[GardenRunner.FishMeal] = 3;
    var pot = new PatchView("house|pot1", "Pot 1", PatchShape.Flowerpot, 0, 0, 0, [new BedSlot(0, CrossData.Seed("Oldrose")!.GardeningRow, 2)], 1);
    var record = new PatchRecord { Key = pot.Key, Shape = PatchShape.Flowerpot };
    record.Bed(0).TargetColor = FlowerColor.Purple;
    var jobs = CarePlan.Sweep(pot, record, g.ItemCount, fertilize: true);
    Assert(jobs.Count(j => j.Kind == JobKind.Fertilize) == 1 && jobs.Single(j => j.Kind == JobKind.Fertilize).Item == Flowers.RedPomace, string.Join(";", jobs));
    record.Bed(0).Pomace.Add(Flowers.RedPomace);
    Assert(CarePlan.Sweep(pot, record, g.ItemCount, fertilize: true).Single(j => j.Kind == JobKind.Fertilize).Item == Flowers.BluePomace);
    record.Bed(0).Pomace.Add(Flowers.BluePomace);
    Assert(CarePlan.Sweep(pot, record, g.ItemCount, fertilize: true).Single(j => j.Kind == JobKind.Fertilize).Item == 0, "colour done: Fish Meal");
    g.Bag[7763] = 1; g.Bag[7766] = 1; g.Bag[CrossData.Seed("Oldrose")!.SeedItemId] = 1;
    var ripe = pot with { Slots = [new BedSlot(0, CrossData.Seed("Oldrose")!.GardeningRow, 4)] };
    Assert(CarePlan.Sweep(ripe, record, g.ItemCount).Single().ReplantSoil == 7763, "pots take Shroud");
    var bedView = g.View() with { Slots = [new BedSlot(0, CrossData.Seed("Curiel Root")!.GardeningRow, 4)] };
    g.Bag[CrossData.Seed("Curiel Root")!.SeedItemId] = 1;
    Assert(CarePlan.Sweep(bedView, null, g.ItemCount).Single().ReplantSoil == 7766, "beds take Thanalan");
    Assert(CarePlan.Sweep(bedView, null, g.ItemCount, preferYield: true).Single().ReplantSoil == 7763, "yield mode takes Shroud");
});

Test("Dead crosses and topsoil data load from the bundle", () =>
{
    Assert(Knowledge.DeadPairs.Count >= 110, "dead " + Knowledge.DeadPairs.Count);
    Assert(Knowledge.IsDead("Sylkis Bud", "Pahsana Fruit") && Knowledge.IsDead("Pahsana Fruit", "Sylkis Bud"));
    Assert(Knowledge.Topsoils.Count == 9 && Knowledge.Topsoils.Single(s => s.ItemId == 7766).SpawnHour == 5);
    Assert(Knowledge.CrossChance(7766) > Knowledge.CrossChance(7765) && Knowledge.CrossChance(7765) > Knowledge.CrossChance(7763));
});
Test("Eorzea clock: 1 Eorzean hour is 175 real seconds and the next spawn is within a real hour and ten minutes", () =>
{
    var t = DateTime.UnixEpoch.AddSeconds(175 * 5); // Eorzea 05:00 on day zero
    Assert(Knowledge.EorzeaClock(t) == (5, 0), Knowledge.EorzeaClock(t).ToString());
    Assert(Knowledge.UntilEorzeaHour(5, t) == TimeSpan.Zero);
    var wait = Knowledge.UntilEorzeaHour(4, t);
    Assert(Math.Abs(wait.TotalSeconds - 175 * 23) < 1, wait.ToString());
});
Test("Sizing: more seeds or worse soil mean more rounds; two-result pairs need more rounds", () =>
{
    var plan = Planner.Plan("Thavnairian Onion", rules, ["Sylkis Bud", "Broombush"], assumeSourceSeeds: false);
    var good = CrossSizing.Size(plan, 4, .89).Single();
    var bad = CrossSizing.Size(plan, 4, .50).Single();
    var many = CrossSizing.Size(plan, 12, .89).Single();
    Assert(good.Rounds == 2 && bad.Rounds == 3 && many.Rounds > good.Rounds, $"{good.Rounds} {bad.Rounds} {many.Rounds}");
    Assert(good.SeedsA == 8 && good.Days == 10, good.ToString());
    var full = Planner.Plan("Thavnairian Onion", rules, []);
    var sizes = CrossSizing.Size(full, 1, .89);
    var needs = CrossSizing.SourceNeeds(full, sizes);
    Assert(needs.Keys.All(full.SourceSeeds.Contains) && needs.Values.All(n => n >= 4));
});
Test("The planner never picks a pair the community lists as dead when another pair exists", () =>
{
    var plan = Planner.Plan("Thavnairian Onion", rules, []);
    Assert(plan.Steps.All(s => !Knowledge.IsDead(s.A, s.B)), string.Join(";", plan.Steps));
});

Test("A probe opens the menu, reads it and quits without acting, even on the wrong bed", () =>
{
    var g = new FakeGarden { WrongHeaderBed = 5 };
    g.Beds[0] = ("Curiel Root", 4);
    var runner = new GardenRunner(g);
    runner.Start([new BedJob("house|1", 0, JobKind.Probe, PatchNumber: 1)]);
    g.Run(runner);
    Assert(runner.Results.Single().Success && g.Actions.SequenceEqual(["open 1", "Quit 1"]), string.Join(";", g.Actions));
    Assert(g.Beds[0] == ("Curiel Root", 4));
});

var failed = 0;
foreach (var (name, run) in tests)
{
    try { run(); Console.WriteLine("PASS " + name); }
    catch (Exception ex) { failed++; Console.WriteLine("FAIL " + name + ": " + ex.Message); }
}
var audited = false;
if (args.Length >= 3)
{
    try
    {
        PrivacyAudit.LocalizationCoverage(args[0], args[1]);
        PrivacyAudit.Source(args[1]);
        PrivacyAudit.Binary(args[2]);
        Console.WriteLine("PASS privacy audit and localization coverage");
        audited = true;
    }
    catch (Exception ex) { failed++; Console.WriteLine("FAIL audit: " + ex.Message); }
}
Console.WriteLine($"{tests.Count - failed + (audited ? 1 : 0)} passed, {failed} failed");
return failed == 0 ? 0 : 1;
