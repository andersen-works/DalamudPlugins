using System;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace SubmarineLogSheet;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/sublog";

    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;

    public Configuration Config { get; }
    internal Exporter Exporter { get; }

    private readonly WindowSystem windowSystem = new("SubmarineLogSheet");
    private readonly ConfigWindow configWindow;
    private DateTime nextRun = DateTime.UtcNow.AddSeconds(30);

    public Plugin()
    {
        Config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Exporter = new Exporter(this);
        configWindow = new ConfigWindow(this);
        windowSystem.AddWindow(configWindow);

        CommandManager.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "設定を開く。「/sublog send」で今すぐ送信。",
        });

        PluginInterface.UiBuilder.Draw += windowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi += OpenConfig;
        PluginInterface.UiBuilder.OpenMainUi += OpenConfig;
        Framework.Update += OnUpdate;
    }

    private void OpenConfig() => configWindow.IsOpen = true;

    private void OnUpdate(IFramework framework)
    {
        if (DateTime.UtcNow < nextRun)
            return;

        nextRun = DateTime.UtcNow.AddMinutes(Math.Clamp(Config.IntervalMinutes, 1, 120));
        if (Config.Enabled && !string.IsNullOrWhiteSpace(Config.WebAppUrl))
            Exporter.RunInBackground(false);
    }

    private void OnCommand(string command, string args)
    {
        if (args.Trim().Equals("send", StringComparison.OrdinalIgnoreCase))
            Exporter.RunInBackground(true);
        else
            configWindow.Toggle();
    }

    public void SaveConfig() => PluginInterface.SavePluginConfig(Config);

    public void Dispose()
    {
        Framework.Update -= OnUpdate;
        PluginInterface.UiBuilder.Draw -= windowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi -= OpenConfig;
        PluginInterface.UiBuilder.OpenMainUi -= OpenConfig;
        windowSystem.RemoveAllWindows();
        CommandManager.RemoveHandler(Command);
        Exporter.Dispose();
    }
}
