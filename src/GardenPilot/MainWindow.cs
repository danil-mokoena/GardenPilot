using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using GardenPilot.Core;
using System.Numerics;
using System.Reflection;

namespace GardenPilot;

internal sealed partial class MainWindow(Configuration config, GardenService garden)
{
    private enum Page { Garden, Pots, Planner, Seeds, Guide, Diagnostics, About, Settings }
    private Page page;
    private bool open;
    private readonly SeedCatalog seeds = new();
    private static readonly string Version = typeof(Plugin).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(Plugin).Assembly.GetName().Version!.ToString(3);
    private readonly ISharedImmediateTexture logo = Services.Textures.GetFromManifestResource(Assembly.GetExecutingAssembly(), "GardenPilot.Assets.logo.png");
    private readonly ISharedImmediateTexture cat = Services.Textures.GetFromManifestResource(Assembly.GetExecutingAssembly(), "GardenPilot.Assets.cat.png");
    private static readonly Stack<(Vector2 Origin, float Width)> cards = new();

    public void Open() => open = true;
    public void Toggle() => open = !open;

    public void Draw()
    {
        if (!open) return;
        theme = UiTheme.Find(config.Theme);
        seeds.EnsureBuilt();
        RefreshInventory();
        var scale = ImGuiHelpers.GlobalScale;
        ImGui.SetNextWindowSize(new Vector2(1000, 720) * scale, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(780, 520) * scale, new(float.MaxValue, float.MaxValue));
        PushTheme();
        try
        {
            if (ImGui.Begin("GardenPilot###GardenPilotMain", ref open, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
            { PaintClassicBackground(true); DrawShell(); }
            ImGui.End();
        }
        finally { ImGui.PopStyleColor(20); ImGui.PopStyleVar(5); }
    }

    private void DrawShell()
    {
        var scale = ImGuiHelpers.GlobalScale;
        ImGui.BeginChild("navigation", new Vector2(176 * scale, 0), false);
        CenterNext(58 * scale);
        if (logo.TryGetWrap(out var texture, out _)) ImGui.Image(texture.Handle, new(58 * scale)); else ImGui.Dummy(new(58 * scale));
        CenteredText("G A R D E N P I L O T", 170 * scale);
        CenteredText("By Mokoena", 170 * scale);
        ImGui.Spacing(); ImGui.Separator();
        NavSection(L.T("JARDIM"));
        NavItem(Page.Garden, FontAwesomeIcon.Leaf, L.T("Jardim"));
        NavItem(Page.Pots, FontAwesomeIcon.Palette, L.T("Vasos"));
        NavItem(Page.Planner, FontAwesomeIcon.ProjectDiagram, L.T("Planejador"));
        NavItem(Page.Seeds, FontAwesomeIcon.Seedling, L.T("Sementes"));
        NavItem(Page.Guide, FontAwesomeIcon.BookOpen, L.T("Guia"));
        NavItem(Page.Diagnostics, FontAwesomeIcon.Stethoscope, L.T("Diagnóstico"));
        var navRow = 32 * scale + ImGui.GetStyle().ItemSpacing.Y;
        var footer = navRow * 2 + ImGui.GetTextLineHeightWithSpacing() + ImGui.GetStyle().ItemSpacing.Y * 3;
        if (ImGui.GetContentRegionAvail().Y > footer) ImGui.SetCursorPosY(ImGui.GetCursorPosY() + ImGui.GetContentRegionAvail().Y - footer);
        NavItem(Page.About, FontAwesomeIcon.Heart, L.T("Sobre"));
        NavItem(Page.Settings, FontAwesomeIcon.Cog, L.T("Configurações"));
        ImGui.Separator();
        ImGui.TextDisabled(Version);
        ImGui.EndChild();
        ImGui.SameLine();
        var margin = CardPadding * scale;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + margin);
        ImGui.BeginChild("page", new Vector2(-margin, 0), false);
        ImGui.PushItemWidth(Math.Min(260 * scale, ImGui.GetContentRegionAvail().X * .5f));
        if (page is Page.Garden or Page.Pots or Page.Planner) DrawGardenStatus();
        switch (page)
        {
            case Page.Pots: PageTitle(L.T("Vasos"), L.T("Flores dentro de casa: escolha a cor e o GardenPilot aplica o pomace certo enquanto cuida.")); DrawPotsPage(); break;
            case Page.Garden: PageTitle(L.T("Jardim"), L.T("Seus canteiros como estão agora: o que cresce, o que precisa de cuidado e o que já pode ser colhido.")); DrawGardenPage(); break;
            case Page.Planner: PageTitle(L.T("Planejador"), L.T("Escolha a semente que você quer: o GardenPilot monta os cruzamentos, o canteiro e a ordem de plantio.")); DrawPlanner(); break;
            case Page.Seeds: PageTitle(L.T("Sementes"), L.T("Todas as sementes conhecidas, quantas você tem e como obtê-las.")); DrawSeeds(); break;
            case Page.Guide: PageTitle(L.T("Guia"), L.T("Como o cruzamento funciona no jogo.")); DrawGuide(); break;
            case Page.Diagnostics: PageTitle(L.T("Diagnóstico"), L.T("O que o GardenPilot lê do jogo, para conferir antes de deixá-lo agir.")); DrawGardenStatus(); DrawDiagnostics(); break;
            case Page.About: DrawAbout(); break;
            case Page.Settings: PageTitle(L.T("Configurações"), L.T("Idioma e aparência.")); DrawSettings(); break;
        }
        ImGui.PopItemWidth();
        ImGui.EndChild();
    }

    // Inventory counts are refreshed twice a second while the window is open, never in the background.
    private readonly Dictionary<string, int> inventory = new(StringComparer.Ordinal);
    private DateTime lastInventory = DateTime.MinValue;
    private void RefreshInventory()
    {
        if (DateTime.UtcNow - lastInventory < TimeSpan.FromSeconds(.5)) return;
        lastInventory = DateTime.UtcNow;
        var loggedIn = Services.Client.IsLoggedIn;
        foreach (var key in CrossData.AllSeeds(CrossData.Rules))
            inventory[key] = loggedIn ? SeedCatalog.InventoryCount(seeds.Get(key).ItemId) : 0;
    }
    private int Held(string key) => inventory.GetValueOrDefault(key);

    private IEnumerable<string> Available() =>
        config.Owned.Concat(config.UseInventory ? inventory.Where(p => p.Value > 0).Select(p => p.Key) : []);

    private void DrawSettings()
    {
        BeginCard("language");
        var language = Math.Max(0, Array.IndexOf(Localization.Codes, config.Language));
        ImGui.SetNextItemWidth(240 * ImGuiHelpers.GlobalScale);
        if (ImGui.Combo(L.T("Idioma"), ref language, Localization.Names, Localization.Names.Length))
        { config.Language = Localization.Codes[language]; Localization.Apply(config.Language); config.Save(); }
        ImGui.TextWrapped(L.T("Auto usa o idioma do cliente. Português (Brasil) e espanhol são escolhas manuais. Os nomes das sementes seguem sempre o idioma do cliente."));
        EndCard();
        DrawAppearanceSettings();
    }

    // Same layout as FatePilot's About: logo and name, tagline, the cat portrait and the Ko-fi button.
    private void DrawAbout()
    {
        var scale = ImGuiHelpers.GlobalScale;
        ImGui.Spacing();
        CenterNext(210 * scale);
        ImGui.BeginGroup();
        if (logo.TryGetWrap(out var texture, out _)) ImGui.Image(texture.Handle, new(42 * scale)); else ImGui.Dummy(new(42 * scale));
        ImGui.SameLine();
        ImGui.BeginGroup();
        ImGui.TextColored(Gold, "G A R D E N P I L O T");
        ImGui.TextDisabled("By Mokoena");
        ImGui.EndGroup();
        ImGui.EndGroup();
        ImGui.Spacing();
        CenteredText(L.T("Um plano para cada semente. Um jardim cuidado do jeito certo."), 550 * scale);
        ImGui.Spacing();
        var portraitSize = new Vector2(192 * scale);
        CenterNext(portraitSize.X);
        var portraitPosition = ImGui.GetCursorScreenPos();
        if (cat.TryGetWrap(out var catTexture, out _))
            ImGui.GetWindowDrawList().AddImageRounded(catTexture.Handle, portraitPosition, portraitPosition + portraitSize,
                Vector2.Zero, Vector2.One, 0xFFFFFFFF, 14 * scale);
        ImGui.Dummy(portraitSize);
        ImGui.Spacing();
        var supportWidth = Dalamud.Interface.Components.ImGuiComponents.GetIconButtonWithTextWidth(FontAwesomeIcon.Heart, "Buy my cat a treat");
        CenterNext(supportWidth);
        ImGui.PushStyleColor(ImGuiCol.Button, (Gold * .42f) with { W = 1 });
        if (Dalamud.Interface.Components.ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Heart, "Buy my cat a treat"))
            Dalamud.Utility.Util.OpenLink("https://ko-fi.com/mokoena");
        ImGui.PopStyleColor();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("ko-fi.com/mokoena");
        ImGui.Spacing();
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
        CenteredText(L.T("Configurações locais. Sem telemetria própria, conta ou envio de dados pelo GardenPilot."), 560 * scale);
        ImGui.PopStyleColor();
        ImGui.Spacing();
        if (ImGui.CollapsingHeader(L.T("Detalhes do plugin") + "###aboutDetails"))
        {
            CenteredText(L.T("Plugin independente para Dalamud. Versão experimental {0}.", Version), 560 * scale);
            CenteredText(L.T("O GardenPilot planeja os cruzamentos e cuida do jardim: rega, colhe e planta pelos menus do próprio jogo, um canteiro por vez, só quando você pede (ou o FatePilot pede). Ele nunca envia nada para lugar nenhum e não coleta telemetria."), 560 * scale);
            CenteredText(L.T("Os dados de sementes e cruzamentos vêm do ffxivgardening.com (2 793 pares confirmados pela comunidade) e ficam embutidos no plugin. Alguns pares têm dois resultados possíveis; o plano avisa quando isso acontece."), 560 * scale);
            CenteredText(L.T("Compilação e testes locais não substituem a validação dentro do jogo."), 560 * scale);
            CenteredText("/gardenpilot   /gardenpilot care   /gardenpilot stop   /gardenpilot status", 560 * scale);
        }
    }

