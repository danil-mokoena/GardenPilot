using Dalamud.Plugin.Ipc;

namespace GardenPilot;

// Contract for FatePilot (and anyone else). Bump ApiVersion whenever a name or a meaning changes.
//   GardenPilot.ApiVersion   -> int        contract version (1)
//   GardenPilot.NextDeadline -> DateTime?  UTC time the garden next needs care; now when a harvest is ready; null = nothing known
//   GardenPilot.ReadyCount   -> int        harvests ready
//   GardenPilot.Summary      -> string     short text for another plugin's panel
//   GardenPilot.StartCare    -> bool       tend/harvest now; walks to the patch with vnavmesh when on the same map
//   GardenPilot.IsBusy       -> bool       walking to the patch or working
//   GardenPilot.Status       -> string     what it is doing or waiting for
//   GardenPilot.Stop         -> (action)   stop at once (e.g. after a caller's timeout)
internal sealed class Ipc : IDisposable
{
    public const int ApiVersion = 1;
    private readonly ICallGateProvider<int> apiVersion;
    private readonly ICallGateProvider<DateTime?> nextDeadline;
    private readonly ICallGateProvider<int> readyCount;
    private readonly ICallGateProvider<string> summary;
    private readonly ICallGateProvider<bool> startCare;
    private readonly ICallGateProvider<bool> isBusy;
    private readonly ICallGateProvider<string> status;
    private readonly ICallGateProvider<object> stop;

    public Ipc(GardenService garden)
    {
        var pi = Services.Plugin;
        apiVersion = pi.GetIpcProvider<int>("GardenPilot.ApiVersion");
        nextDeadline = pi.GetIpcProvider<DateTime?>("GardenPilot.NextDeadline");
        readyCount = pi.GetIpcProvider<int>("GardenPilot.ReadyCount");
        summary = pi.GetIpcProvider<string>("GardenPilot.Summary");
        startCare = pi.GetIpcProvider<bool>("GardenPilot.StartCare");
        isBusy = pi.GetIpcProvider<bool>("GardenPilot.IsBusy");
        status = pi.GetIpcProvider<string>("GardenPilot.Status");
        stop = pi.GetIpcProvider<object>("GardenPilot.Stop");
        apiVersion.RegisterFunc(() => ApiVersion);
        nextDeadline.RegisterFunc(() => garden.NextDeadline);
        readyCount.RegisterFunc(() => garden.ReadyCount);
        summary.RegisterFunc(() => garden.Summary);
        startCare.RegisterFunc(garden.StartCare);
        isBusy.RegisterFunc(() => garden.IsBusy);
        status.RegisterFunc(() => garden.Status);
        stop.RegisterAction(() => garden.Stop("FatePilot"));
    }

    public void Dispose()
    {
        apiVersion.UnregisterFunc(); nextDeadline.UnregisterFunc(); readyCount.UnregisterFunc(); summary.UnregisterFunc();
        startCare.UnregisterFunc(); isBusy.UnregisterFunc(); status.UnregisterFunc(); stop.UnregisterAction();
    }
}
