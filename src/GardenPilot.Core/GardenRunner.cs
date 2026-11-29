namespace GardenPilot.Core;

// Options a bed's menu can show (classified by the plugin from the client's own gardening texts).
public enum MenuKind { Unknown, Quit, PlantSeeds, Fertilize, Tend, Remove, Harvest }

// The game as the runner sees it. The plugin implements it on top of the client; tests use a fake.
public interface IGardenGame
{
    DateTime Now { get; }
    string? Blocked { get; }                       // why acting is unsafe right now (null = fine)
    bool InReach(string patchKey);
    bool Interact(string patchKey, int bed);
    bool MenuOpen { get; }
    IReadOnlyList<MenuKind> MenuOptions { get; }
    IReadOnlyList<int> MenuHeaderNumbers { get; }  // numbers in the menu title ("2nd Bed, 1st Patch" → 2, 1)
    void Choose(int index);
    bool TalkOpen { get; }
    void AdvanceTalk();
    bool YesNoOpen { get; }
    void AnswerYesNo(bool yes);
    bool PlantWindowOpen { get; }
    string? FillPlantWindow(uint seedItem, uint soilItem);   // null = filled and confirmed, else the reason
    void ClosePlantWindow();
    bool FertilizeMode { get; }                    // the game waits for a fertilizer after "Fertilize Crop"
    string? UseFertilizer(uint itemId);            // null = applied (as from the item's own menu), else the reason
    IReadOnlyList<BedSlot>? Read(string patchKey);
    int ItemCount(uint itemId);
}

public enum JobKind { Care, Plant, Fertilize, Probe }  // Probe: open the menu, read it, Quit — never acts

// One bed to visit. Care = harvest if ready (unless kept), else tend. Plant = sow Seed with Soil in an empty bed.
// Replant: after a successful harvest, sow ReplantSeed with ReplantSoil in the same bed right away.
public sealed record BedJob(string PatchKey, int Bed, JobKind Kind, string? Seed = null, uint Soil = 0, bool Harvest = true, string? ExpectedCross = null, int PatchNumber = 0,
    string? ReplantSeed = null, uint ReplantSoil = 0, uint Item = 0);

public sealed record JobResult(BedJob Job, MenuKind Action, bool Success, string? Reason);

public static class MenuDecision
{
    public static MenuKind Want(BedJob job, IReadOnlyList<MenuKind> options) => job.Kind switch
    {
        JobKind.Probe => MenuKind.Quit,
        JobKind.Plant => options.Contains(MenuKind.PlantSeeds) ? MenuKind.PlantSeeds : MenuKind.Quit,
        JobKind.Fertilize => options.Contains(MenuKind.Fertilize) && !options.Contains(MenuKind.Harvest) ? MenuKind.Fertilize : MenuKind.Quit,
        _ when job.Harvest && options.Contains(MenuKind.Harvest) => MenuKind.Harvest,
        _ when options.Contains(MenuKind.Tend) => MenuKind.Tend,
        _ => MenuKind.Quit,
    };
}

// Works through a queue of bed jobs one step per tick, like a person would: open the bed, pick one menu
// option, confirm, close, check the result. Every wait has a timeout and the status always says what it waits for.
public sealed class GardenRunner(IGardenGame game)
{
    private enum Phase { Open, Menu, Confirm, Plant, Fertilize, Close, Verify }
    private readonly Queue<BedJob> queue = new();
    private readonly List<JobResult> results = [];
    private BedJob? job;
    private Phase phase;
    private MenuKind action;
    private DateTime phaseStart, lastPoke = DateTime.MinValue, blockedSince = DateTime.MinValue;
    private int attempts, fertilizerBefore;
    public const uint FishMeal = 7767;
    public static uint Fertilizer(BedJob job) => job.Item == 0 ? FishMeal : job.Item;

    public static readonly TimeSpan MenuTimeout = TimeSpan.FromSeconds(6), StepTimeout = TimeSpan.FromSeconds(10),
        BlockedTimeout = TimeSpan.FromSeconds(20), Pace = TimeSpan.FromMilliseconds(600);

