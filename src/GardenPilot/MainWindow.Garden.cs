using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using GardenPilot.Core;
using System.Numerics;

namespace GardenPilot;

// The garden, drawn: each patch as the game lays it out (8 beds around the centre, clockwise from the top left),
// every bed with its crop, a growth ring, and a colour that says what it needs and when.
internal sealed partial class MainWindow
{
    private static readonly Vector4 Warning = new(.98f, .70f, .30f, 1);
    private static readonly Vector4 Healthy = new(.45f, .85f, .55f, 1);
    private static readonly Vector4 Soil = new(.24f, .17f, .11f, 1);
    private static readonly Vector4 SoilDark = new(.16f, .11f, .07f, 1);

    // Same colours as the pins over the garden: green healthy or ready, yellow needs care, blue kept as a parent, red dead.
    private enum BedLook { Empty, Healthy, Urgent, Ready, Kept, Dead }

    private sealed record BedState(BedRecord Record, BedSlot? Live, BedLook Look, float Growth, string Line, DateTime? Deadline);

    private static readonly Vector4 NeedsCare = new(.98f, .86f, .28f, 1);
    private static readonly Vector4 KeptBlue = new(.40f, .68f, 1f, 1);

    private BedState StateOf(BedRecord bed, BedSlot? live, DateTime now)
    {
        var condition = GardenClock.Condition(bed, now);
        if (condition == BedCondition.Empty) return new(bed, live, BedLook.Empty, 0, L.T("Vazio"), null);
        var grow = CrossData.Seed(bed.Crop!)?.GrowDays ?? 5;
        var growth = bed.PlantedAt is { } planted ? (float)Math.Clamp((now - planted).TotalDays / grow, 0, 1)
            : live != null ? Math.Clamp(live.Stage / 4f, 0, 1) : -1;
        var deadline = GardenClock.WiltDeadline(bed);
        var care = deadline == null ? L.T("Prazo desconhecido: cuide uma vez")
            : deadline.Value <= now ? L.T("Murchando: cuide já") : L.T("Cuidar em {0}", GardenService.Format(deadline.Value - now));
        var ready = GardenClock.IsReady(bed, now);
        return condition switch
        {
            BedCondition.Dead => new(bed, live, BedLook.Dead, growth, L.T("Provavelmente morta: nenhum cuidado visto a tempo"), deadline),
            BedCondition.Kept => new(bed, live, BedLook.Kept, ready ? 1 : growth, ready ? L.T("Pronta · guardada como pai") : L.T("Guardada como pai") + " · " + care, ready ? null : deadline),
            BedCondition.Ready => new(bed, live, BedLook.Ready, 1, L.T("Pronta para colher"), null),
            BedCondition.NeedsCare => new(bed, live, BedLook.Urgent, growth, care, deadline),
            _ => new(bed, live, BedLook.Healthy, growth, care, deadline),
        };
    }

    private static Vector4 ColorOf(BedLook look) => look switch
    {
        BedLook.Ready or BedLook.Healthy => Healthy,
        BedLook.Kept => KeptBlue,
        BedLook.Urgent => NeedsCare,
        BedLook.Dead => Danger,
        _ => Muted with { W = .35f },
    };

