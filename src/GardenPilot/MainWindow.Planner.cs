using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using GardenPilot.Core;
using System.Numerics;

namespace GardenPilot;

internal sealed partial class MainWindow
{
    private const int SeedsPerParent = 4; // two-parent layout: 4 corners + 4 edges
    private string targetSearch = "";
    private string seedSearch = "";
    private CrossPlan? plan;
    private string planKey = "";
    private int selectedStep;
    private string? plantMessage;

    private static IReadOnlyList<string> Crossable => crossable ??= CrossData.Results(CrossData.Rules).Order(StringComparer.Ordinal).ToList();
    private static IReadOnlyList<string>? crossable;
    private static bool FastWilting(string key) => CrossData.Seed(key)?.WiltHours is <= 24;

    private CrossPlan CurrentPlan()
    {
        if (!CrossData.Seeds.ContainsKey(config.Target)) { config.Target = "Thavnairian Onion"; config.Save(); } // 0.1 data used item names
        var owned = Available().Distinct().Order(StringComparer.Ordinal).ToList();
        var key = config.Target + "|" + config.AssumeSourceSeeds + "|" + string.Join(",", owned);
        if (plan == null || key != planKey)
        {
            plan = Planner.Plan(config.Target, CrossData.Rules, owned, config.AssumeSourceSeeds);
            planKey = key;
            selectedStep = Math.Clamp(selectedStep, 0, Math.Max(0, plan.Steps.Count - 1));
        }
        return plan;
    }