    public bool Busy => job != null || queue.Count > 0;
    public string Status { get; private set; } = L.T("Parado.");
    public string? StopReason { get; private set; }
    public IReadOnlyList<JobResult> Results => results;
    public int Remaining => queue.Count + (job == null ? 0 : 1);
    public BedJob? Current => job;
    public Action<JobResult>? Completed { get; set; }

    public void Start(IEnumerable<BedJob> jobs)
    {
        Stop(null);
        foreach (var j in jobs) queue.Enqueue(j);
        results.Clear();
        StopReason = null;
        Status = queue.Count == 0 ? L.T("Nada a fazer neste jardim.") : L.T("Iniciando: {0} canteiro(s).", queue.Count);
    }

    public void Stop(string? reason)
    {
        var was = Busy;
        queue.Clear(); job = null;
        if (reason != null && was) { StopReason = reason; Status = L.T("Interrompido: {0}", reason); }
    }

    private void Enter(Phase next) { phase = next; phaseStart = game.Now; }
    private TimeSpan InPhase => game.Now - phaseStart;
    private bool Paced() { if (game.Now - lastPoke < Pace) return false; lastPoke = game.Now; return true; }
    private bool AnyDialog => game.MenuOpen || game.TalkOpen || game.YesNoOpen || game.PlantWindowOpen;

    private void Finish(bool success, string? reason)
    {
        var result = new JobResult(job!, action, success, reason);
        results.Add(result);
        Completed?.Invoke(result);
        if (success && action == MenuKind.Harvest && job!.ReplantSeed != null)
        {
            var rest = queue.ToList();
            queue.Clear();
            queue.Enqueue(new(job.PatchKey, job.Bed, JobKind.Plant, job.ReplantSeed, job.ReplantSoil, PatchNumber: job.PatchNumber));
            foreach (var r in rest) queue.Enqueue(r);
        }
        job = null;
        if (queue.Count == 0)
        {
            var ok = results.Count(r => r.Success);
            Status = results.All(r => r.Success) ? L.T("Concluído: {0} canteiro(s) cuidados.", ok)
                : L.T("Concluído com avisos: {0} de {1} canteiro(s). Veja o registro.", ok, results.Count);
        }
    }

