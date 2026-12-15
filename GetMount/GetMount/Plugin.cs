using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using GetMount.Data;
using GetMount.Farming;
using GetMount.Ipc;
using GetMount.Windows;

namespace GetMount;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/getmount";

    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IDutyState DutyState { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private readonly WindowSystem windows = new("GetMount");
    private readonly MainWindow mainWindow;
    private readonly MountCatalog catalog;
    private readonly FarmController farm;
    private readonly FateWatcher fate = new();
    private readonly ExchangeNotifier notifier;
    private DateTime nextFarmUpdate;
    private DateTime nextNotifyCheck;

    public Plugin()
    {
        var config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        var shops = new ShopCostResolver();
        var autoDuty = new AutoDutyIpc();

        catalog = new MountCatalog(new FfxivCollectClient(PluginInterface.GetPluginConfigDirectory()));
        farm = new FarmController(autoDuty, config);
        notifier = new ExchangeNotifier(catalog, shops, config);
        mainWindow = new MainWindow(
            config, catalog, shops, new AetheryteResolver(), autoDuty, new LifestreamIpc(), farm, fate);
        windows.AddWindow(mainWindow);

        CommandManager.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "マウント一覧を開きます。/getmount stop で周回を停止します。",
        });

        PluginInterface.UiBuilder.Draw += windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi += OpenMainWindow;
        PluginInterface.UiBuilder.OpenConfigUi += OpenMainWindow;
        Framework.Update += OnUpdate;
        DutyState.DutyCompleted += OnDutyCompleted;

        catalog.Reload();
    }

    internal static void Notify(string message) => ChatGui.Print(message, "GetMount");

    private void OnCommand(string command, string args)
    {
        if (args.Trim().Equals("stop", StringComparison.OrdinalIgnoreCase))
        {
            farm.Stop();
            fate.Stop();
            return;
        }

        mainWindow.Toggle();
    }

    private void OpenMainWindow() => mainWindow.IsOpen = true;

    private void OnUpdate(IFramework framework)
    {
        if (!ClientState.IsLoggedIn)
        {
            notifier.Reset();
            return;
        }

        var now = DateTime.UtcNow;
        if (now >= nextFarmUpdate)
        {
            nextFarmUpdate = now.AddMilliseconds(500);
            farm.Update();
            fate.Update();
        }

        if (now >= nextNotifyCheck)
        {
            nextNotifyCheck = now.AddSeconds(5);
            notifier.Update();
        }
    }

    private void OnDutyCompleted(Dalamud.Game.DutyState.IDutyStateEventArgs args) => farm.OnDutyCompleted();

    public void Dispose()
    {
        Framework.Update -= OnUpdate;
        DutyState.DutyCompleted -= OnDutyCompleted;
        PluginInterface.UiBuilder.Draw -= windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= OpenMainWindow;
        PluginInterface.UiBuilder.OpenConfigUi -= OpenMainWindow;
        CommandManager.RemoveHandler(Command);
        windows.RemoveAllWindows();
        farm.Stop();
        fate.Stop();
        catalog.Dispose();
    }
}