    // ---- shared look (same building blocks as FatePilot) ----

    private static void PushTheme()
    {
        var scale = ImGuiHelpers.GlobalScale;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14, 12) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(10, 8) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(9, 5) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 5f * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 8f * scale);
        var t = theme;
        ImGui.PushStyleColor(ImGuiCol.WindowBg, t.Window);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, t.Child);
        ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(.91f, .91f, .89f, 1));
        ImGui.PushStyleColor(ImGuiCol.TextDisabled, new Vector4(.59f, .64f, .71f, 1));
        ImGui.PushStyleColor(ImGuiCol.Border, t.Border);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, t.Frame);
        ImGui.PushStyleColor(ImGuiCol.Button, t.Button);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, t.ButtonHovered);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, t.ButtonActive);
        ImGui.PushStyleColor(ImGuiCol.CheckMark, t.Accent);
        ImGui.PushStyleColor(ImGuiCol.SliderGrab, t.Accent);
        ImGui.PushStyleColor(ImGuiCol.Header, t.Header);
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, t.HeaderHovered);
        ImGui.PushStyleColor(ImGuiCol.Tab, t.Tab);
        ImGui.PushStyleColor(ImGuiCol.TabHovered, t.TabHovered);
        ImGui.PushStyleColor(ImGuiCol.TabActive, t.TabActive);
        ImGui.PushStyleColor(ImGuiCol.TitleBg, t.TitleBg);
        ImGui.PushStyleColor(ImGuiCol.TitleBgActive, t.TitleActive);
        ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, t.AccentBright);
        ImGui.PushStyleColor(ImGuiCol.Separator, t.Border);
    }

    private static readonly Vector4 Success = new(.36f, .82f, .58f, 1);
    private static readonly Vector4 Danger = new(.95f, .45f, .38f, 1);
    private static readonly Vector4 Muted = new(.65f, .70f, .77f, 1);
    private const float CardPadding = 14f;

    private static void CenterNext(float width) => ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, (ImGui.GetContentRegionAvail().X - width) / 2));

    private static void CenteredText(string text, float maximumWidth)
    {
        var width = Math.Min(ImGui.GetContentRegionAvail().X, maximumWidth);
        var measured = ImGui.CalcTextSize(text, false, width);
        CenterNext(Math.Min(width, measured.X));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
    }

    private static void NavSection(string label)
    {
        ImGui.Dummy(new Vector2(0, 6 * ImGuiHelpers.GlobalScale));
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 11 * ImGuiHelpers.GlobalScale);
        ImGui.PushStyleColor(ImGuiCol.Text, Muted with { W = .7f });
        ImGui.TextUnformatted(label);
        ImGui.PopStyleColor();
    }

    private void NavItem(Page target, FontAwesomeIcon icon, string label)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var origin = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var selected = page == target;
        if (ImGui.Selectable("###nav" + target, selected, ImGuiSelectableFlags.None, new Vector2(width, 32 * scale))) page = target;
        var after = ImGui.GetCursorScreenPos();
        if (selected) ImGui.GetWindowDrawList().AddRectFilled(origin, origin + new Vector2(3 * scale, 32 * scale), U32(Gold));
        ImGui.SetCursorScreenPos(origin + new Vector2(11, 7) * scale);
        ImGui.PushStyleColor(ImGuiCol.Text, selected ? Gold : new Vector4(.63f, .68f, .75f, 1));
        DrawSymbol(icon);
        ImGui.PopStyleColor();
        ImGui.SameLine(); ImGui.TextUnformatted(label);
        ImGui.SetCursorScreenPos(after);
    }

    private static void DrawSymbol(FontAwesomeIcon icon)
    {
        ImGui.PushFont(UiBuilder.IconFont);
        ImGui.TextUnformatted(icon.ToIconString());
        ImGui.PopFont();
    }

    private static void Chip(string text, Vector4 color)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var padding = new Vector2(7, 2) * scale;
        var size = ImGui.CalcTextSize(text) + padding * 2;
        var origin = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(origin, origin + size, U32(color with { W = .16f }), size.Y / 2);
        draw.AddRect(origin, origin + size, U32(color with { W = .55f }), size.Y / 2);
        draw.AddText(origin + padding, U32(color), text);
        ImGui.Dummy(size);
    }

    private static void PushPrimaryButton()
    {
        ImGui.PushStyleColor(ImGuiCol.Button, theme.Primary);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, theme.PrimaryHovered);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, theme.PrimaryActive);
        ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(.08f, .07f, .06f, 1));
    }

    private static void CardTitle(FontAwesomeIcon icon, string title)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, Gold);
        DrawSymbol(icon); ImGui.SameLine(); ImGui.TextUnformatted(title);
        ImGui.PopStyleColor();
        ImGui.Dummy(new Vector2(0, 2 * ImGuiHelpers.GlobalScale));
    }

    private static void EmptyState(FontAwesomeIcon icon, string text)
    {
        ImGui.Spacing();
        ImGui.PushStyleColor(ImGuiCol.Text, Muted with { W = .8f });
        var width = ImGui.CalcTextSize(text).X + ImGui.GetTextLineHeight() + ImGui.GetStyle().ItemSpacing.X;
        CenterNext(Math.Min(width, ImGui.GetContentRegionAvail().X));
        DrawSymbol(icon); ImGui.SameLine(); ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
        ImGui.Spacing();
    }

    private static void PageTitle(string title, string subtitle)
    {
        ImGui.TextColored(Gold, title);
        ImGui.TextWrapped(subtitle);
        ImGui.Spacing();
    }

    private static float CardWidth() =>
        Math.Max(1, ImGui.GetContentRegionAvail().X - (cards.Count > 0 ? CardPadding * ImGuiHelpers.GlobalScale : 0));

    private static void BeginCard(string id)
    {
        var width = ImGui.GetContentRegionAvail().X;
        var pad = CardPadding * ImGuiHelpers.GlobalScale;
        cards.Push((ImGui.GetCursorScreenPos(), width));
        ImGui.PushID(id); ImGui.BeginGroup();
        ImGui.Dummy(new Vector2(width, pad - ImGui.GetStyle().ItemSpacing.Y));
        ImGui.Indent(pad); ImGui.BeginGroup();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - pad);
    }

    private static void EndCard()
    {
        var pad = CardPadding * ImGuiHelpers.GlobalScale;
        ImGui.PopTextWrapPos(); ImGui.EndGroup(); ImGui.Unindent(pad);
        ImGui.Dummy(new Vector2(0, pad - ImGui.GetStyle().ItemSpacing.Y)); ImGui.EndGroup();
        var card = cards.Pop();
        ImGui.GetWindowDrawList().AddRect(card.Origin, new Vector2(card.Origin.X + card.Width, ImGui.GetItemRectMax().Y),
            ImGui.GetColorU32(ImGuiCol.Border), 8 * ImGuiHelpers.GlobalScale);
        ImGui.PopID(); ImGui.Spacing();
    }

    private static void GameIcon(uint iconId, float size = 24)
    {
        var pixels = size * ImGuiHelpers.GlobalScale;
        if (iconId != 0 && Services.Textures.TryGetFromGameIcon(new GameIconLookup(iconId), out var shared)
            && shared != null && shared.TryGetWrap(out var texture, out _))
            ImGui.Image(texture.Handle, new Vector2(pixels));
        else
            ImGui.Dummy(new Vector2(pixels));
    }

    private void SeedLabel(string key, float size = 24)
    {
        var info = seeds.Get(key);
        GameIcon(info.Icon, size); ImGui.SameLine(); ImGui.AlignTextToFramePadding(); ImGui.TextUnformatted(info.Name);
    }

    private static void Help(string text)
    {
        ImGui.SameLine();
        ImGui.TextDisabled("(?)");
        if (ImGui.IsItemHovered())
        {
            ImGui.BeginTooltip(); ImGui.PushTextWrapPos(420 * ImGuiHelpers.GlobalScale);
            ImGui.TextUnformatted(text); ImGui.PopTextWrapPos(); ImGui.EndTooltip();
        }
    }
}