    public void Tick()
    {
        if (job == null)
        {
            if (queue.Count == 0) return;
            job = queue.Dequeue(); attempts = 0; action = MenuKind.Unknown;
            Enter(Phase.Open);
        }
        var bedLabel = L.T("canteiro {0}", job.Bed + 1);
        if (game.Blocked is { } blocked)
        {
            if (blockedSince == DateTime.MinValue) blockedSince = game.Now;
            Status = L.T("Aguardando ({0}): {1}", bedLabel, blocked);
            if (game.Now - blockedSince > BlockedTimeout) Stop(blocked);
            return;
        }
        blockedSince = DateTime.MinValue;
        switch (phase)
        {
            case Phase.Open:
                if (!game.InReach(job.PatchKey)) { Stop(L.T("Fique ao lado do jardim: o canteiro está fora de alcance.")); return; }
                if (AnyDialog)
                {
                    Status = L.T("Aguardando fechar a janela aberta antes do {0}.", bedLabel);
                    if (InPhase > StepTimeout) Stop(L.T("Há uma janela do jogo aberta que não é do GardenPilot."));
                    return;
                }
                if (!Paced()) return;
                if (!game.Interact(job.PatchKey, job.Bed)) { Finish(false, L.T("Canteiro não encontrado.")); return; }
                attempts++;
                Status = L.T("Abrindo o {0}.", bedLabel);
                Enter(Phase.Menu);
                return;

            case Phase.Menu:
                if (game.TalkOpen && !game.MenuOpen) { if (Paced()) game.AdvanceTalk(); Status = L.T("Lendo o {0}.", bedLabel); return; }
                if (!game.MenuOpen)
                {
                    if (InPhase < MenuTimeout) { Status = L.T("Aguardando o menu do {0}.", bedLabel); return; }
                    if (attempts < 3) { Enter(Phase.Open); return; }
                    Finish(false, L.T("O menu do canteiro não abriu.")); return;
                }
                if (!Paced()) return;
                var options = game.MenuOptions;
                var quit = IndexOf(options, MenuKind.Quit);
                var header = game.MenuHeaderNumbers;
                if (job.Kind != JobKind.Probe && !HeaderMatches(header, job))
                {
                    // The game object for this bed was a guess; the plugin learns the real one from the title. Retry, then give up.
                    if (quit >= 0) game.Choose(quit);
                    action = MenuKind.Quit; Enter(Phase.Close);
                    if (attempts < 3) reopenAfterClose = true;
                    else StopAfterClose = L.T("O menu aberto é de outro canteiro (esperado o {0}).", job.Bed + 1);
                    return;
                }
                action = MenuDecision.Want(job, options);
                var index = IndexOf(options, action);
                if (index < 0) { Status = L.T("Menu do {0} sem opções reconhecidas.", bedLabel); if (InPhase > StepTimeout) Finish(false, L.T("Opções do menu não reconhecidas.")); return; }
                if (action == MenuKind.PlantSeeds && (job.Seed == null || CrossData.Seed(job.Seed) is not { SeedItemId: > 0 }))
                { if (quit >= 0) game.Choose(quit); action = MenuKind.Quit; failAfterClose = L.T("Semente desconhecida."); Enter(Phase.Close); return; }
                game.Choose(index);
                Status = action switch
                {
                    MenuKind.Harvest => L.T("Colhendo o {0}.", bedLabel),
                    MenuKind.Tend => L.T("Cuidando do {0}.", bedLabel),
                    MenuKind.PlantSeeds => L.T("Plantando no {0}.", bedLabel),
                    MenuKind.Fertilize => L.T("Fertilizando o {0}.", bedLabel),
                    _ => L.T("Nada a fazer no {0}.", bedLabel),
                };
                Enter(action switch { MenuKind.Harvest => Phase.Confirm, MenuKind.PlantSeeds => Phase.Plant, MenuKind.Fertilize => Phase.Fertilize, _ => Phase.Close });
                return;

            case Phase.Confirm:
                if (game.YesNoOpen) { if (Paced()) { game.AnswerYesNo(true); Enter(Phase.Close); } return; }
                if (InPhase > StepTimeout) Enter(Phase.Close);
                return;

            case Phase.Plant:
                if (game.PlantWindowOpen)
                {
                    if (!Paced()) return;
                    var seed = CrossData.Seed(job.Seed!)!;
                    var error = game.ItemCount(seed.SeedItemId) <= 0 ? L.T("Sem sementes de {0} na bolsa.", seed.Name) : game.FillPlantWindow(seed.SeedItemId, job.Soil);
                    if (error != null) { game.ClosePlantWindow(); failAfterClose = error; action = MenuKind.Quit; Enter(Phase.Close); return; }
                    Enter(Phase.Confirm);
                    return;
                }
                if (InPhase > StepTimeout) Finish(false, L.T("A janela de plantio não abriu."));
                return;

            case Phase.Fertilize:
                if (game.FertilizeMode)
                {
                    if (!Paced()) return;
                    fertilizerBefore = game.ItemCount(Fertilizer(job));
                    if (fertilizerBefore <= 0) { failAfterClose = job.Item == 0 ? L.T("Sem Fish Meal na bolsa.") : L.T("Sem esse pomace na bolsa."); Enter(Phase.Close); return; }
                    if (game.UseFertilizer(Fertilizer(job)) is { } refused) { failAfterClose = refused; Enter(Phase.Close); return; }
                    Enter(Phase.Close);
                    return;
                }
                if (InPhase > MenuTimeout) { failAfterClose = L.T("O jogo não entrou no modo de fertilizar."); Enter(Phase.Close); }
                return;

            case Phase.Close:
                if (game.TalkOpen) { if (Paced()) game.AdvanceTalk(); return; }
                if (game.YesNoOpen && action == MenuKind.Quit) { if (Paced()) game.AnswerYesNo(false); return; }
                if (game.YesNoOpen && action == MenuKind.Fertilize) { if (Paced()) game.AnswerYesNo(true); return; }
                if (AnyDialog) { if (InPhase > StepTimeout) Stop(L.T("Uma janela do jardim ficou aberta.")); return; }
                if (StopAfterClose is { } reason) { StopAfterClose = null; Finish(false, reason); Stop(reason); return; }
                if (failAfterClose is { } failure) { failAfterClose = null; Finish(false, failure); return; }
                if (reopenAfterClose) { reopenAfterClose = false; action = MenuKind.Unknown; Enter(Phase.Open); return; }
                Enter(Phase.Verify);
                return;

            case Phase.Verify:
                var slot = game.Read(job.PatchKey)?.FirstOrDefault(s => s.Bed == job.Bed);
                var verified = action switch
                {
                    MenuKind.PlantSeeds => slot != null && slot.Crop == job.Seed,
                    MenuKind.Harvest => slot != null && !slot.Mature,
                    MenuKind.Fertilize => game.ItemCount(Fertilizer(job)) < fertilizerBefore,
                    _ => true,
                };
                // The game refuses a second dose within its own cooldown; that is not an error.
                if (!verified && action == MenuKind.Fertilize && InPhase > TimeSpan.FromSeconds(4)) { Finish(true, L.T("O jogo não aceitou o fertilizante (já fertilizado há pouco?).")); return; }
                if (verified) { Finish(action != MenuKind.Quit || job.Kind is JobKind.Care or JobKind.Probe, job.Kind == JobKind.Probe ? L.T("Teste concluído: menu lido e fechado sem agir.") : action == MenuKind.Quit ? L.T("Nada a fazer.") : null); return; }
                if (InPhase > TimeSpan.FromSeconds(4))
                    Finish(false, action == MenuKind.PlantSeeds ? L.T("O plantio não apareceu no canteiro.") : L.T("A colheita não foi confirmada."));
                return;
        }
    }

