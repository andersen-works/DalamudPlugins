namespace MsqToGc.Shared;

public sealed record Identity(string Id, string Name, string World, string Job, string Area);

public sealed record PreCheckResult(IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings);

/// <summary>ゲーム（または模擬）への窓口。</summary>
public interface IGameAdapter : IRunnerActions
{
    /// <summary>ログインしていなければ null。</summary>
    (Identity Identity, GameSnapshot Snapshot)? Read();
    PreCheckResult PreCheck();
    /// <summary>自分の画面にだけ出す表示。</summary>
    void Tell(string text);
}

/// <summary>1窓分の指揮役。ステートマシンと司令塔の間をつなぐ。</summary>
public sealed class WindowAgent
{
    private static readonly TimeSpan ReportInterval = TimeSpan.FromSeconds(3);

    private readonly IGameAdapter game;
    private readonly ICoordinatorLink link;
    private Policy policy = Policy.Pending;
    private bool? wasConnected;
    private DateTimeOffset createdAt;
    private DateTimeOffset lastReport;
    private object? lastKey;
    private string id = "";

    public WindowAgent(IGameAdapter game, ICoordinatorLink link, RunnerOptions options)
    {
        this.game = game;
        this.link = link;
        Machine = new RunnerMachine(new Forwarder(this), options);
    }

    public RunnerMachine Machine { get; }
    public bool Standalone => wasConnected == false;
    public StatusReport? LastStatus { get; private set; }
    /// <summary>署名の依頼を受けてよい設立者の名前。司令塔から届く。</summary>
    public string? FcFounder => policy.FcFounder;

    /// <summary>出来事を、ログ・画面表示・司令塔の記録に回す。</summary>
    public void Notify(string kind, string text)
    {
        game.Emit(kind, text);
        game.Tell(text);
        link.Send(new EventMessage(id, kind, text));
    }

    public void Command(CommandKind command, DateTimeOffset now)
    {
        switch (command)
        {
            case CommandKind.Start:
                if (game.Read() == null || !Machine.RequestStart()) break;
                var check = game.PreCheck();
                foreach (var w in check.Warnings) game.Tell("注意: " + w);
                Machine.CompletePreCheck(check.Errors, now);
                break;
            case CommandKind.Pause: Machine.Pause(); break;
            case CommandKind.Resume: Machine.Resume(now); break;
            case CommandKind.Stop: Machine.Stop(now); break;
        }
    }

    /// <summary>持ち物の売却を手動で始める。</summary>
    public void Sell(DateTimeOffset now)
    {
        if (game.Read() is not var (_, snapshot)) return;
        if (Machine.RequestSell(snapshot, now) is { } reason) game.Tell(reason);
    }

    public void Tick(DateTimeOffset now)
    {
        if (createdAt == default) createdAt = now;

        var read = game.Read();
        if (read is not var (identity, s))
        {
            if (Machine.State != RunState.Idle) Machine.Stop(now);
            return;
        }
        id = identity.Id;

        // 起動直後は接続を少し待ってから単独動作と判断する
        var connected = link.Connected;
        while (link.TryReceive(out var message))
        {
            if (message is PolicyMessage p) policy = new Policy(p.LeaseGranted, p.LeaseReason, p.HoldReason, p.NearReason, p.FcFounder);
            else if (message is CommandMessage c) Command(c.Command, now);
        }

        if (!connected)
        {
            policy = Policy.Pending;
            if (wasConnected == true || (wasConnected == null && now - createdAt > TimeSpan.FromSeconds(8)))
            {
                wasConnected = false;
                game.Tell("司令塔に接続できないため、単独で動作します（ずらし制御なし）。");
            }
        }
        else if (wasConnected != true)
        {
            if (wasConnected == false) game.Tell("司令塔に接続しました。");
            wasConnected = true;
            policy = Policy.Pending;
        }

        var effective = connected ? policy : wasConnected == false ? Policy.Standalone : Policy.Pending;
        Machine.Tick(s, effective, now);

        LastStatus = new StatusReport
        {
            Id = identity.Id,
            Name = identity.Name,
            World = identity.World,
            Job = identity.Job,
            Area = identity.Area,
            Level = s.Level,
            QuestId = s.NextQuestId,
            QuestName = s.NextQuestName,
            Sequence = s.Sequence,
            Step = s.Step,
            Done = s.Done,
            Total = s.Total,
            State = Machine.State,
            StallCount = Machine.StallCount,
            LastError = Machine.LastError,
            WaitReason = Machine.WaitReason,
            ElapsedSeconds = (long)Machine.Elapsed(now).TotalSeconds,
            WantsLease = Machine.WantsLease,
            HasLease = Machine.HasLease,
            InDuty = s.InDuty,
            DutyRunning = s.DutyRunning,
            NavBuilding = s.NavBuilding,
            Territory = s.Territory,
            X = s.X,
            Y = s.Y,
            Z = s.Z,
        };

        // 状態が変わったらすぐ、そうでなければ数秒ごと
        var key = (Machine.State, Machine.WantsLease, Machine.HasLease, s.Done, s.NextQuestAccepted, s.NavBuilding, s.DutyRunning, s.Territory);
        if (!key.Equals(lastKey) || now - lastReport >= ReportInterval)
        {
            lastKey = key;
            lastReport = now;
            link.Send(new ReportMessage(LastStatus));
        }
    }

    /// <summary>ステートマシンの出来事を、画面表示と司令塔の記録にも回す。</summary>
    private sealed class Forwarder(WindowAgent agent) : IRunnerActions
    {
        public bool StartQuest(int questId, bool single) => agent.game.StartQuest(questId, single);
        public void StopQuesting() => agent.game.StopQuesting();
        public void StopDutyRunner() => agent.game.StopDutyRunner();
        public void ReloadNavmesh() => agent.game.ReloadNavmesh();
        public void StartLeveling() => agent.game.StartLeveling();
        public void EndLeveling() => agent.game.EndLeveling();
        public IShop? Shop => agent.game.Shop;

        public void Emit(string kind, string text) => agent.Notify(kind, text);
    }
}
