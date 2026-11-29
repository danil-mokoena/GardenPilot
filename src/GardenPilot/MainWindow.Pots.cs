using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using GardenPilot.Core;
using System.Numerics;

namespace GardenPilot;

// Flowerpots: each pot drawn with its flower, the colour it will have, and the pomace still needed for the
// colour you pick. Care (tend, harvest, replant, pomace) runs from the status strip or per pot.
internal sealed partial class MainWindow
{
    private static readonly FlowerColor[] Colors = Enum.GetValues<FlowerColor>();
    private string? potMessage;

    private static string ColorName(FlowerColor c) => c switch
    {
        FlowerColor.Default => L.T("Natural"),
        FlowerColor.Red => L.T("Vermelho"), FlowerColor.Blue => L.T("Azul"), FlowerColor.Yellow => L.T("Amarelo"),
        FlowerColor.Orange => L.T("Laranja"), FlowerColor.Purple => L.T("Roxo"), FlowerColor.Green => L.T("Verde"),
        FlowerColor.Black => L.T("Preto"), FlowerColor.White => L.T("Branco"), _ => L.T("Arco-íris"),
    };

    private static Vector4 ColorValue(FlowerColor c) => c switch
    {
        FlowerColor.Red => new(.86f, .22f, .24f, 1), FlowerColor.Blue => new(.27f, .45f, .92f, 1),
        FlowerColor.Yellow => new(.97f, .84f, .25f, 1), FlowerColor.Orange => new(.98f, .55f, .18f, 1),
        FlowerColor.Purple => new(.62f, .35f, .85f, 1), FlowerColor.Green => new(.35f, .78f, .38f, 1),
        FlowerColor.Black => new(.12f, .12f, .14f, 1), FlowerColor.White => new(.96f, .96f, .94f, 1),
        FlowerColor.Rainbow => new(.98f, .55f, .78f, 1), _ => Muted,
    };