    private void DrawPlanner()
    {
        DrawTargetCard();
        var p = CurrentPlan();
        if (!p.Reachable) { BeginCard("unreachable"); EmptyState(FontAwesomeIcon.Ban, p.Reason ?? ""); EndCard(); return; }
        if (p.Steps.Count == 0)
        {
            BeginCard("owned");
            EmptyState(FontAwesomeIcon.CheckCircle, L.T("Você já tem esta semente. Nada a cruzar."));
            EndCard();
            return;
        }
        DrawSummary(p);
        DrawFlow(p);
        DrawTimeline(p);
        var scale = ImGuiHelpers.GlobalScale;
        var bedStep = p.Steps[Math.Clamp(selectedStep, 0, p.Steps.Count - 1)];
        // Side by side only when both fit; on a narrow window the bed layout goes below the steps.
        const float BedColumn = 400, StepsMinimum = 460;
        if (ImGui.GetContentRegionAvail().X < (BedColumn + StepsMinimum) * scale) { DrawSteps(p); DrawBedCard(bedStep); return; }
        if (ImGui.BeginTable("plannerColumns", 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("steps", ImGuiTableColumnFlags.WidthStretch, 1f);
            ImGui.TableSetupColumn("bed", ImGuiTableColumnFlags.WidthFixed, BedColumn * scale);
            ImGui.TableNextColumn();
            DrawSteps(p);
            ImGui.TableNextColumn();
            DrawBedCard(bedStep);
            ImGui.EndTable();
        }
    }

    // Intercross chance from the best Thanalan topsoil in the bags (grade 3 assumed when there is none).
    private (double Chance, string Note) PlanChance()
    {
        foreach (var soil in CrossData.CrossSoils)
            if (Held2(soil) > 0) return (Knowledge.CrossChance(soil), L.T("{0} ({1:0}% de chance de cruzar)", seeds.ItemName(soil), Knowledge.CrossChance(soil) * 100));
        return (Knowledge.CrossChance(7766), L.T("Grade 3 Thanalan Topsoil suposto ({0:0}%)", Knowledge.CrossChance(7766) * 100));
    }

    private static int Held2(uint item) => SeedCatalog.InventoryCount(item);

    // Longest chain of sized steps (parallel steps overlap).
    private static double TotalDays(CrossPlan p, IReadOnlyList<StepSize> sizes)
    {
        var end = new Dictionary<string, double>();
        foreach (var s in sizes.OrderBy(s => s.Step.Generation))
            end[s.Step.Result] = Math.Max(end.GetValueOrDefault(s.Step.A), end.GetValueOrDefault(s.Step.B)) + s.Days;
        return end.GetValueOrDefault(p.Target);
    }

    private void DrawUsedFor(string crop)
    {
        var uses = UsedFor.Of(crop);
        if (uses.Count == 0) return;
        ImGui.TextDisabled(L.T("Usado para:"));
        foreach (var use in uses.Take(10))
        {
            ImGui.SameLine(); GameIcon(use.Icon, 22);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{use.Name}\n{use.Job} {use.Level}");
        }
        if (uses.Count > 10)
        {
            ImGui.SameLine(); ImGui.TextDisabled(L.T("+{0}", uses.Count - 10));
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(string.Join("\n", uses.Skip(10).Take(40).Select(u => u.Name)));
        }
    }

    private void DrawTargetCard()
    {
        BeginCard("target");
        CardTitle(FontAwesomeIcon.Bullseye, L.T("Semente desejada"));
        var current = seeds.Get(config.Target);
        GameIcon(current.Icon, 32); ImGui.SameLine();
        ImGui.SetNextItemWidth(Math.Min(320 * ImGuiHelpers.GlobalScale, CardWidth() * .6f));
        if (ImGui.BeginCombo("###target", current.Name, ImGuiComboFlags.HeightLarge))
        {
            if (ImGui.IsWindowAppearing()) { targetSearch = ""; ImGui.SetKeyboardFocusHere(); }
            ImGui.InputTextWithHint("###targetSearch", L.T("Buscar semente"), ref targetSearch, 60);
            foreach (var key in Crossable.OrderBy(k => seeds.Name(k), StringComparer.CurrentCulture))
            {
                var name = seeds.Name(key);
                if (targetSearch.Length > 0 && !name.Contains(targetSearch, StringComparison.CurrentCultureIgnoreCase)
                    && !key.Contains(targetSearch, StringComparison.OrdinalIgnoreCase)) continue;
                if (ImGui.Selectable(name + "###t" + key, key == config.Target)) { config.Target = key; selectedStep = 0; config.Save(); }
            }
            ImGui.EndCombo();
        }
        if (CrossData.Seed(config.Target) is { } info)
        {
            ImGui.SameLine(); Chip(L.T("Cresce em {0} dias", info.GrowDays.ToString("0.##")), Muted);
            if (FastWilting(config.Target)) { ImGui.SameLine(); Chip(L.T("Murcha em 24 h"), Danger); }
        }
        var wanted = config.WantedSeeds;
        ImGui.SetNextItemWidth(110 * ImGuiHelpers.GlobalScale);
        if (ImGui.InputInt(L.T("sementes desejadas") + "###wanted", ref wanted)) { config.WantedSeeds = Math.Clamp(wanted, 1, 99); config.Save(); }
        Help(L.T("Quantas sementes do alvo o plano deve produzir. O GardenPilot calcula quantas rodadas e sementes cada passo precisa para isso."));
        DrawUsedFor(config.Target);
        var useInventory = config.UseInventory;
        if (ImGui.Checkbox(L.T("Contar as sementes do inventário"), ref useInventory)) { config.UseInventory = useInventory; config.Save(); }
        ImGui.SameLine();
        var assume = config.AssumeSourceSeeds;
        if (ImGui.Checkbox(L.T("Supor sementes de origem disponíveis"), ref assume)) { config.AssumeSourceSeeds = assume; config.Save(); }
        Help(L.T("Sementes de origem são as que nenhum cruzamento produz: vêm de vendedores, coleta ou outras fontes. Desmarcado, só conta o que você tem (inventário ou marcado na página Sementes)."));
        EndCard();
    }

    private void DrawSummary(CrossPlan p)
    {
        BeginCard("summary");
        CardTitle(FontAwesomeIcon.ClipboardList, L.T("Resumo do plano"));
        ImGui.TextUnformatted(L.T("{0} geração(ões), {1} cruzamento(s).", p.Generations, p.Steps.Count));
        ImGui.TextDisabled(L.T("Cerca de {0} dias de crescimento no caminho mais longo (sem contar o tempo para juntar sementes).", p.TotalDays.ToString("0.#")));
        if (p.HasAmbiguity)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Gold);
            ImGui.TextWrapped(L.T("Atenção: algum par deste plano tem dois resultados possíveis. Confira a semente colhida antes de seguir."));
            ImGui.PopStyleColor();
        }
        var (chance, soilNote) = PlanChance();
        var sizes = CrossSizing.Size(p, config.WantedSeeds, chance);
        var needs = CrossSizing.SourceNeeds(p, sizes);
        ImGui.TextDisabled(L.T("Para {0} semente(s) de {1}: cerca de {2} dias no total, com {3}.", config.WantedSeeds, seeds.Name(p.Target),
            TotalDays(p, sizes).ToString("0"), soilNote));
        ImGui.Spacing();
        ImGui.TextDisabled(L.T("Sementes de partida para o plano inteiro:"));
        foreach (var key in p.SourceSeeds)
        {
            var uses = needs.GetValueOrDefault(key, SeedsPerParent);
            var held = Held(key);
            SeedLabel(key, 20);
            ImGui.SameLine();
            var enough = held >= uses || config.Owned.Contains(key);
            ImGui.TextColored(enough ? Success : Muted, L.T("{0} / {1} no inventário", held, uses));
        }
        EndCard();
    }

    private void DrawSteps(CrossPlan p)
    {
        foreach (var generation in p.Steps.Select((s, i) => (s, i)).GroupBy(x => x.s.Generation))
        {
            BeginCard("gen" + generation.Key);
            CardTitle(FontAwesomeIcon.Seedling, L.T("Geração {0}", generation.Key));
            foreach (var (step, index) in generation)
            {
                ImGui.PushID(index);
                var selected = index == selectedStep;
                if (selected) PushPrimaryButton();
                if (ImGui.Button(L.T("Canteiro") + "###show")) selectedStep = index;
                if (selected) ImGui.PopStyleColor(4);
                ImGui.SameLine(); SeedLabel(step.A, 20);
                ImGui.SameLine(); ImGui.TextDisabled("+");
                ImGui.SameLine(); SeedLabel(step.B, 20);
                ImGui.SameLine(); ImGui.TextDisabled("→");
                ImGui.SameLine(); ImGui.PushStyleColor(ImGuiCol.Text, Gold); SeedLabel(step.Result, 20); ImGui.PopStyleColor();
                // Details on their own line, under the seeds, so they never get squeezed into a narrow column.
                var size = CrossSizing.Size(p, config.WantedSeeds, PlanChance().Chance).FirstOrDefault(s => s.Step == step);
                ImGui.Indent(12 * ImGuiHelpers.GlobalScale);
                ImGui.TextDisabled(size == null ? L.T("{0} dias", step.Days.ToString("0.#"))
                    : L.T("{0} rodada(s) · {1}+{2} sementes · ~{3} dias", size.Rounds, size.SeedsA, size.SeedsB, size.Days.ToString("0")));
                if (ImGui.IsItemHovered() && size != null) ImGui.SetTooltip(L.T("Precisa de {0} semente(s) de {1}. Cada rodada: 4 + 4 sementes, ~{2} semente(s) cruzada(s) esperada(s).", size.Needed, seeds.Name(step.Result), size.PerRound.ToString("0.#")));
                if (step.Efficiency > 0)
                {
                    ImGui.SameLine(); ImGui.TextDisabled("· " + step.Efficiency + "%");
                    if (ImGui.IsItemHovered()) ImGui.SetTooltip(L.T("Eficiência do cruzamento segundo o ffxivgardening.com."));
                }
                if (step.Ambiguous)
                {
                    ImGui.SameLine(); Chip(L.T("ou {0}", string.Join(", ", step.OtherResults.Select(seeds.Name))), Danger);
                    if (ImGui.IsItemHovered()) ImGui.SetTooltip(L.T("Este par tem dois resultados possíveis. Guarde as sementes certas e replante o que vier errado."));
                }
                ImGui.Unindent(12 * ImGuiHelpers.GlobalScale);
                ImGui.Spacing();
                ImGui.PopID();
            }
            EndCard();
        }
        BeginCard("tips");
        CardTitle(FontAwesomeIcon.Lightbulb, L.T("Dicas"));
        ImGui.TextWrapped(L.T("Use Grade 3 Thanalan Topsoil nos canteiros que cruzam: cerca de 89% de chance de cruzar (grau 2: ~71%, grau 1: ~50%; Shroud: só ~5-8%)."));
        ImGui.TextWrapped(L.T("Regar e fertilizar não mudam o cruzamento; só o que está ao lado no momento do plantio conta."));
        ImGui.TextWrapped(L.T("Plantas murchas ou secas não cruzam. Cuide do jardim a cada 24 h nas que murcham rápido."));
        EndCard();
    }

    private void DrawBedCard(CrossStep step)
    {
        BeginCard("bed");
        CardTitle(FontAwesomeIcon.BorderAll, L.T("Canteiro e ordem de plantio"));
        var order = BedLayout.TwoParent(step.A, step.B);
        var outcome = BedLayout.Simulate(order, CrossData.Rules);
        DrawBed(outcome, step);
        ImGui.Spacing();
        if (ImGui.BeginTable("plantingOrder", 3, ImGuiTableFlags.SizingStretchProp, new Vector2(CardWidth(), 0)))
        {
            ImGui.TableSetupColumn("bed", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize(L.T("Canteiro {0}", 8)).X + 28 * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn("seed", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("cross", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize(L.T("cruza com {0}", 8)).X + 18 * ImGuiHelpers.GlobalScale);
            foreach (var o in outcome)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn(); ImGui.TextDisabled($"{o.Planting.Step}."); ImGui.SameLine(); ImGui.TextUnformatted(L.T("Canteiro {0}", o.Planting.Bed + 1));
                ImGui.TableNextColumn(); var info = seeds.Get(o.Planting.Seed); GameIcon(info.Icon, 18); ImGui.SameLine(); ImGui.TextUnformatted(info.Name);
                ImGui.TableNextColumn();
                if (o.Crosses) Chip(L.T("cruza com {0}", o.PartnerBed!.Value + 1), Success); else Chip(L.T("não cruza"), Muted);
            }
            ImGui.EndTable();
        }
        ImGui.Spacing();
        ImGui.TextWrapped(L.T("O canteiro 1 é o do canto superior esquerdo. Plante nessa ordem: cada semente nova cruza com a vizinha já plantada. Colha os canteiros que cruzam para obter {0}.", seeds.Name(step.Result)));
        ImGui.Spacing();
        ImGui.BeginDisabled(garden.IsBusy);
        PushPrimaryButton();
        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Seedling, L.T("Plantar no jardim") + "###plantStep")) plantMessage = garden.PlantStep(step) ?? L.T("Plantando: acompanhe no topo da janela.");
        ImGui.PopStyleColor(4);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip(L.T("Fique ao lado de um jardim Deluxe com os canteiros vazios. Usa terra Thanalan da bolsa (a melhor que tiver)."));
        if (plantMessage != null) ImGui.TextWrapped(plantMessage);
        EndCard();
    }

    // 3 × 3 drawing of the patch (empty centre): seed icon, bed number and planting step.
    private void DrawBed(IReadOnlyList<PlantingOutcome> outcome, CrossStep step)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var cell = 78 * scale;
        var gap = 8 * scale;
        var size = cell * 3 + gap * 2;
        CenterNext(size);
        var origin = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(size));
        var draw = ImGui.GetWindowDrawList();
        var soil = new Vector4(.28f, .20f, .13f, 1);
        var colorA = Gold;
        var colorB = new Vector4(.55f, .85f, .55f, 1);
        foreach (var o in outcome)
        {
            var (x, y) = BedLayout.Position(o.Planting.Bed);
            var p0 = origin + new Vector2(x * (cell + gap), y * (cell + gap));
            var p1 = p0 + new Vector2(cell);
            var color = o.Planting.Seed == step.A ? colorA : colorB;
            draw.AddRectFilled(p0, p1, U32(soil), 8 * scale);
            draw.AddRect(p0, p1, U32(color with { W = o.Crosses ? 1 : .45f }), 8 * scale, ImDrawFlags.None, (o.Crosses ? 2.2f : 1f) * scale);
            var icon = seeds.Get(o.Planting.Seed).Icon;
            if (icon != 0 && Services.Textures.TryGetFromGameIcon(new Dalamud.Interface.Textures.GameIconLookup(icon), out var shared)
                && shared != null && shared.TryGetWrap(out var tex, out _))
                draw.AddImage(tex.Handle, p0 + new Vector2(cell * .25f), p1 - new Vector2(cell * .25f));
            draw.AddText(p0 + new Vector2(6, 4) * scale, U32(Muted), "#" + (o.Planting.Bed + 1));
            var badge = o.Planting.Step.ToString();
            var badgeCenter = new Vector2(p1.X - 12 * scale, p0.Y + 12 * scale);
            draw.AddCircleFilled(badgeCenter, 9 * scale, U32(color));
            draw.AddText(badgeCenter - ImGui.CalcTextSize(badge) / 2, U32(new Vector4(.08f, .07f, .06f, 1)), badge);
        }
        var c0 = origin + new Vector2(cell + gap);
        draw.AddRect(c0, c0 + new Vector2(cell), U32(Muted with { W = .25f }), 8 * scale);
        ImGui.PushStyleColor(ImGuiCol.Text, colorA); ImGui.Bullet(); ImGui.PopStyleColor(); ImGui.SameLine(); ImGui.TextDisabled(seeds.Name(step.A));
        ImGui.SameLine();
        ImGui.PushStyleColor(ImGuiCol.Text, colorB); ImGui.Bullet(); ImGui.PopStyleColor(); ImGui.SameLine(); ImGui.TextDisabled(seeds.Name(step.B));
    }

    private void DrawSeeds()
    {
        ImGui.InputTextWithHint("###seedSearch", L.T("Buscar semente"), ref seedSearch, 60);
        if (seeds.MissingCount > 0) { ImGui.SameLine(); ImGui.TextDisabled(L.T("{0} nome(s) não encontrados nos dados do cliente.", seeds.MissingCount)); }
        var sources = Planner.SourceSeeds(CrossData.Rules);
        if (!ImGui.BeginTable("seedTable", 7, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingStretchProp)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(L.T("Semente"), ImGuiTableColumnFlags.WidthStretch, 1.2f);
        ImGui.TableSetupColumn(L.T("Tipo"), ImGuiTableColumnFlags.WidthStretch, .7f);
        ImGui.TableSetupColumn(L.T("Cresce / murcha"), ImGuiTableColumnFlags.WidthFixed, 110 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn(L.T("Inventário"), ImGuiTableColumnFlags.WidthFixed, 80 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn(L.T("Tenho"), ImGuiTableColumnFlags.WidthFixed, 60 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn(L.T("Como obter"), ImGuiTableColumnFlags.WidthStretch, 1.8f);
        ImGui.TableSetupColumn(L.T("Usado para"), ImGuiTableColumnFlags.WidthFixed, (4 * 20 + 3 * 10 + 44) * ImGuiHelpers.GlobalScale);
        ImGui.TableHeadersRow();
        foreach (var key in CrossData.AllSeeds(CrossData.Rules).OrderBy(k => seeds.Name(k), StringComparer.CurrentCulture))
        {
            var data = CrossData.Seed(key);
            var name = seeds.Name(key);
            if (seedSearch.Length > 0 && !name.Contains(seedSearch, StringComparison.CurrentCultureIgnoreCase) && !key.Contains(seedSearch, StringComparison.OrdinalIgnoreCase)) continue;
            ImGui.PushID(key);
            ImGui.TableNextRow();
            ImGui.TableNextColumn(); SeedLabel(key, 20);
            ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding(); ImGui.TextDisabled(data?.Type ?? "");
            ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding();
            if (data != null) ImGui.TextColored(data.WiltHours is <= 24 ? Danger : Muted, L.T("{0} d / {1}", data.GrowDays.ToString("0.##"), data.WiltHours is { } wilt ? wilt + " h" : "—"));
            ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding(); ImGui.TextUnformatted(Held(key).ToString());
            ImGui.TableNextColumn();
            var owned = config.Owned.Contains(key);
            if (ImGui.Checkbox("###owned", ref owned)) { if (owned) config.Owned.Add(key); else config.Owned.Remove(key); config.Save(); }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(L.T("Contar como disponível mesmo fora do inventário (por exemplo, com um retainer)."));
            ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding();
            if (sources.Contains(key)) ImGui.TextWrapped(data?.Source ?? L.T("Semente de origem (vendedor, coleta ou outra fonte)"));
            else
            {
                var pairs = CrossData.Rules.Where(r => r.Result == key && r.A != key && r.B != key).OrderByDescending(r => r.Efficiency).ToList();
                ImGui.TextWrapped(L.T("Cruzamento ({0} pares). Melhores: {1}", pairs.Count,
                    string.Join("  ·  ", pairs.Take(3).Select(r => seeds.Name(r.A) + " + " + seeds.Name(r.B)))));
                if (ImGui.IsItemHovered() && pairs.Count > 3)
                    ImGui.SetTooltip(string.Join("\n", pairs.Take(40).Select(r => $"{seeds.Name(r.A)} + {seeds.Name(r.B)}  ({r.Efficiency}%)")) + (pairs.Count > 40 ? "\n…" : ""));
            }
            ImGui.TableNextColumn();
            var uses = UsedFor.Of(key);
            for (var u = 0; u < Math.Min(4, uses.Count); u++)
            {
                if (u > 0) ImGui.SameLine();
                GameIcon(uses[u].Icon, 20);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{uses[u].Name}\n{uses[u].Job} {uses[u].Level}");
            }
            if (uses.Count > 4)
            {
                ImGui.SameLine(); ImGui.TextDisabled($"+{uses.Count - 4}");
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(string.Join("\n", uses.Skip(4).Take(40).Select(x => x.Name)));
            }
            ImGui.PopID();
        }
        ImGui.EndTable();
    }

    private void DrawGuide()
    {
        DrawSoilCard();
        BeginCard("guide");
        CardTitle(FontAwesomeIcon.BookOpen, L.T("Como o cruzamento funciona"));
        foreach (var line in new[]
        {
            L.T("Um jardim tem 8 canteiros ao redor do centro. O canteiro 1 é o do canto superior esquerdo; a numeração segue no sentido horário (1 2 3 em cima, 4 e 5 descendo pela direita)."),
            L.T("Ao plantar, a semente procura um par nos vizinhos nesta ordem: direita, baixo, cima, esquerda. Usa o primeiro vizinho com outra planta que cruze com ela."),
            L.T("Só conta o que está ao lado no momento do plantio. A primeira semente de um jardim vazio nunca cruza."),
            L.T("Grade 3 Thanalan Topsoil: cerca de 89% de chance de cruzar. Grau 2: ~71%. Grau 1: ~50%. Outras terras: menos de 10%."),
            L.T("O jogo confere se as plantas estão prontas mais ou menos a cada 63 minutos por bairro: uma planta pode demorar até isso para aparecer como pronta. Fertilizar força essa conferência."),
            L.T("Plantas prontas não secam mais (desde o patch 4.0). Murchar não atrasa o crescimento; secar mata a planta cerca de 24 h depois de murchar."),
            L.T("Regar e fertilizar não afetam o cruzamento. Fertilizar só encurta o crescimento."),
            L.T("Plantas murchas ou secas não cruzam. Algumas murcham em 24 h sem cuidado."),
            L.T("Vasos (flowerpots) não cruzam: use os canteiros do jardim externo de uma casa."),
        })
        { ImGui.Bullet(); ImGui.SameLine(); ImGui.TextWrapped(line); }
        EndCard();
        DrawDeadCard();
    }

    // Where and when to gather each topsoil, with a live Eorzea clock for the unspoiled nodes.
    private void DrawSoilCard()
    {
        var now = DateTime.UtcNow;
        var (h, m) = Knowledge.EorzeaClock(now);
        BeginCard("soils");
        CardTitle(FontAwesomeIcon.Mountain, L.T("Terra: onde e quando coletar"));
        ImGui.SameLine(); Chip(L.T("Eorzea {0:00}:{1:00}", h, m), Gold);
        if (ImGui.BeginTable("soilTable", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn(L.T("Terra"), ImGuiTableColumnFlags.WidthStretch, 1.3f);
            ImGui.TableSetupColumn(L.T("Efeito"), ImGuiTableColumnFlags.WidthStretch, .8f);
            ImGui.TableSetupColumn(L.T("Onde (mineração)"), ImGuiTableColumnFlags.WidthStretch, 1.4f);
            ImGui.TableSetupColumn(L.T("Quando"), ImGuiTableColumnFlags.WidthStretch, 1f);
            ImGui.TableHeadersRow();
            foreach (var soil in Knowledge.Topsoils.OrderByDescending(s => s.Type == "Thanalan").ThenByDescending(s => s.Grade))
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn(); GameIcon(seeds.ItemIcon(soil.ItemId), 20); ImGui.SameLine(); ImGui.AlignTextToFramePadding(); ImGui.TextUnformatted(seeds.ItemName(soil.ItemId));
                ImGui.SameLine(); ImGui.TextDisabled($"({SeedCatalog.InventoryCount(soil.ItemId)})");
                ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding();
                ImGui.TextDisabled(soil.Type switch { "Thanalan" => L.T("chance de cruzar"), "Shroud" => L.T("rende mais"), _ => L.T("qualidade (HQ)") });
                ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding(); ImGui.TextUnformatted(L.T("{0} · nível {1}", soil.Location, soil.NodeLevel));
                ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding();
                if (soil.SpawnHour < 0) ImGui.TextDisabled(L.T("item oculto, a qualquer hora"));
                else
                {
                    var wait = Knowledge.UntilEorzeaHour(soil.SpawnHour, now);
                    ImGui.TextColored(wait == TimeSpan.Zero ? Success : Muted, wait == TimeSpan.Zero ? L.T("Disponível agora ({0}:00 ET)", soil.SpawnHour)
                        : L.T("{0}:00 ET · em {1}", soil.SpawnHour, GardenService.Format(wait)));
                }
            }
            ImGui.EndTable();
        }
        ImGui.TextDisabled(L.T("Grau 3 vem de pontos raros (unspoiled) de mineração ou de ventures de retainer minerador. Potting Soil, do Material Supplier, não melhora nada."));
        EndCard();
    }

    private string deadSearch = "";

    // Pairs that never crossed in community tests.
    private void DrawDeadCard()
    {
        BeginCard("dead");
        CardTitle(FontAwesomeIcon.Ban, L.T("Pares que não cruzam ({0})", Knowledge.DeadPairs.Count));
        ImGui.TextDisabled(L.T("Testes da comunidade (2015–2019): plantados lado a lado, não deram semente cruzada. O planejador evita esses pares."));
        ImGui.InputTextWithHint("###deadSearch", L.T("Buscar semente"), ref deadSearch, 60);
        var shown = 0;
        foreach (var (a, b) in Knowledge.Dead.OrderBy(d => seeds.Name(d.A), StringComparer.CurrentCulture))
        {
            if (deadSearch.Length > 0 && !(seeds.Name(a) + seeds.Name(b) + a + b).Contains(deadSearch, StringComparison.CurrentCultureIgnoreCase)) continue;
            if (shown++ >= 40) { ImGui.TextDisabled("…"); break; }
            GameIcon(seeds.Get(a).CropIcon, 18); ImGui.SameLine(); ImGui.TextUnformatted(seeds.Name(a));
            ImGui.SameLine(); ImGui.TextDisabled("×"); ImGui.SameLine();
            GameIcon(seeds.Get(b).CropIcon, 18); ImGui.SameLine(); ImGui.TextUnformatted(seeds.Name(b));
        }
        EndCard();
    }
}
