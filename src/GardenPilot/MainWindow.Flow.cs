using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using GardenPilot.Core;
using System.Numerics;

namespace GardenPilot;

// The plan as an infographic: generations as columns, seeds as round icons, crosses as curved arrows that
// meet at the seed they produce. Below it, a timeline of how many days each cross takes.
internal sealed partial class MainWindow
{
    private void DrawFlow(CrossPlan plan)
    {
        var scale = ImGuiHelpers.GlobalScale;
        BeginCard("flow");
        CardTitle(FontAwesomeIcon.ProjectDiagram, L.T("Caminho até {0}", seeds.Name(plan.Target)));
        var columns = plan.Generations + 1;
        // Column 0: starting seeds; column g: what generation g produces.
        var nodes = new Dictionary<string, Vector2>();
        var byColumn = new List<List<string>> { plan.SourceSeeds.ToList() };
        for (var g = 1; g < columns; g++) byColumn.Add(plan.Steps.Where(s => s.Generation == g).Select(s => s.Result).ToList());
        var rows = byColumn.Max(c => c.Count);
        var radius = 24 * scale;
        var rowHeight = 86 * scale;
        var width = CardWidth();
        var height = Math.Max(1, rows) * rowHeight + 28 * scale;
        var origin = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(width, height));
        var draw = ImGui.GetWindowDrawList();
        var columnWidth = width / columns;
        for (var c = 0; c < columns; c++)
        {
            var header = c == 0 ? L.T("Sementes de partida") : L.T("Geração {0}", c);
            var hs = ImGui.CalcTextSize(header);
            draw.AddText(new Vector2(origin.X + columnWidth * (c + .5f) - hs.X / 2, origin.Y), U32(Muted), header);
            var list = byColumn[c];
            var top = origin.Y + 28 * scale + (rows - list.Count) * rowHeight / 2;
            for (var r = 0; r < list.Count; r++)
                nodes[list[r]] = new Vector2(origin.X + columnWidth * (c + .5f), top + rowHeight * r + radius + 4 * scale);
        }
        // Arrows first, so the seed icons sit on top of them.
        foreach (var step in plan.Steps)
        {
            if (!nodes.TryGetValue(step.Result, out var to)) continue;
            foreach (var parent in new[] { step.A, step.B })
            {
                if (!nodes.TryGetValue(parent, out var from)) continue;
                var start = from + new Vector2(radius + 2 * scale, 0);
                var end = to - new Vector2(radius + 6 * scale, 0);
                var bend = (end.X - start.X) * .5f;
                var color = U32((step.Result == plan.Target ? Gold : Healthy) with { W = .55f });
                draw.AddBezierCubic(start, start + new Vector2(bend, 0), end - new Vector2(bend, 0), end, color, 2.2f * scale);
                // Arrow head.
                draw.AddTriangleFilled(end + new Vector2(6 * scale, 0), end + new Vector2(-2 * scale, -5 * scale), end + new Vector2(-2 * scale, 5 * scale), color);
            }
        }
        foreach (var (key, center) in nodes)
        {
            var step = plan.Steps.FirstOrDefault(s => s.Result == key);
            var isTarget = key == plan.Target;
            var ring = isTarget ? Gold : step == null ? Muted : Healthy;
            var r = isTarget ? radius * 1.2f : radius;
            if (isTarget) draw.AddCircleFilled(center, r + 7 * scale, U32(Gold with { W = .12f + .06f * (float)Math.Sin(ImGui.GetTime() * 2) }), 40);
            draw.AddCircleFilled(center, r, U32(theme.Child), 40);
            var icon = seeds.Get(key).CropIcon;
            if (icon != 0 && Services.Textures.TryGetFromGameIcon(new GameIconLookup(icon), out var shared) && shared != null && shared.TryGetWrap(out var tex, out _))
                draw.AddImageRounded(tex.Handle, center - new Vector2(r * .72f), center + new Vector2(r * .72f), Vector2.Zero, Vector2.One, uint.MaxValue, r);
            draw.AddCircle(center, r, U32(ring), 40, (isTarget ? 3f : 2f) * scale);
            var name = seeds.Name(key);
            var max = columnWidth - 12 * scale;
            while (name.Length > 4 && ImGui.CalcTextSize(name).X > max) name = name[..^2] + "…";
            var ns = ImGui.CalcTextSize(name);
            draw.AddText(new Vector2(center.X - ns.X / 2, center.Y + r + 4 * scale), U32(isTarget ? Gold : new Vector4(.88f, .88f, .86f, 1)), name);
            if (step != null)
            {
                // Badge: efficiency and, when the pair has two results, a red dot.
                var badge = step.Efficiency > 0 ? step.Efficiency + "%" : "";
                if (badge.Length > 0)
                {
                    var bs = ImGui.CalcTextSize(badge);
                    var bp = center + new Vector2(r * .55f, -r - 4 * scale);
                    draw.AddRectFilled(bp - new Vector2(3, 1) * scale, bp + bs + new Vector2(3, 1) * scale, U32(theme.Window with { W = .95f }), 6 * scale);
                    draw.AddText(bp, U32(Muted), badge);
                }
                if (step.Ambiguous) draw.AddCircleFilled(center + new Vector2(-r * .75f, -r * .75f), 5 * scale, U32(Danger), 12);
            }
            ImGui.SetCursorScreenPos(center - new Vector2(r));
            ImGui.InvisibleButton("node" + key, new Vector2(r * 2));
            if (ImGui.IsItemHovered()) NodeTooltip(key, step);
            if (step != null && ImGui.IsItemClicked()) selectedStep = plan.Steps.ToList().IndexOf(step);
        }
        ImGui.SetCursorScreenPos(origin + new Vector2(0, height));
        ImGui.TextDisabled(L.T("Passe o mouse num círculo para ver os detalhes; clique num resultado para ver o canteiro. Ponto vermelho: o par pode dar outra semente."));
        EndCard();
    }

    private void NodeTooltip(string key, CrossStep? step)
    {
        ImGui.BeginTooltip();
        SeedLabel(key, 24);
        var data = CrossData.Seed(key);
        if (data != null) ImGui.TextDisabled(L.T("{0} · cresce em {1} dias · murcha em {2}", data.Type, data.GrowDays.ToString("0.##"), data.WiltHours is { } w ? w + " h" : "—"));
        if (step == null)
        {
            ImGui.TextDisabled(data?.Source ?? "");
            ImGui.TextColored(Held(key) >= SeedsPerParent ? Success : Muted, L.T("{0} na bolsa", Held(key)));
        }
        else
        {
            ImGui.TextUnformatted(L.T("{0} + {1}", seeds.Name(step.A), seeds.Name(step.B)));
            ImGui.TextDisabled(L.T("{0} dias até a primeira colheita · eficiência {1}%", step.Days.ToString("0.#"), step.Efficiency));
            if (step.Ambiguous) ImGui.TextColored(Danger, L.T("ou {0}", string.Join(", ", step.OtherResults.Select(seeds.Name))));
        }
        ImGui.EndTooltip();
    }

    // Gantt-style bars: each cross starts when its parents are ready and lasts until its first harvest.
    private void DrawTimeline(CrossPlan plan)
    {
        var scale = ImGuiHelpers.GlobalScale;
        BeginCard("timeline");
        CardTitle(FontAwesomeIcon.CalendarAlt, L.T("Linha do tempo (dias)"));
        var start = new Dictionary<string, double>();
        var end = new Dictionary<string, double>();
        var sized = CrossSizing.Size(plan, config.WantedSeeds, PlanChance().Chance).ToDictionary(s => s.Step);
        foreach (var step in plan.Steps)
        {
            var s = Math.Max(end.GetValueOrDefault(step.A), end.GetValueOrDefault(step.B));
            start[step.Result] = s; end[step.Result] = s + sized[step].Days;
        }
        var total = Math.Max(1, end.Values.DefaultIfEmpty(1).Max());
        var labelWidth = 150 * scale;
        var width = CardWidth() - labelWidth;
        var bar = 18 * scale; var gap = 8 * scale;
        var origin = ImGui.GetCursorScreenPos();
        var height = plan.Steps.Count * (bar + gap) + 20 * scale;
        ImGui.Dummy(new Vector2(CardWidth(), height));
        var draw = ImGui.GetWindowDrawList();
        // Day grid.
        var stepDays = total > 30 ? 10 : total > 12 ? 5 : 1;
        for (var d = 0; d <= total; d += stepDays)
        {
            var x = origin.X + labelWidth + (float)(d / total) * width;
            draw.AddLine(new(x, origin.Y), new(x, origin.Y + height - 18 * scale), U32(Muted with { W = .15f }), 1);
            draw.AddText(new(x - 3 * scale, origin.Y + height - 16 * scale), U32(Muted), d.ToString());
        }
        for (var i = 0; i < plan.Steps.Count; i++)
        {
            var step = plan.Steps[i];
            var y = origin.Y + i * (bar + gap);
            var label = seeds.Name(step.Result);
            while (label.Length > 4 && ImGui.CalcTextSize(label).X > labelWidth - 8 * scale) label = label[..^2] + "…";
            draw.AddText(new(origin.X, y + (bar - ImGui.GetTextLineHeight()) / 2), U32(step.Result == plan.Target ? Gold : Muted), label);
            var x0 = origin.X + labelWidth + (float)(start[step.Result] / total) * width;
            var x1 = origin.X + labelWidth + (float)(end[step.Result] / total) * width;
            var color = step.Result == plan.Target ? Gold : Healthy;
            draw.AddRectFilled(new(x0, y), new(Math.Max(x1, x0 + 4), y + bar), U32(color with { W = .35f }), 6 * scale);
            draw.AddRect(new(x0, y), new(Math.Max(x1, x0 + 4), y + bar), U32(color with { W = .8f }), 6 * scale);
            var days = sized[step].Rounds > 1 ? L.T("{0} d · {1}×", sized[step].Days.ToString("0"), sized[step].Rounds) : L.T("{0} d", sized[step].Days.ToString("0.#"));
            var ds = ImGui.CalcTextSize(days);
            if (x1 - x0 > ds.X + 8 * scale) draw.AddText(new(x0 + 6 * scale, y + (bar - ds.Y) / 2), U32(new Vector4(.95f, .95f, .93f, 1)), days);
        }
        EndCard();
    }
}
