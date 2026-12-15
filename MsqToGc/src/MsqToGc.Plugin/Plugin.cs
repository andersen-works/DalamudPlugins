using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using MsqToGc.Shared;

namespace MsqToGc.Plugin;

internal sealed class Services
{
    [PluginService] public IDalamudPluginInterface Interface { get; private set; } = null!;
    [PluginService] public ICommandManager Commands { get; private set; } = null!;
    [PluginService] public IFramework Framework { get; private set; } = null!;
    [PluginService] public IClientState ClientState { get; private set; } = null!;
    [PluginService] public IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] public IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] public ICondition Condition { get; private set; } = null!;
    [PluginService] public IDataManager Data { get; private set; } = null!;
    [PluginService] public IChatGui Chat { get; private set; } = null!;
    [PluginService] public IGameGui GameGui { get; private set; } = null!;
    [PluginService] public IPluginLog Log { get; private set; } = null!;
}

/// <summary>ログイン中の1キャラ分。</summary>
internal sealed class Session(ulong contentId, CharacterConfig config, CoordinatorLink link, WindowAgent agent) : IDisposable
{
    public ulong ContentId => contentId;
    public CharacterConfig Config => config;
    public CoordinatorLink Link => link;
    public WindowAgent Agent => agent;
    public void Dispose() => link.Dispose();
}

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/msqgc";

    private readonly Services services;
    private readonly Ipc ipc;
    private readonly WindowSystem windows = new("MsqToGc");
    private readonly MainWindow window;
    private readonly PopupWatcher popups;
    private long lastTick;

    internal Session? Session { get; private set; }

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        services = pluginInterface.Create<Services>()!;
        ipc = new Ipc(services.Interface, services.Log);
        popups = new PopupWatcher(services, ipc);
        window = new MainWindow(this);
        windows.AddWindow(window);

        services.Commands.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "/msqgc start | stop | status | pause | resume | sell（引数なしで画面を開く）",
        });
        services.Interface.UiBuilder.Draw += windows.Draw;
        services.Interface.UiBuilder.OpenMainUi += window.Toggle;
        services.Interface.UiBuilder.OpenConfigUi += window.Toggle;
        services.Framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        services.Framework.Update -= OnUpdate;
        services.Interface.UiBuilder.Draw -= windows.Draw;
        services.Interface.UiBuilder.OpenMainUi -= window.Toggle;
        services.Interface.UiBuilder.OpenConfigUi -= window.Toggle;
        services.Commands.RemoveHandler(CommandName);
        windows.RemoveAllWindows();
        // 指揮役がいなくなるので、動かしていたものは止める
        CloseSession();
    }

    internal void Command(CommandKind command) => Session?.Agent.Command(command, DateTimeOffset.Now);

    internal void ApplySettings()
    {
        if (Session is not { } session) return;
        session.Config.Save(services.Interface.GetPluginConfigDirectory(), session.ContentId);
        CloseSession();
    }

    private void OnUpdate(IFramework framework)
    {
        if (Environment.TickCount64 - lastTick < 250) return;
        lastTick = Environment.TickCount64;
        try
        {
            var contentId = services.ClientState.IsLoggedIn && services.PlayerState.IsLoaded
                ? services.PlayerState.ContentId : 0;
            if (Session != null && Session.ContentId != contentId) CloseSession();
            if (contentId == 0) return;
            Session ??= OpenSession(contentId);
            Session.Agent.Tick(DateTimeOffset.Now);
            popups.Tick(Session.Agent, DateTimeOffset.Now);
        }
        catch (Exception e)
        {
            services.Log.Error(e, "update failed");
            lastTick = Environment.TickCount64 + 5000;
        }
    }

    private Session OpenSession(ulong contentId)
    {
        var config = CharacterConfig.Load(services.Interface.GetPluginConfigDirectory(), contentId);
        if (!Uri.TryCreate(config.CoordinatorUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("ws" or "wss"))
            uri = new Uri(new CharacterConfig().CoordinatorUrl);
        var link = new CoordinatorLink(uri, config.Token);
        var agent = new WindowAgent(new GameAdapter(services, ipc, config), link, new RunnerOptions
        {
            TargetQuest = config.TargetQuest,
            StallTimeout = TimeSpan.FromSeconds(Math.Max(30, config.StallSeconds)),
            MaxStallRetries = Math.Max(0, config.MaxStallRetries),
            SellOnComplete = config.SellOnComplete,
        });
        return new Session(contentId, config, link, agent);
    }

    private void CloseSession()
    {
        if (Session is not { } session) return;
        Session = null;
        session.Agent.Machine.Stop(DateTimeOffset.Now);
        session.Dispose();
    }

    private void OnCommand(string command, string arguments)
    {
        switch (arguments.Trim().ToLowerInvariant())
        {
            case "start": Command(CommandKind.Start); break;
            case "stop": Command(CommandKind.Stop); break;
            case "pause": Command(CommandKind.Pause); break;
            case "resume": Command(CommandKind.Resume); break;
            case "status": PrintStatus(); break;
            case "sell": Session?.Agent.Sell(DateTimeOffset.Now); break;
            default: window.Toggle(); break;
        }
    }

    private void PrintStatus()
    {
        var s = Session?.Agent.LastStatus;
        if (s == null)
        {
            services.Chat.Print("[MsqToGc] ログインしていません");
            return;
        }
        services.Chat.Print($"[MsqToGc] {s.State} {s.Done}/{s.Total} {s.QuestName}({s.QuestId}) 段階{s.Sequence} " +
                            $"停滞{s.StallCount}回 {(Session!.Agent.Standalone ? "単独動作" : "司令塔に接続")}");
        if (s.WaitReason.Length > 0) services.Chat.Print("[MsqToGc] " + s.WaitReason);
        if (s.LastError.Length > 0) services.Chat.Print("[MsqToGc] 最後のエラー: " + s.LastError);
    }
}