    private string? StopAfterClose, failAfterClose;
    private bool reopenAfterClose;

    // The menu title names the bed and the patch ("2nd Bed, 1st Patch"); the word order depends on the
    // language, so both numbers are compared as a set. No numbers at all = nothing to check.
    public static bool HeaderMatches(IReadOnlyList<int> header, BedJob job)
    {
        if (header.Count == 0) return true;
        if (!header.Contains(job.Bed + 1)) return false;
        if (job.PatchNumber <= 0 || header.Count < 2) return true;
        return header.Order().SequenceEqual(new[] { job.Bed + 1, job.PatchNumber }.Order());
    }

    private static int IndexOf(IReadOnlyList<MenuKind> options, MenuKind kind)
    {
        for (var i = 0; i < options.Count; i++) if (options[i] == kind) return i;
        return -1;
    }
}

// Turns what the player wants into bed jobs.
public static class CarePlan
{
    // Visit every planted bed: harvest what is ready (unless kept as a parent), tend the rest. With replant,
    // a harvested bed is sown again with the same seed while the bags hold seeds and topsoil for it
    // (Thanalan first: it is the one that helps intercrossing).
    // harvest = false (the plugin's default since 0.7.1): ripe crops are left in the ground, only tended.
    public static List<BedJob> Sweep(PatchView view, PatchRecord? record, Func<uint, int>? held = null, bool replant = true, bool fertilize = false, bool preferYield = false, bool harvestAllowed = true)
    {
        var fishMeal = fertilize && held != null ? held(GardenRunner.FishMeal) : 0;
        var seedsLeft = new Dictionary<uint, int>();
        var soilLeft = held == null ? [] : CrossData.AllSoils.ToDictionary(s => s, s => held(s));
        var jobs = new List<BedJob>();
        foreach (var slot in view.Slots.Where(s => !s.Empty))
        {
            var harvest = harvestAllowed && record?.Beds.FirstOrDefault(b => b.Bed == slot.Bed)?.KeepUnharvested != true;
            string? again = null; uint soil = 0;
            if (held != null && replant && harvest && slot.Mature && slot.Crop is { } crop && CrossData.Seed(crop) is { SeedItemId: > 0 } seed)
            {
                var left = seedsLeft.TryGetValue(seed.SeedItemId, out var n) ? n : held(seed.SeedItemId);
                // Pots never cross, so they take yield soil; beds take crossing soil unless yield is preferred
                // (and the crop actually gains from Shroud).
                var order = view.Shape == PatchShape.Flowerpot || (preferYield && !CrossData.NoShroudBonus.Contains(crop)) ? CrossData.YieldSoils : CrossData.AllSoils;
                soil = order.FirstOrDefault(s => soilLeft.GetValueOrDefault(s) > 0);
                if (left > 0 && soil != 0) { again = crop; seedsLeft[seed.SeedItemId] = left - 1; soilLeft[soil]--; }
                else soil = 0;
            }
            jobs.Add(new(view.Key, slot.Bed, JobKind.Care, Harvest: harvest, PatchNumber: view.PatchNumber, ReplantSeed: again, ReplantSoil: soil));
            // Flowerpots: the pomace still missing for the chosen colour comes first (one dose per visit).
            var bed = record?.Beds.FirstOrDefault(b => b.Bed == slot.Bed);
            var dye = !slot.Mature && view.Shape == PatchShape.Flowerpot && bed != null && held != null
                ? Flowers.Missing(bed.TargetColor, bed.Pomace).FirstOrDefault(p => held(p) > 0) : 0;
            if (dye != 0) { jobs.Add(new(view.Key, slot.Bed, JobKind.Fertilize, PatchNumber: view.PatchNumber, Item: dye)); continue; }
            // Fish Meal only helps crops still growing (about 1% of the remaining time per dose).
            if (!slot.Mature && fishMeal-- > 0) jobs.Add(new(view.Key, slot.Bed, JobKind.Fertilize, PatchNumber: view.PatchNumber));
        }
        return jobs;
    }

