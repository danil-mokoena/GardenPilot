using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using GardenPilot.Core;
using System.Numerics;

namespace GardenPilot;

// Numbered pins over the beds, drawn in the game world. Selecting any crop shows its whole patch;
// "always" shows every patch in view. Colours match the Garden page:
// green healthy or ready, yellow needs care, blue kept as a parent (never harvested), red dead, grey empty.
internal sealed class WorldMarkers(Configuration config, GardenService garden)
{
    private const float PinHeight = 1.5f, MaxDistance = 40f;
    private static readonly Vector4 Green = new(.45f, .85f, .55f, 1);
    private static readonly Vector4 Yellow = new(.98f, .86f, .28f, 1);
    private static readonly Vector4 Blue = new(.40f, .68f, 1f, 1);
    private static readonly Vector4 Red = new(.95f, .40f, .35f, 1);
    private static readonly Vector4 Grey = new(.65f, .70f, .77f, .75f);

    public void Draw()
    {
        if (!config.ShowMarkers || !Services.Client.IsLoggedIn || Services.Objects.LocalPlayer is not { } player) return;
        if (Services.Conditions[Dalamud.Game.ClientState.Conditions.ConditionFlag.WatchingCutscene]) return;
        var pins = garden.Game.Pins;
        if (pins.Count == 0) return;
        var shown = new HashSet<string>(StringComparer.Ordinal);
        if (config.MarkersAlways) foreach (var pin in pins) shown.Add(pin.PatchKey);
        else
        {
            var target = Services.Targets.Target?.GameObjectId;
            if (target != null && pins.FirstOrDefault(p => p.ObjectId == target) is { } chosen) shown.Add(chosen.PatchKey);
            if (garden.Runner.Current is { } job) shown.Add(job.PatchKey);
        }
        if (shown.Count == 0) return;
        var now = DateTime.UtcNow;
        var scale = ImGuiHelpers.GlobalScale;
        var draw = ImGui.GetBackgroundDrawList();
        var working = garden.Runner.Current;
        foreach (var pin in pins.Where(p => shown.Contains(p.PatchKey)).OrderByDescending(p => Vector3.Distance(p.Position, player.Position)))
        {
            if (Vector3.Distance(pin.Position, player.Position) > MaxDistance) continue;
            if (!Services.GameGui.WorldToScreen(pin.Position + new Vector3(0, PinHeight, 0), out var head)) continue;
            if (!Services.GameGui.WorldToScreen(pin.Position + new Vector3(0, .25f, 0), out var foot)) foot = head + new Vector2(0, 30 * scale);
            var record = config.Patches.FirstOrDefault(p => p.Key == pin.PatchKey)?.Beds.FirstOrDefault(b => b.Bed == pin.Bed);
            var color = (record == null ? BedCondition.Empty : GardenClock.Condition(record, now)) switch
            {
                BedCondition.Healthy or BedCondition.Ready => Green,
                BedCondition.NeedsCare => Yellow,
                BedCondition.Kept => Blue,
                BedCondition.Dead => Red,
                _ => Grey,
            };
            var radius = 11 * scale;
            var ring = ImGui.ColorConvertFloat4ToU32(color);
            draw.AddLine(head + new Vector2(0, radius), foot, ring, 1.6f * scale);
            draw.AddCircleFilled(foot, 2.2f * scale, ring, 8);
            draw.AddCircleFilled(head, radius, ImGui.ColorConvertFloat4ToU32(new(.08f, .09f, .10f, .82f)), 24);
            draw.AddCircle(head, radius, ring, 24, 2f * scale);
            if (working != null && working.PatchKey == pin.PatchKey && working.Bed == pin.Bed)
                draw.AddCircle(head, radius + 4 * scale, ImGui.ColorConvertFloat4ToU32(new(1, 1, 1, (float)(.5 + .5 * Math.Sin(ImGui.GetTime() * 6)))), 24, 2f * scale);
            if (record?.Ready == true || (record != null && GardenClock.IsReady(record, now)))
                draw.AddCircle(head, radius - 3 * scale, ring, 24, 1f * scale);
            if (pin.Pot) continue;
            var label = (pin.Bed + 1).ToString();
            draw.AddText(head - ImGui.CalcTextSize(label) / 2, ring, label);
        }
    }
}
