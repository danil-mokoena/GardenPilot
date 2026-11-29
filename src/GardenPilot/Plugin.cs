using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using GardenPilot.Core;

namespace GardenPilot;

public sealed class Plugin : IDalamudPlugin
{
    private const string Usage = "/gardenpilot | care | stop | status";
    private readonly Configuration config;
    private readonly GardenService garden;
    private readonly Ipc ipc;
    private readonly MainWindow window;
    private readonly WorldMarkers markers;
    private DateTime lastError = DateTime.MinValue;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Services>();
        config = pluginInterface.GetPluginConfig() as Configuration ?? new();
        Localization.Apply(config.Language);
        garden = new(config);
        ipc = new(garden);
        window = new(config, garden);
        markers = new(config, garden);
        Services.Commands.AddHandler("/gardenpilot", new CommandInfo(OnCommand) { HelpMessage = Usage });
        Services.Framework.Update += Update;
        Services.Plugin.UiBuilder.Draw += markers.Draw;
        Services.Plugin.UiBuilder.Draw += window.Draw;
        Services.Plugin.UiBuilder.OpenMainUi += window.Open;
        Services.Plugin.UiBuilder.OpenConfigUi += window.Open;
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "": window.Toggle(); break;
            case "care": garden.StartCare(); Services.Chat.Print("GardenPilot: " + garden.Status); break;
            case "stop": garden.Stop(L.T("pedido pelo jogador")); break;
            case "status": Services.Chat.Print("GardenPilot: " + garden.Status + " · " + garden.Summary); break;
            default: Services.Chat.Print(Usage); break;
        }
    }

    private void Update(IFramework framework)
    {
        try { garden.Update(); }
        catch (Exception ex)
        {
            garden.Stop(ex.Message);
            if (DateTime.UtcNow - lastError > TimeSpan.FromSeconds(10)) { lastError = DateTime.UtcNow; Services.Log.Error(ex, "GardenPilot update failed"); }
        }
    }

    public void Dispose()
    {
        Services.Framework.Update -= Update;
        Services.Plugin.UiBuilder.Draw -= markers.Draw;
        Services.Plugin.UiBuilder.Draw -= window.Draw;
        Services.Plugin.UiBuilder.OpenMainUi -= window.Open;
        Services.Plugin.UiBuilder.OpenConfigUi -= window.Open;
        Services.Commands.RemoveHandler("/gardenpilot");
        ipc.Dispose();
        garden.Dispose();
    }
}
