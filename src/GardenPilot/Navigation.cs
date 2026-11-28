using GardenPilot.Core;
using System.Numerics;

namespace GardenPilot;

// Walking to the garden patch through the navigation module (vnavmesh), same contract FatePilot uses.
// Optional: without it, the player stands at the patch and GardenPilot does the rest.
internal sealed class Navigation
{
    private const string IsReadyId = "vnavmesh.Nav.IsReady", PathfindId = "vnavmesh.Nav.PathfindCancelable",
        IsRunningId = "vnavmesh.Path.IsRunning", MoveToId = "vnavmesh.Path.MoveTo", StopId = "vnavmesh.Path.Stop",
        NearestId = "vnavmesh.Query.Mesh.NearestPointReachable";
    private readonly Dalamud.Plugin.IDalamudPluginInterface pi = Services.Plugin;
    private Task<List<Vector3>>? pending;
    private CancellationTokenSource? cancellation;
    private bool ownsPath;
    public string? Error { get; private set; }

    public bool Available
    {
        get { try { return pi.GetIpcSubscriber<bool>(IsReadyId).InvokeFunc(); } catch (Exception) { return false; } }
    }

    public bool Moving
    {
        get { try { return pending != null || (ownsPath && pi.GetIpcSubscriber<bool>(IsRunningId).InvokeFunc()); } catch (Exception) { return false; } }
    }

    public void Move(Vector3 destination)
    {
        Stop();
        var start = Services.Objects.LocalPlayer?.Position ?? throw new InvalidOperationException(L.T("personagem indisponível"));
        var ground = pi.GetIpcSubscriber<Vector3, float, float, Vector3?>(NearestId).InvokeFunc(destination, 3, 3) ?? destination;
        cancellation = new();
        pending = pi.GetIpcSubscriber<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>>(PathfindId).InvokeFunc(start, ground, false, cancellation.Token);
    }

    public void Update()
    {
        if (pending is not { IsCompleted: true } task) return;
        pending = null;
        cancellation?.Dispose(); cancellation = null;
        try
        {
            var path = task.GetAwaiter().GetResult();
            if (path.Count == 0) throw new InvalidOperationException(L.T("O módulo de navegação não achou um caminho até o jardim."));
            ownsPath = true;
            pi.GetIpcSubscriber<List<Vector3>, bool, object>(MoveToId).InvokeAction(path, false);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Error = ex.Message; }
    }

    public void Stop()
    {
        var abandoned = pending;
        pending = null;
        cancellation?.Cancel(); cancellation?.Dispose(); cancellation = null;
        if (abandoned != null) _ = abandoned.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
        Error = null;
        if (!ownsPath) return;
        try { pi.GetIpcSubscriber<object>(StopId).InvokeAction(); } catch (Exception) { }
        ownsPath = false;
    }
}