    private void DrawGardenPage()
    {
        var now = DateTime.UtcNow;
        var live = garden.Nearby.GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.First());
        if (config.Patches.All(p => p.Shape == PatchShape.Flowerpot))
        {
            BeginCard("noGarden");
            EmptyState(FontAwesomeIcon.Seedling, L.T("Nenhum jardim visto ainda. Vá até a sua casa: os canteiros aparecem aqui ao chegar perto."));
            EndCard();
            return;
        }
        DrawGardenOverview(now);
        DrawCareOptions();
        DrawMarkerOptions();
        foreach (var patch in config.Patches.Where(p => p.Shape != PatchShape.Flowerpot).OrderByDescending(p => live.ContainsKey(p.Key)).ThenBy(p => p.Label, StringComparer.CurrentCulture))
            DrawPatchCard(patch, live.GetValueOrDefault(patch.Key), now);
        if (garden.Log.Count > 0)
        {
            BeginCard("gardenLog");
            CardTitle(FontAwesomeIcon.ListUl, L.T("Registro"));
            foreach (var line in garden.Log.TakeLast(8).Reverse()) ImGui.TextDisabled(line);
            EndCard();
        }
    }

    private void DrawMarkerOptions()
    {
        BeginCard("markerOptions");
        CardTitle(FontAwesomeIcon.MapMarkerAlt, L.T("Números no jardim"));
        var show = config.ShowMarkers;
        if (ImGui.Checkbox(L.T("Mostrar número e cor sobre cada canteiro"), ref show)) { config.ShowMarkers = show; config.Save(); }
        Help(L.T("Ao selecionar uma planta, todos os canteiros daquele jardim mostram o número e a cor do estado. As cores vêm do registro do GardenPilot: cuidados feitos à mão sem o GardenPilot aberto não são vistos."));
        ImGui.SameLine();
        ImGui.BeginDisabled(!config.ShowMarkers);
        var always = config.MarkersAlways;
        if (ImGui.Checkbox(L.T("Sempre, sem precisar selecionar"), ref always)) { config.MarkersAlways = always; config.Save(); }
        ImGui.EndDisabled();
        Chip(L.T("Saudável / pronta"), Healthy); ImGui.SameLine();
        Chip(L.T("Precisa de cuidado"), NeedsCare); ImGui.SameLine();
        Chip(L.T("Guardada como pai"), KeptBlue); ImGui.SameLine();
        Chip(L.T("Morta"), Danger);
        EndCard();
    }

    private void DrawCareOptions()
    {
        BeginCard("careOptions");
        CardTitle(FontAwesomeIcon.Magic, L.T("Cuidado automático"));
        var harvest = config.HarvestOnCare;
        if (ImGui.Checkbox(L.T("Colher plantas prontas"), ref harvest)) { config.HarvestOnCare = harvest; config.Save(); }
        Help(L.T("Desligado: o cuidado só trata as plantas e nunca colhe nada. Ligado: colhe tudo que estiver pronto, exceto os canteiros marcados como pai (botão direito no canteiro, ficam azuis). Marque os pais antes de ligar."));
        if (!config.HarvestOnCare) { ImGui.SameLine(); ImGui.TextColored(Healthy, L.T("Nada é colhido")); }
        ImGui.BeginDisabled(!config.HarvestOnCare);
        var replant = config.ReplantAfterHarvest;
        if (ImGui.Checkbox(L.T("Replantar depois de colher"), ref replant)) { config.ReplantAfterHarvest = replant; config.Save(); }
        Help(L.T("Logo após colher um canteiro, planta de novo a mesma semente, se ela estiver na bolsa, com a melhor terra que você tiver (Thanalan primeiro, que ajuda a cruzar)."));
        ImGui.SameLine();
        ImGui.BeginDisabled(!config.ReplantAfterHarvest);
        var soilMode = config.ReplantForYield ? 1 : 0;
        ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
        if (ImGui.Combo("###replantSoil", ref soilMode, [L.T("Terra para cruzar (Thanalan)"), L.T("Terra para render (Shroud)")], 2)) { config.ReplantForYield = soilMode == 1; config.Save(); }
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        Help(L.T("Thanalan grau 3 dá ~89% de chance de cruzar (grau 2 ~71%, grau 1 ~50%). Shroud aumenta quanto a colheita rende, exceto em Blood Pepper, Broombush, Glazenut, Jute e Thavnairian Onion. Nos vasos (que não cruzam) usa Shroud sempre."));
        var fertilize = config.FertilizeOnCare;
        if (ImGui.Checkbox(L.T("Usar fertilizante"), ref fertilize)) { config.FertilizeOnCare = fertilize; config.Save(); }
        ImGui.SameLine(); GameIcon(seeds.ItemIcon(GardenRunner.FishMeal), 18); ImGui.SameLine();
        ImGui.TextDisabled(L.T("{0} na bolsa", SeedCatalog.InventoryCount(GardenRunner.FishMeal)));
        Help(L.T("Usa Fish Meal nas plantas que ainda estão crescendo (cada dose encurta cerca de 1% do tempo restante). O jogo só aceita outra dose depois de um tempo; recusas não são erro."));
        ImGui.TextDisabled(L.T("O GardenPilot colhe o que está pronto, mas nunca usa \"Remove Crop\" (arrancar a planta). Canteiros marcados como pai não são colhidos."));
        EndCard();
    }

    // Three tiles across the top: what is ready, what comes next, how much is planted.
    private void DrawGardenOverview(DateTime now)
    {
        var ready = garden.ReadyCount;
        var next = garden.NextDeadline;
        var planted = config.Patches.Sum(p => p.Beds.Count(b => b.Crop != null));
        var unknown = GardenClock.UnknownDeadlines(config.Patches, now);
        if (!ImGui.BeginTable("gardenTiles", 3, ImGuiTableFlags.SizingStretchSame)) return;
        Tile("ready", FontAwesomeIcon.Leaf, ready.ToString(), L.T("Prontas para colher"), ready > 0 ? Gold : Muted);
        Tile("next", FontAwesomeIcon.Tint, next is { } d && ready == 0 ? GardenService.Format(d - now) : ready > 0 ? L.T("agora") : "—",
            unknown > 0 ? L.T("Próximo cuidado · {0} sem prazo", unknown) : L.T("Próximo cuidado"), next is { } dd && dd - now < TimeSpan.FromHours(3) ? Danger : Healthy);
        Tile("planted", FontAwesomeIcon.Seedling, planted.ToString(), L.T("Canteiros plantados"), Healthy);
        ImGui.EndTable();
    }

    private static void Tile(string id, FontAwesomeIcon icon, string value, string label, Vector4 color)
    {
        var scale = ImGuiHelpers.GlobalScale;
        ImGui.TableNextColumn();
        ImGui.BeginChild(id, new Vector2(0, 72 * scale), true, ImGuiWindowFlags.NoScrollbar);
        var origin = ImGui.GetWindowPos();
        ImGui.GetWindowDrawList().AddRectFilled(origin + new Vector2(0, 12 * scale), origin + new Vector2(3 * scale, 60 * scale), U32(color with { W = .85f }), 2 * scale);
        ImGui.PushStyleColor(ImGuiCol.Text, color); DrawSymbol(icon); ImGui.SameLine(); ImGui.TextUnformatted(value); ImGui.PopStyleColor();
        ImGui.TextDisabled(label);
        ImGui.EndChild();
    }

    private void DrawPatchCard(PatchRecord patch, PatchView? view, DateTime now)
    {
        var scale = ImGuiHelpers.GlobalScale;
        BeginCard("patch" + patch.Key);
        CardTitle(FontAwesomeIcon.BorderAll, patch.Label);
        ImGui.SameLine(); Chip(patch.Shape switch { PatchShape.Deluxe => "Deluxe", PatchShape.Oblong => "Oblong", _ => "Round" }, Muted);
        ImGui.SameLine();
        if (view != null) Chip(garden.Game.InReach(view.Key) ? L.T("Ao alcance") : L.T("Por perto"), Healthy);
        else if (patch.LastSeenAt is { } seen) Chip(L.T("Visto há {0}", GardenService.Format(now - seen)), Muted);
        var states = Enumerable.Range(0, (int)patch.Shape).Select(i => StateOf(patch.Bed(i), view?.Slots.FirstOrDefault(s => s.Bed == i), now)).ToList();
        if (ImGui.BeginTable("patchLayout", 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("drawing", ImGuiTableColumnFlags.WidthFixed, 300 * scale);
            ImGui.TableSetupColumn("beds", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableNextColumn();
            DrawPatchDrawing(patch, states, view);
            ImGui.TableNextColumn();
            DrawBedList(patch, states);
            ImGui.EndTable();
        }
        EndCard();
    }

    // The patch as seen from above. Deluxe: a 3 × 3 ring; oblong and round patches are drawn as a row.
    private void DrawPatchDrawing(PatchRecord patch, List<BedState> states, PatchView? view)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var cell = 88 * scale; var gap = 8 * scale;
        var deluxe = patch.Shape == PatchShape.Deluxe;
        var columns = deluxe ? 3 : Math.Min(4, (int)patch.Shape);
        var rows = deluxe ? 3 : (int)Math.Ceiling((int)patch.Shape / (double)columns);
        var size = new Vector2(columns * cell + (columns - 1) * gap, rows * cell + (rows - 1) * gap);
        var origin = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size + new Vector2(0, 4 * scale));
        var draw = ImGui.GetWindowDrawList();
        // Garden frame: a darker plot under the beds.
        draw.AddRectFilled(origin - new Vector2(4 * scale), origin + size + new Vector2(4 * scale), U32(SoilDark with { W = .55f }), 12 * scale);
        var current = garden.Runner.Current;
        for (var i = 0; i < states.Count; i++)
        {
            var (x, y) = deluxe ? BedLayout.Position(i) : (i % columns, i / columns);
            var p0 = origin + new Vector2(x * (cell + gap), y * (cell + gap));
            var working = current != null && current.PatchKey == patch.Key && current.Bed == i;
            DrawBed(draw, states[i], p0, cell, working);
            ImGui.SetCursorScreenPos(p0);
            ImGui.InvisibleButton($"bed{patch.Key}{i}", new Vector2(cell));
            if (ImGui.IsItemHovered()) BedTooltip(states[i]);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right) && states[i].Record.Crop != null)
            { states[i].Record.KeepUnharvested = !states[i].Record.KeepUnharvested; config.Save(); }
        }
        if (deluxe)
        {
            var c0 = origin + new Vector2(cell + gap);
            var center = c0 + new Vector2(cell / 2);
            draw.AddCircleFilled(center, cell * .32f, U32(theme.Child), 32);
            draw.AddCircle(center, cell * .32f, U32(Gold with { W = .5f }), 32, 1.5f * scale);
            var number = (patch.Label.Split(' ').LastOrDefault() ?? "");
            var text = ImGui.CalcTextSize(number);
            draw.AddText(center - text / 2, U32(Gold), number);
        }
        ImGui.SetCursorScreenPos(origin + new Vector2(0, size.Y + 8 * scale));
        ImGui.TextDisabled(L.T("Botão direito: guardar como pai (não colher)."));
    }

    private void DrawBed(ImDrawListPtr draw, BedState state, Vector2 p0, float cell, bool working)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var p1 = p0 + new Vector2(cell);
        var color = ColorOf(state.Look);
        draw.AddRectFilled(p0, p1, U32(Soil), 10 * scale);
        // Furrows: three faint lines across the soil.
        for (var f = 1; f <= 3; f++)
        {
            var fy = p0.Y + cell * f / 4f;
            draw.AddLine(new(p0.X + 8 * scale, fy), new(p1.X - 8 * scale, fy), U32(SoilDark with { W = .7f }), 1.5f * scale);
        }
        var center = p0 + new Vector2(cell / 2, cell / 2 - 4 * scale);
        var radius = cell * .30f;
        if (state.Record.Crop != null)
        {
            draw.AddCircleFilled(center, radius + 3 * scale, U32(SoilDark), 40);
            draw.AddCircle(center, radius + 3 * scale, U32(Muted with { W = .25f }), 40, 4 * scale);
            if (state.Growth > 0)
            {
                var start = -MathF.PI / 2;
                draw.PathArcTo(center, radius + 3 * scale, start, start + MathF.Tau * state.Growth, 40);
                draw.PathStroke(U32(color), ImDrawFlags.None, 4 * scale);
            }
            var icon = seeds.Get(state.Record.Crop).CropIcon;
            if (icon != 0 && Services.Textures.TryGetFromGameIcon(new GameIconLookup(icon), out var shared) && shared != null && shared.TryGetWrap(out var tex, out _))
                draw.AddImageRounded(tex.Handle, center - new Vector2(radius * .78f), center + new Vector2(radius * .78f), Vector2.Zero, Vector2.One, uint.MaxValue, radius);
            var line = state.Look switch
            {
                BedLook.Dead => L.T("Morta"),
                BedLook.Ready => L.T("Pronta"),
                BedLook.Kept when GardenClock.IsReady(state.Record, DateTime.UtcNow) => L.T("Pronta"),
                _ when state.Deadline is { } d => GardenService.Format(d - DateTime.UtcNow),
                _ => "?",
            };
            var size = ImGui.CalcTextSize(line);
            draw.AddText(new Vector2(p0.X + (cell - size.X) / 2, p1.Y - size.Y - 4 * scale), U32(color), line);
        }
        else
        {
            var plus = ImGui.CalcTextSize("+");
            draw.AddCircle(center, radius * .55f, U32(Muted with { W = .3f }), 24, 1.5f * scale);
            draw.AddText(center - plus / 2, U32(Muted with { W = .5f }), "+");
        }
        var outline = working ? Gold with { W = (float)(.55 + .45 * Math.Sin(ImGui.GetTime() * 6)) } : color with { W = state.Look == BedLook.Empty ? .35f : .9f };
        draw.AddRect(p0, p1, U32(outline), 10 * scale, ImDrawFlags.None, (working ? 3f : state.Look is BedLook.Urgent or BedLook.Ready ? 2.2f : 1.2f) * scale);
        // Bed number in the corner, like a plant label.
        var number = (state.Record.Bed + 1).ToString();
        draw.AddCircleFilled(p0 + new Vector2(12, 12) * scale, 9 * scale, U32(theme.Child), 16);
        draw.AddText(p0 + new Vector2(12, 12) * scale - ImGui.CalcTextSize(number) / 2, U32(Muted), number);
        if (state.Record.KeepUnharvested) draw.AddCircleFilled(new Vector2(p1.X - 12 * scale, p0.Y + 12 * scale), 5 * scale, U32(ColorOf(BedLook.Kept)), 12);
    }

    private void BedTooltip(BedState state)
    {
        ImGui.BeginTooltip();
        var bed = state.Record;
        ImGui.TextColored(Gold, L.T("Canteiro {0}", bed.Bed + 1));
        if (bed.Crop == null) { ImGui.TextDisabled(L.T("Vazio")); ImGui.EndTooltip(); return; }
        SeedLabel(bed.Crop, 20);
        ImGui.TextColored(ColorOf(state.Look), state.Line);
        if (bed.PlantedAt is { } planted) ImGui.TextDisabled(L.T("Plantada em {0:g}", planted.ToLocalTime()));
        if (GardenClock.ExpectedReady(bed) is { } ready) ImGui.TextDisabled(L.T("Colheita prevista: {0:g}", ready.ToLocalTime()));
        if (bed.LastTendedAt is { } tended) ImGui.TextDisabled(L.T("Último cuidado: {0:g}", tended.ToLocalTime()));
        if (bed.ExpectedCross != null) { ImGui.TextDisabled(L.T("Cruzamento esperado:")); ImGui.SameLine(); SeedLabel(bed.ExpectedCross, 18); }
        ImGui.TextDisabled(L.T("Botão direito: guardar como pai (não colher)."));
        ImGui.EndTooltip();
    }

    private void DrawBedList(PatchRecord patch, List<BedState> states)
    {
        foreach (var state in states)
        {
            ImGui.PushID(state.Record.Bed);
            ImGui.TextDisabled($"{state.Record.Bed + 1}");
            ImGui.SameLine();
            if (state.Record.Crop == null) ImGui.TextDisabled(L.T("Vazio"));
            else
            {
                var info = seeds.Get(state.Record.Crop);
                GameIcon(info.CropIcon, 18); ImGui.SameLine();
                ImGui.TextUnformatted(info.Name); ImGui.SameLine();
                ImGui.TextColored(ColorOf(state.Look), "· " + state.Line);
            }
            ImGui.PopID();
        }
    }

    // Status strip shown above every page: what the garden helper is doing, plus Care / Stop.
    private void DrawGardenStatus()
    {
        BeginCard("gardenStatus");
        var busy = garden.IsBusy;
        if (ImGui.BeginTable("statusRow", 2, ImGuiTableFlags.SizingStretchProp, new Vector2(CardWidth(), 0)))
        {
            ImGui.TableSetupColumn("text", ImGuiTableColumnFlags.WidthStretch);
            var width = ImGuiComponents.GetIconButtonWithTextWidth(FontAwesomeIcon.Tint, L.T("Cuidar agora"))
                + ImGuiComponents.GetIconButtonWithTextWidth(FontAwesomeIcon.Stop, L.T("Parar")) + ImGui.GetStyle().ItemSpacing.X;
            ImGui.TableSetupColumn("buttons", ImGuiTableColumnFlags.WidthFixed, width);
            ImGui.TableNextColumn();
            StatusDot(busy ? Healthy : Muted, busy);
            ImGui.SameLine();
            ImGui.TextColored(busy ? Gold : Muted, garden.Summary);
            ImGui.TableNextColumn();
            ImGui.BeginDisabled(busy);
            PushPrimaryButton();
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Tint, L.T("Cuidar agora") + "###care")) garden.StartCare();
            ImGui.PopStyleColor(4);
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip(L.T("Cuida e colhe todos os canteiros ao alcance. Pais guardados não são colhidos."));
            ImGui.SameLine();
            ImGui.BeginDisabled(!busy);
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Stop, L.T("Parar") + "###stop")) garden.Stop(L.T("pedido pelo jogador"));
            ImGui.EndDisabled();
            ImGui.EndTable();
        }
        ImGui.TextWrapped(garden.Status);
        if (garden.Runner.Busy)
        {
            var total = garden.Runner.Results.Count + garden.Runner.Remaining;
            var fraction = total == 0 ? 0 : garden.Runner.Results.Count / (float)total;
            ImGui.PushStyleColor(ImGuiCol.PlotHistogram, Healthy);
            ImGui.ProgressBar(fraction, new Vector2(CardWidth(), 6 * ImGuiHelpers.GlobalScale), "");
            ImGui.PopStyleColor();
        }
        EndCard();
    }

    private static void StatusDot(Vector4 color, bool pulse)
    {
        var h = ImGui.GetTextLineHeight();
        var center = ImGui.GetCursorScreenPos() + new Vector2(h / 2, h / 2);
        var draw = ImGui.GetWindowDrawList();
        if (pulse)
        {
            var t = (float)(Math.Sin(ImGui.GetTime() * 3) * .5 + .5);
            draw.AddCircleFilled(center, h * (.30f + .14f * t), U32(color with { W = .25f * (1 - t) }));
        }
        draw.AddCircleFilled(center, h * .24f, U32(color));
        ImGui.Dummy(new Vector2(h, h));
    }
}