    private void DrawPotsPage()
    {
        var now = DateTime.UtcNow;
        var live = garden.Nearby.Where(p => p.Shape == PatchShape.Flowerpot).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.First());
        var pots = config.Patches.Where(p => p.Shape == PatchShape.Flowerpot)
            .OrderByDescending(p => live.ContainsKey(p.Key)).ThenBy(p => p.Label, StringComparer.CurrentCulture).ToList();
        if (pots.Count == 0)
        {
            BeginCard("noPots");
            EmptyState(FontAwesomeIcon.Palette, L.T("Nenhum vaso visto ainda. Entre na casa: os vasos (Riviera, Glade, Oasis) aparecem aqui ao chegar perto."));
            EndCard();
        }
        else
        {
            BeginCard("pots");
            CardTitle(FontAwesomeIcon.Palette, L.T("Seus vasos"));
            var scale = ImGuiHelpers.GlobalScale;
            var tile = new Vector2(190, 292) * scale;
            var perRow = Math.Max(1, (int)((CardWidth() + ImGui.GetStyle().ItemSpacing.X) / (tile.X + ImGui.GetStyle().ItemSpacing.X)));
            for (var i = 0; i < pots.Count; i++)
            {
                if (i % perRow != 0) ImGui.SameLine();
                DrawPotTile(pots[i], live.GetValueOrDefault(pots[i].Key), tile, now);
            }
            if (potMessage != null) ImGui.TextWrapped(potMessage);
            EndCard();
        }
        DrawColorGuide();
    }

    private void DrawPotTile(PatchRecord pot, PatchView? view, Vector2 size, DateTime now)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var bed = pot.Bed(0);
        ImGui.BeginChild("pot" + pot.Key, size, true, ImGuiWindowFlags.NoScrollbar);
        var origin = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var draw = ImGui.GetWindowDrawList();
        var expected = bed.Crop == null ? FlowerColor.Default : Flowers.Expected(bed.Crop, bed.Pomace);
        var petals = bed.Crop == null ? Muted with { W = .3f } : ColorValue(expected);
        // The pot: a terracotta trapezoid with a rim and soil, the flower above it.
        var cx = origin.X + width / 2;
        var top = origin.Y + 84 * scale;
        var pot0 = new Vector2(cx - 40 * scale, top); var pot1 = new Vector2(cx + 40 * scale, top);
        var pot2 = new Vector2(cx + 30 * scale, top + 52 * scale); var pot3 = new Vector2(cx - 30 * scale, top + 52 * scale);
        var clay = new Vector4(.72f, .40f, .26f, 1);
        draw.AddQuadFilled(pot0, pot1, pot2, pot3, U32(clay));
        draw.AddRectFilled(new(cx - 46 * scale, top - 8 * scale), new(cx + 46 * scale, top + 4 * scale), U32(clay * new Vector4(1.12f, 1.12f, 1.12f, 1)), 3 * scale);
        draw.AddRectFilled(new(cx - 40 * scale, top - 12 * scale), new(cx + 40 * scale, top - 7 * scale), U32(SoilDark), 2 * scale);
        var flower = new Vector2(cx, origin.Y + 40 * scale);
        if (bed.Crop != null)
        {
            draw.AddLine(flower + new Vector2(0, 22 * scale), new Vector2(cx, top - 10 * scale), U32(Healthy * new Vector4(.7f, .7f, .7f, 1)), 3 * scale);
            // Petals in the expected colour around the flower icon.
            for (var p = 0; p < 6; p++)
            {
                var a = p * MathF.Tau / 6;
                draw.AddCircleFilled(flower + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 22 * scale, 13 * scale, U32(petals with { W = .9f }), 20);
            }
            var icon = seeds.Get(bed.Crop).CropIcon;
            if (icon != 0 && Services.Textures.TryGetFromGameIcon(new GameIconLookup(icon), out var shared) && shared != null && shared.TryGetWrap(out var tex, out _))
                draw.AddImageRounded(tex.Handle, flower - new Vector2(16 * scale), flower + new Vector2(16 * scale), Vector2.Zero, Vector2.One, uint.MaxValue, 16 * scale);
            if (Flowers.Random(bed.TargetColor) && bed.Pomace.Count >= 3)
                draw.AddCircle(flower, 38 * scale, U32(Gold with { W = .6f }), 32, 2 * scale);
        }
        else draw.AddText(flower - ImGui.CalcTextSize("+") / 2, U32(Muted), "+");
        ImGui.Dummy(new Vector2(width, 142 * scale));
        // Name and state.
        ImGui.TextColored(Gold, pot.Label);
        ImGui.SameLine();
        if (view != null) Chip(garden.Game.InReach(view.Key) ? L.T("Ao alcance") : L.T("Por perto"), Healthy);
        var state = StateOf(bed, view?.Slots.FirstOrDefault(), now);
        if (bed.Crop == null) ImGui.TextDisabled(L.T("Vazio"));
        else
        {
            ImGui.TextUnformatted(seeds.Name(bed.Crop));
            ImGui.TextColored(bed.Wilted ? Danger : ColorOf(state.Look), bed.Wilted ? L.T("Murchando: cuide já") : state.Line);
        }
        // Target colour and the pomace it still needs (applied ones are ticked).
        var index = Array.IndexOf(Colors, bed.TargetColor);
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        if (ImGui.BeginCombo("###color" + pot.Key, ColorName(bed.TargetColor)))
        {
            foreach (var c in Colors)
            {
                var cs = ImGui.GetCursorScreenPos();
                ImGui.GetWindowDrawList().AddCircleFilled(cs + new Vector2(7, ImGui.GetTextLineHeight() / 2 + 1) * new Vector2(scale, 1), 6 * scale, U32(ColorValue(c)), 12);
                ImGui.SetCursorScreenPos(cs + new Vector2(18 * scale, 0));
                if (ImGui.Selectable(ColorName(c) + (Flowers.Random(c) ? " *" : ""), c == bed.TargetColor)) { bed.TargetColor = c; config.Save(); }
            }
            ImGui.EndCombo();
        }
        foreach (var p in Flowers.Recipe(bed.TargetColor))
        {
            GameIcon(seeds.ItemIcon(p), 18); ImGui.SameLine();
            var done = bed.Pomace.Contains(p);
            if (done) { ImGui.PushStyleColor(ImGuiCol.Text, Success); DrawSymbol(FontAwesomeIcon.Check); ImGui.PopStyleColor(); }
            else ImGui.TextColored(Muted, SeedCatalog.InventoryCount(p).ToString());
            ImGui.SameLine();
        }
        ImGui.NewLine();
        ImGui.BeginDisabled(garden.IsBusy || view == null || !garden.Game.InReach(pot.Key));
        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Tint, L.T("Cuidar deste vaso") + "###care" + pot.Key)) potMessage = garden.CareFor(pot.Key);
        ImGui.EndDisabled();
        ImGui.EndChild();
    }

    // The colour guide as swatches: colour → pomace icons.
    private void DrawColorGuide()
    {
        var scale = ImGuiHelpers.GlobalScale;
        BeginCard("colorGuide");
        CardTitle(FontAwesomeIcon.Swatchbook, L.T("Guia de cores"));
        ImGui.TextDisabled(L.T("Cada pomace acrescenta um pigmento: vermelho, azul ou amarelo (Mountain). Com os três, o jogo sorteia preto, branco ou arco-íris (rosa nas cerejeiras)."));
        foreach (var c in Colors.Where(c => c != FlowerColor.Default))
        {
            var p0 = ImGui.GetCursorScreenPos();
            ImGui.GetWindowDrawList().AddCircleFilled(p0 + new Vector2(10, 10) * scale, 9 * scale, U32(ColorValue(c)), 20);
            ImGui.GetWindowDrawList().AddCircle(p0 + new Vector2(10, 10) * scale, 9 * scale, U32(Muted with { W = .5f }), 20);
            ImGui.Dummy(new Vector2(22 * scale, 20 * scale)); ImGui.SameLine();
            ImGui.AlignTextToFramePadding(); ImGui.TextUnformatted(ColorName(c)); ImGui.SameLine(130 * scale);
            var recipe = Flowers.Recipe(c);
            if (recipe.Count == 0) ImGui.TextDisabled(L.T("padrão (sem pomace)"));
            foreach (var p in recipe) { GameIcon(seeds.ItemIcon(p), 20); ImGui.SameLine(); }
            if (Flowers.Random(c)) ImGui.TextDisabled(L.T("+ sorte"));
            else ImGui.NewLine();
        }
        ImGui.Spacing();
        ImGui.TextDisabled(L.T("Vasos não cruzam sementes. Mudas levam 24 h. Terra Thanalan: 1 buquê; Shroud: até 2. Fish Meal depois da cor só acelera, não muda a cor."));
        EndCard();
    }
}
