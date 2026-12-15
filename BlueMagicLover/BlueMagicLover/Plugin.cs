using BlueMagicLover.Automation;
using BlueMagicLover.Combat;
using BlueMagicLover.Data;
using BlueMagicLover.Windows;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;

namespace BlueMagicLover;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IObjectTable Objects { get; private set; } = null!;
    [PluginService] internal static ITargetManager Targets { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/bluemagiclover";
    private const string ShortCommandName = "/bml";

    private readonly WindowSystem windowSystem = new("BlueMagicLover");
    private readonly MainWindow mainWindow;

    internal Configuration Configuration { get; }
    internal SpellCatalog Catalog { get; }
    internal LearnController Combat { get; }
    internal Runner Runner { get; }
    internal Tasks Tasks { get; }

    public Plugin()
    {
        ECommonsMain.Init(PluginInterface, this);
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Catalog = new SpellCatalog();
        Combat = new LearnController(Configuration, Catalog);
        Runner = new Runner();
        Tasks = new Tasks(Configuration, Catalog, Runner, Combat);

        mainWindow = new MainWindow(this);
        windowSystem.AddWindow(mainWindow);

        const string help = "ウィンドウを開閉します。start: 自動実行 / assist: ラーニング支援の切り替え / stop: 停止";
        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand) { HelpMessage = help });
        CommandManager.AddHandler(ShortCommandName, new CommandInfo(OnCommand) { HelpMessage = help });

        PluginInterface.UiBuilder.Draw += windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += mainWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi += mainWindow.Toggle;
    }

    internal static void Notify(string message)
    {
        Chat.Print($"[BML] {message}");
        Log.Information(message);
    }

    internal void ToggleAssist()
    {
        if (Runner.Running)
        {
            Notify("自動実行中は切り替えできません。");
            return;
        }

        if (Combat.Active)
            Combat.Stop();
        else
            Combat.Start(automatic: false);
        Notify(Combat.Active ? "ラーニング支援をオンにしました。" : "ラーニング支援をオフにしました。");
    }

    internal void StopAll()
    {
        Runner.Stop("停止しました。");
        Combat.Stop();
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= mainWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi -= mainWindow.Toggle;
        windowSystem.RemoveAllWindows();
        CommandManager.RemoveHandler(CommandName);
        CommandManager.RemoveHandler(ShortCommandName);
        Runner.Dispose();
        Combat.Dispose();
        ECommonsMain.Dispose();
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "start":
                if (!Runner.Running)
                    Combat.Stop();
                Runner.Start("すべて", Tasks.All());
                break;
            case "assist":
                ToggleAssist();
                break;
            case "stop":
                StopAll();
                break;
            default:
                mainWindow.Toggle();
                break;
        }
    }
}
