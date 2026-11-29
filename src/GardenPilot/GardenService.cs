using GardenPilot.Core;
using System.Numerics;

namespace GardenPilot;

// Ties the garden together: reads the patches around the player, keeps the journal, runs care and planting,
// walks to the patch when asked by another plugin, and always says what it is doing or waiting for.
internal sealed class GardenService
{
    private readonly Configuration config;
    public GardenGame Game { get; } = new();
    public GardenRunner Runner { get; }
    private readonly Navigation navigation = new();
    private DateTime lastRefresh, lastSave, walkStarted;
    private bool dirty;
    private Vector3? anchor;              // where the player stood when care started; moving away stops it
    private string? walkingTo;            // patch key while walking there
    private string? notice;               // last reason shown when idle
    public readonly List<string> Log = [];

    public GardenService(Configuration config)
    {
        this.config = config;
        Runner = new(Game) { Completed = OnCompleted };
    }

    public bool IsBusy => Runner.Busy || walkingTo != null;

    public string Status => walkingTo != null ? L.T("Indo até o jardim.")
        : Runner.Busy ? Runner.Status
        : notice ?? Runner.Status;

    public IReadOnlyList<PatchView> Nearby => Game.Patches;

    public void Update()
    {
        var now = DateTime.UtcNow;
        if (now - lastRefresh > TimeSpan.FromSeconds(IsBusy ? 0.5 : 1.5))
        {
            lastRefresh = now;
            if (Services.Client.IsLoggedIn)
            {
                Game.Refresh();
                foreach (var view in Game.Patches) { GardenJournal.Observe(config.Patches, view, Game.Territory, now); dirty = true; }
            }
        }
        if (walkingTo != null) Walk(now);
        if (Runner.Busy)
        {
            var player = Services.Objects.LocalPlayer?.Position;
            if (anchor is { } start && player is { } position && Vector3.Distance(start, position) > 3)
            { Runner.Stop(L.T("você se moveu")); Note(L.T("Cuidado interrompido: você se moveu.")); }
            else Runner.Tick();
        }
        if (dirty && now - lastSave > TimeSpan.FromSeconds(10)) { lastSave = now; dirty = false; config.Save(); }
    }

    private void Walk(DateTime now)
    {
        navigation.Update();
        if (navigation.Error is { } error) { navigation.Stop(); walkingTo = null; Note(error); return; }
        if (Game.InReach(walkingTo!))
        {
            navigation.Stop();
            var key = walkingTo!; walkingTo = null;
            StartSweep(Game.Patches.Where(p => p.Key == key || Game.InReach(p.Key)).ToList());
            return;
        }
        if (now - walkStarted > TimeSpan.FromSeconds(60)) { navigation.Stop(); walkingTo = null; Note(L.T("Não consegui chegar ao jardim em 1 minuto.")); }
        else if (!navigation.Moving && now - walkStarted > TimeSpan.FromSeconds(3)) { navigation.Stop(); walkingTo = null; Note(L.T("O caminho até o jardim terminou longe dos canteiros.")); }
    }

    private void Note(string text)
    {
        notice = text;
        Log.Add($"{DateTime.Now:HH:mm} {text}");
        if (Log.Count > 200) Log.RemoveAt(0);
    }

    // Tend and harvest every patch within reach. If none is, walk to the nearest known patch on this map.
    public bool StartCare()
    {
        if (IsBusy) { Note(L.T("Já estou cuidando do jardim.")); return false; }
        if (Game.Blocked is { } blocked) { Note(L.T("Não dá para cuidar agora: {0}.", blocked)); return false; }
        var reach = Game.Patches.Where(p => Game.InReach(p.Key)).ToList();
        if (reach.Count > 0) return StartSweep(reach);
        var known = Game.Patches.FirstOrDefault();
        if (known == null) { Note(L.T("Nenhum jardim por perto. Vá até a sua casa: o GardenPilot reconhece os canteiros ao chegar.")); return false; }
        if (!navigation.Available) { Note(L.T("Fique ao lado do jardim (o módulo de navegação não está disponível para ir até lá).")); return false; }
        try { navigation.Move(new(known.X, known.Y, known.Z)); }
        catch (Exception ex) { Note(ex.Message); return false; }
        walkingTo = known.Key; walkStarted = DateTime.UtcNow;
        Note(L.T("Indo até o jardim."));
        return true;
    }

    // Diagnostics: open one bed's menu, read it and Quit. Never tends, harvests or plants.
    public string? Probe(string key, int bed)
    {
        if (IsBusy) return L.T("Já estou cuidando do jardim.");
        if (Game.Blocked is { } blocked) return L.T("Não dá para cuidar agora: {0}.", blocked);
        var view = Game.Patches.FirstOrDefault(p => p.Key == key);
        if (view == null || !Game.InReach(key)) return L.T("Chegue perto dele primeiro.");
        anchor = Services.Objects.LocalPlayer?.Position;
        notice = null;
        Runner.Start([new BedJob(key, bed, JobKind.Probe, PatchNumber: view.PatchNumber)]);
        return null;
    }