    // Plant one cross of a plan on a deluxe patch: A on the corners, B on the edges, clockwise.
    // Beds already holding the right seed are kept; a bed holding anything else blocks the step.
    public static (List<BedJob> Jobs, string? Reason) Cross(PatchView view, CrossStep step, Func<uint, int> held)
    {
        if (view.Shape != PatchShape.Deluxe) return ([], L.T("O plano de cruzamento usa canteiros Deluxe (8 canteiros)."));
        var soil = CrossData.CrossSoils.FirstOrDefault(s => held(s) > 0);
        var jobs = new List<BedJob>();
        var need = new Dictionary<string, int>();
        foreach (var planting in BedLayout.TwoParent(step.A, step.B))
        {
            var slot = view.Slots.FirstOrDefault(s => s.Bed == planting.Bed);
            if (slot is { Empty: false })
            {
                if (slot.Crop == planting.Seed) continue;
                return ([], L.T("O canteiro {0} já tem {1}. Colha ou remova antes de plantar este passo.", planting.Bed + 1, slot.Crop ?? "?"));
            }
            need[planting.Seed] = need.GetValueOrDefault(planting.Seed) + 1;
            jobs.Add(new(view.Key, planting.Bed, JobKind.Plant, planting.Seed, soil, ExpectedCross: planting.Step == 1 ? null : step.Result, PatchNumber: view.PatchNumber));
        }
        foreach (var (seed, count) in need)
        {
            var item = CrossData.Seed(seed)?.SeedItemId ?? 0;
            if (held(item) < count) return ([], L.T("Faltam sementes: {0} (precisa de {1}, tem {2}).", seed, count, held(item)));
        }
        if (jobs.Count > 0 && soil == 0) return ([], L.T("Sem terra Thanalan na bolsa (aumenta a chance de cruzar). Compre Grade 3 Thanalan Topsoil."));
        return (jobs, null);
    }
}
