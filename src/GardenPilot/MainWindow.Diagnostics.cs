using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using GardenPilot.Core;
using System.Numerics;

namespace GardenPilot;

// Diagnostics: the raw readings, a "test without acting" button per bed, and a report to copy and share.
internal sealed partial class MainWindow
{
    private int probeBed;
    private string? probeMessage;
    private string report = "";
    private DateTime reportAt = DateTime.MinValue;

    private void DrawDiagnostics()
    {
        var scale = ImGuiHelpers.GlobalScale;
        if (DateTime.UtcNow - reportAt > TimeSpan.FromSeconds(1)) { report = garden.Game.Report(); reportAt = DateTime.UtcNow; }

        BeginCard("probe");
        CardTitle(FontAwesomeIcon.Vial, L.T("Testar sem agir"));
        ImGui.TextWrapped(L.T("Abre o menu de um canteiro ou vaso ao alcance, lê o título e as opções e fecha com \"Quit\". Não rega, não colhe e não planta nada."));
        var inReach = garden.Nearby.Where(p => garden.Game.InReach(p.Key)).ToList();
        if (inReach.Count == 0) ImGui.TextColored(Muted, L.T("Nada ao alcance. Fique ao lado de um jardim ou de um vaso."));
        foreach (var patch in inReach)
        {
            ImGui.PushID(patch.Key);
            ImGui.AlignTextToFramePadding(); ImGui.TextUnformatted(patch.Label); ImGui.SameLine();
            if (patch.Shape != PatchShape.Flowerpot)
            {
                ImGui.SetNextItemWidth(90 * scale);
                var bed = Math.Clamp(probeBed, 0, (int)patch.Shape - 1) + 1;
                if (ImGui.InputInt(L.T("canteiro") + "###bed", ref bed)) probeBed = Math.Clamp(bed, 1, (int)patch.Shape) - 1;
                ImGui.SameLine();
            }
            ImGui.BeginDisabled(garden.IsBusy);
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Vial, L.T("Testar") + "###probe"))
                probeMessage = garden.Probe(patch.Key, patch.Shape == PatchShape.Flowerpot ? 0 : Math.Clamp(probeBed, 0, (int)patch.Shape - 1));
            ImGui.EndDisabled();
            ImGui.PopID();
        }
        if (probeMessage != null) ImGui.TextColored(Danger, probeMessage);
        if (garden.Game.LastMenuAt is { } at)
        {
            ImGui.Spacing();
            ImGui.TextColored(Gold, L.T("Último menu lido ({0:HH:mm:ss})", at));
            ImGui.TextUnformatted(L.T("Título: {0}", garden.Game.LastMenuHeader ?? "—"));
            foreach (var option in garden.Game.LastMenuOptions) { ImGui.Bullet(); ImGui.SameLine(); ImGui.TextUnformatted(option); }
        }
        EndCard();

        BeginCard("report");
        CardTitle(FontAwesomeIcon.FileAlt, L.T("Relatório"));
        ImGui.TextDisabled(L.T("Leituras brutas do jogo, atualizadas a cada segundo. Não inclui nomes de personagem nem dados de conta."));
        PushPrimaryButton();
        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Copy, L.T("Copiar relatório"))) { ImGui.SetClipboardText(report); probeMessage = null; copiedAt = DateTime.UtcNow; }
        ImGui.PopStyleColor(4);
        if (DateTime.UtcNow - copiedAt < TimeSpan.FromSeconds(3)) { ImGui.SameLine(); ImGui.TextColored(Success, L.T("Copiado.")); }
        ImGui.BeginChild("reportText", new Vector2(CardWidth(), 360 * scale), true);
        ImGui.TextUnformatted(report);
        ImGui.EndChild();
        EndCard();
    }

    private DateTime copiedAt = DateTime.MinValue;
}