    // Care for one patch or flowerpot that is in reach (e.g. to apply a colour right away).
    public string? CareFor(string key)
    {
        if (IsBusy) return L.T("Já estou cuidando do jardim.");
        if (Game.Blocked is { } blocked) return L.T("Não dá para cuidar agora: {0}.", blocked);
        var view = Game.Patches.FirstOrDefault(p => p.Key == key);
        if (view == null || !Game.InReach(key)) return L.T("Chegue perto dele primeiro.");
        return StartSweep([view]) ? null : notice;
    }

    private bool StartSweep(List<PatchView> patches)
    {
        var jobs = patches.SelectMany(p => CarePlan.Sweep(p, config.Patches.FirstOrDefault(r => r.Key == p.Key), Game.ItemCount, config.ReplantAfterHarvest, config.FertilizeOnCare, config.ReplantForYield, config.HarvestOnCare)).ToList();
        if (jobs.Count == 0) { Note(L.T("Nada para cuidar: os canteiros estão vazios.")); return false; }
        anchor = Services.Objects.LocalPlayer?.Position;
        notice = null;
        Runner.Start(jobs);
        return true;
    }

    // Plant one cross of the plan on the nearest deluxe patch in reach.
    public string? PlantStep(CrossStep step)
    {
        if (IsBusy) return L.T("Já estou cuidando do jardim.");
        if (Game.Blocked is { } blocked) return L.T("Não dá para plantar agora: {0}.", blocked);
        var patch = Game.Patches.FirstOrDefault(p => Game.InReach(p.Key) && p.Shape == PatchShape.Deluxe);
        if (patch == null) return L.T("Fique ao lado de um jardim Deluxe (8 canteiros) para plantar.");
        var (jobs, reason) = CarePlan.Cross(patch, step, Game.ItemCount);
        if (reason != null) return reason;
        if (jobs.Count == 0) return L.T("Este passo já está plantado neste jardim.");
        anchor = Services.Objects.LocalPlayer?.Position;
        notice = null;
        Runner.Start(jobs);
        return null;
    }

    public void Stop(string reason)
    {
        if (walkingTo != null) { navigation.Stop(); walkingTo = null; }
        Runner.Stop(reason);
        Note(L.T("Parado: {0}", reason));
    }

    private void OnCompleted(JobResult result)
    {
        var record = config.Patches.FirstOrDefault(p => p.Key == result.Job.PatchKey);
        var bed = record?.Bed(result.Job.Bed);
        var now = DateTime.UtcNow;
        if (bed != null && result.Success)
        {
            switch (result.Action)
            {
                case MenuKind.Tend: GardenJournal.Tended(bed, now); break;
                case MenuKind.Harvest: GardenJournal.Harvested(bed); break;
                case MenuKind.PlantSeeds: GardenJournal.Planted(bed, result.Job.Seed!, now, result.Job.ExpectedCross); break;
                case MenuKind.Fertilize when result.Reason == null && Flowers.Pomaces.Contains(result.Job.Item):
                    if (!bed.Pomace.Contains(result.Job.Item)) bed.Pomace.Add(result.Job.Item);
                    break;
            }
            dirty = true;
        }
        var what = result.Action switch
        {
            MenuKind.Tend => L.T("cuidado"), MenuKind.Harvest => L.T("colhido"), MenuKind.PlantSeeds => L.T("plantado"),
            MenuKind.Fertilize => result.Reason ?? L.T("fertilizado"), _ => L.T("sem ação"),
        };
        Note(result.Success ? L.T("Canteiro {0}: {1}.", result.Job.Bed + 1, what) : L.T("Canteiro {0}: {1}", result.Job.Bed + 1, result.Reason ?? "?"));
    }

    // ---- summaries (window and IPC) ----

    public DateTime? NextDeadline => GardenClock.NextDeadline(config.Patches, DateTime.UtcNow);
    public int ReadyCount => GardenClock.ReadyCount(config.Patches, DateTime.UtcNow);

    public string Summary
    {
        get
        {
            var now = DateTime.UtcNow;
            var planted = config.Patches.Sum(p => p.Beds.Count(b => b.Crop != null));
            if (config.Patches.Count == 0) return L.T("Nenhum jardim visto ainda");
            var ready = ReadyCount;
            var next = NextDeadline;
            var parts = new List<string> { L.T("{0} canteiro(s) plantado(s)", planted) };
            if (ready > 0) parts.Add(L.T("{0} pronta(s)", ready));
            else if (next is { } deadline) parts.Add(L.T("cuidar em {0}", Format(deadline - now)));
            return string.Join(" · ", parts);
        }
    }

    public static string Format(TimeSpan span)
    {
        if (span <= TimeSpan.Zero) return L.T("agora");
        return span.TotalHours >= 24 ? L.T("{0} d {1} h", (int)span.TotalDays, span.Hours)
            : span.TotalMinutes >= 60 ? L.T("{0} h {1} min", (int)span.TotalHours, span.Minutes) : L.T("{0} min", Math.Max(1, (int)span.TotalMinutes));
    }

    public void Dispose() { navigation.Stop(); Runner.Stop(L.T("plugin descarregado")); if (dirty) config.Save(); }
}
