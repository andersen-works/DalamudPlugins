using MsqToGc.Shared;

namespace MsqToGc.Coordinator;

public sealed class Rules
{
    public bool StaggerEnabled { get; set; } = true;
    public bool GapEnabled { get; set; } = true;
    public int MinGap { get; set; } = 2;
    public int MaxGap { get; set; } = 6;
    public bool ExclusiveEnabled { get; set; } = true;
    public int ExclusiveLimit { get; set; } = 1;
    public bool NavmeshCountsAsExclusive { get; set; } = true;
    public int LeaseSeconds { get; set; } = 30;
    public bool ProximityEnabled { get; set; } = true;
    public int ProximityDistance { get; set; } = 30;

    public void Normalize()
    {
        MinGap = Math.Clamp(MinGap, 0, 100);
        MaxGap = Math.Clamp(MaxGap, Math.Max(MinGap, 1), 100);
        ExclusiveLimit = Math.Clamp(ExclusiveLimit, 1, 8);
        LeaseSeconds = Math.Clamp(LeaseSeconds, 10, 600);
        ProximityDistance = Math.Clamp(ProximityDistance, 1, 500);
    }
}

public sealed class WindowSettings
{
    public int Order { get; set; }
    public int StartDelayMinutes { get; set; }
    public string Name { get; set; } = "";
}

public sealed record LogEntry(DateTimeOffset Time, string Id, string Name, string Kind, string Text);

public sealed record WindowView(
    StatusReport Report, bool Online, int Order, int StartDelayMinutes, DateTimeOffset? ScheduledStart,
    bool HoldsLease, string? LeaseReason, string? HoldReason, IReadOnlyList<LogEntry> Log);

public sealed record FcSignerView(string Name, bool Online, string State);

public sealed record FcView(FcSettings Settings, string? FounderName, IReadOnlyList<string> Errors, IReadOnlyList<FcSignerView> Signers);

public sealed record StateView(Rules Rules, IReadOnlyList<WindowView> Windows, IReadOnlyCollection<string> LeaseHolders,
    IReadOnlyList<string> LeaseQueue, IReadOnlyList<LogEntry> Log, FcView Fc);

/// <summary>司令塔の判断。通信やファイルに依存しない。呼び出し側で排他すること。</summary>
public sealed class Scheduler
{
    private const int LogLimit = 200;

    private sealed class Window
    {
        public required StatusReport Report;
        public bool Online;
        public DateTimeOffset? ScheduledStart;
        public bool Revoked;
        public bool Violating;
        public string? LeaseReason;
        public string? HoldReason;
        public string? NearLeader;
        public int NearTerritory;
        public readonly List<LogEntry> Log = [];
    }

    private readonly Dictionary<string, Window> windows = [];
    private readonly Dictionary<string, WindowSettings> settings;
    private readonly List<LogEntry> log = [];
    private readonly Action<LogEntry> record;

    public Scheduler(Rules rules, Dictionary<string, WindowSettings> settings, Action<LogEntry>? record = null, FcSettings? fc = null)
    {
        rules.Normalize();
        Rules = rules;
        (Fc = fc ?? new FcSettings()).Normalize();
        this.settings = settings;
        this.record = record ?? (_ => { });
        ApplyRules();
    }

    public Rules Rules { get; private set; }
    public FcSettings Fc { get; private set; }

    public void SetFc(FcSettings fc)
    {
        fc.Normalize();
        Fc = fc;
        Dirty = true;
    }

    private string? FounderName() => Fc.FounderId.Length == 0 ? null
        : windows.TryGetValue(Fc.FounderId, out var w) && w.Report.Name.Length > 0 ? w.Report.Name
        : settings.TryGetValue(Fc.FounderId, out var s) && s.Name.Length > 0 ? s.Name : null;

    private FcView FcView()
    {
        var founder = FounderName();
        var signers = Fc.Signers.Select(name =>
        {
            var w = name.Length == 0 ? null
                : windows.Values.FirstOrDefault(x => x.Online && FcRules.Key(x.Report.Name) == FcRules.Key(name));
            return new FcSignerView(name, w != null, w == null ? "" : w.Report.State.ToString());
        }).ToList();
        return new FcView(Fc, founder, FcRules.Validate(Fc, founder), signers);
    }
    public LeaseManager Leases { get; } = new();
    /// <summary>窓の並びや遅延が変わったので保存が必要。</summary>
    public bool Dirty { get; set; }

    public void SetRules(Rules rules)
    {
        rules.Normalize();
        Rules = rules;
        ApplyRules();
        Dirty = true;
    }

    private void ApplyRules()
    {
        Leases.Limit = Rules.ExclusiveLimit;
        Leases.Ttl = TimeSpan.FromSeconds(Rules.LeaseSeconds);
    }

    public PolicyMessage OnReport(StatusReport r, DateTimeOffset now)
    {
        var s = Settings(r.Id);
        if (r.Name.Length > 0 && s.Name != r.Name) { s.Name = r.Name; Dirty = true; }

        if (!windows.TryGetValue(r.Id, out var w))
        {
            windows[r.Id] = w = new Window { Report = r };
            Add(now, r.Id, "connected", "接続しました", persist: false);
        }
        else
        {
            if (!w.Online) Add(now, r.Id, "connected", "再接続しました", persist: false);
            if (w.Report.State != r.State) Add(now, r.Id, "state", $"{w.Report.State} → {r.State}", persist: false);
        }
        w.Report = r;
        w.Online = true;
        // 手動などですでに動いていれば、予約した開始は取り消す
        if (r.State is not (RunState.Idle or RunState.Failed or RunState.Completed)) w.ScheduledStart = null;

        var leaseGranted = UpdateLease(w, r, now);
        w.HoldReason = Rules.GapEnabled
            ? GapRule.Evaluate(Peers(), r.Id, Rules.MinGap, Rules.MaxGap)
            : null;
        // 署名の依頼を受けてよい設立者。設立者の窓自身には送らない
        var founder = r.Id == Fc.FounderId ? null : FounderName();
        return new PolicyMessage(leaseGranted, w.LeaseReason, w.HoldReason, UpdateProximity(w, r), founder);
    }

    /// <summary>先行する窓が近くにいたら待たせる。待ちは先行の窓が別のマップへ移るまで続ける。</summary>
    private string? UpdateProximity(Window w, StatusReport r)
    {
        var active = r.State is RunState.Running or RunState.WaitingPermit;
        if (w.NearLeader != null)
        {
            // 先行が止まった・切れた場合も解除する（待ち続けないように）
            var keep = Rules.ProximityEnabled && active && r.Territory == w.NearTerritory
                && windows.TryGetValue(w.NearLeader, out var held) && Advancing(held)
                && held.Report.Territory == w.NearTerritory;
            if (!keep) w.NearLeader = null;
        }
        else if (Rules.ProximityEnabled && r.State == RunState.Running && r.Territory != 0
            && !r.InDuty && !r.DutyRunning && !r.HasLease)
        {
            var near = windows.Values.FirstOrDefault(o => o != w && Advancing(o) && !o.Report.InDuty
                && o.Report.Territory == r.Territory && o.Report.World == r.World
                && Ahead(o.Report, r) && !WaitsOn(o, r.Id)
                && Distance(o.Report, r) <= Rules.ProximityDistance);
            if (near != null)
            {
                w.NearLeader = near.Report.Id;
                w.NearTerritory = r.Territory;
            }
        }
        return w.NearLeader == null ? null : $"先行する窓（{Name(w.NearLeader)}）が近いため、別のマップへ移るまで待機";
    }

    private static bool Advancing(Window w) => w.Online
        && (w.Report.State is RunState.Running or RunState.Leveling || w.NearLeader != null);

    private bool Ahead(StatusReport a, StatusReport b) =>
        a.Done != b.Done ? a.Done > b.Done : Settings(a.Id).Order < Settings(b.Id).Order;

    private bool WaitsOn(Window w, string id)
    {
        for (var n = 0; n < windows.Count && w.NearLeader != null; n++)
        {
            if (w.NearLeader == id) return true;
            if (!windows.TryGetValue(w.NearLeader, out w!)) break;
        }
        return false;
    }

    private static float Distance(StatusReport a, StatusReport b) =>
        System.Numerics.Vector3.Distance(new(a.X, a.Y, a.Z), new(b.X, b.Y, b.Z));

    private bool UpdateLease(Window w, StatusReport r, DateTimeOffset now)
    {
        Leases.Expire(now);
        Leases.SetExternal(r.Id, Rules.ExclusiveEnabled && Rules.NavmeshCountsAsExclusive && r.NavBuilding, now);
        w.LeaseReason = null;
        if (!Rules.ExclusiveEnabled)
        {
            Leases.Release(r.Id);
            return true;
        }

        var active = r.State is not (RunState.Idle or RunState.Failed or RunState.Completed);
        if (!r.WantsLease && !(active && r.DutyRunning))
        {
            Leases.Release(r.Id);
            w.Revoked = w.Violating = false;
            return false;
        }

        // すでに中にいる窓は止められないので、上限を超えても持っている扱いにする
        if (!w.Revoked && !Leases.Holds(r.Id) && (r.DutyRunning || (r.HasLease && r.InDuty)))
        {
            if (!r.HasLease && !w.Violating)
            {
                w.Violating = true;
                Add(now, r.Id, "lease-violation", "許可なしで AutoDuty が動いています", persist: true);
            }
            Leases.Claim(r.Id, now);
            return true;
        }

        if (w.Revoked)
        {
            w.LeaseReason = "管理画面でロックを解放されました";
            if (r.InDuty) return false;
            w.Revoked = false;
        }

        if (Leases.Request(r.Id, now)) return true;
        var holder = Leases.Holders.Select(Name).FirstOrDefault() ?? "他の窓のメッシュ生成";
        w.LeaseReason = $"排他区間の空き待ち（使用中: {holder}）";
        return false;
    }

    public void OnEvent(EventMessage e, DateTimeOffset now) =>
        Add(now, e.Id, e.Kind, e.Text, persist: e.Kind is "stopped" or "error" or "stall" or "popup" or "completed");

    /// <summary>接続が切れた。リースは期限切れまで残す。</summary>
    public void OnDisconnect(string id, DateTimeOffset now)
    {
        if (!windows.TryGetValue(id, out var w) || !w.Online) return;
        w.Online = false;
        w.ScheduledStart = null;
        Add(now, id, "disconnected", "接続が切れました", persist: true);
    }

    public void StartAll(DateTimeOffset now)
    {
        foreach (var (id, w) in windows.Where(w => w.Value.Online))
        {
            if (w.Report.State is not (RunState.Idle or RunState.Failed)) continue;
            var delay = Rules.StaggerEnabled ? Settings(id).StartDelayMinutes : 0;
            w.ScheduledStart = now.AddMinutes(delay);
            Add(now, id, "scheduled", delay == 0 ? "開始します" : $"{delay} 分後に開始します", persist: false);
        }
    }

    /// <summary>窓へ送る指示を返す。停止・一時停止は予約した開始も取り消す。</summary>
    public CommandMessage Command(string id, CommandKind command, DateTimeOffset now)
    {
        if (windows.TryGetValue(id, out var w) && command is CommandKind.Stop or CommandKind.Pause) w.ScheduledStart = null;
        Add(now, id, "command", $"指示: {command}", persist: command == CommandKind.Stop);
        return new CommandMessage(command);
    }

    /// <summary>時間経過の処理。開始時刻が来た窓を返す。</summary>
    public IReadOnlyList<string> Tick(DateTimeOffset now)
    {
        Leases.Expire(now);
        var due = windows.Where(w => w.Value.ScheduledStart <= now).Select(w => w.Key).ToList();
        foreach (var id in due) windows[id].ScheduledStart = null;
        return due;
    }

    public void ForceRelease(string id, DateTimeOffset now)
    {
        Leases.Release(id);
        Leases.SetExternal(id, false, now);
        if (windows.TryGetValue(id, out var w)) w.Revoked = true;
        Add(now, id, "force-release", "ロックを強制解放しました", persist: true);
    }

    public void SetWindow(string id, int order, int delayMinutes)
    {
        var s = Settings(id);
        s.Order = order;
        s.StartDelayMinutes = Math.Clamp(delayMinutes, 0, 24 * 60);
        Dirty = true;
    }

    public StateView View(DateTimeOffset now)
    {
        Leases.Expire(now);
        var views = Ordered().Select(x => new WindowView(
            x.Window.Report, x.Window.Online, x.Settings.Order, x.Settings.StartDelayMinutes, x.Window.ScheduledStart,
            Leases.Holds(x.Window.Report.Id), x.Window.LeaseReason, x.Window.HoldReason, x.Window.Log.ToList())).ToList();
        return new StateView(Rules, views, Leases.Holders.ToList(), Leases.Waiting.ToList(), log.ToList(), FcView());
    }

    private IEnumerable<(Window Window, WindowSettings Settings)> Ordered() => windows
        .Select(w => (w.Value, Settings(w.Key)))
        .OrderBy(x => x.Item2.Order).ThenBy(x => x.Item1.Report.Id, StringComparer.Ordinal);

    private List<Peer> Peers() => Ordered().Select(x => new Peer(
        x.Window.Report.Id, x.Window.Report.Name, x.Window.Report.Done,
        x.Window.Online && x.Window.Report.State is RunState.Running or RunState.Leveling or RunState.WaitingPermit or RunState.Paused)).ToList();

    private WindowSettings Settings(string id)
    {
        if (settings.TryGetValue(id, out var s)) return s;
        // 初回は接続順に並べ、10分ずつ開始をずらす
        var order = settings.Count == 0 ? 1 : settings.Values.Max(v => v.Order) + 1;
        settings[id] = s = new WindowSettings { Order = order, StartDelayMinutes = (order - 1) * 10 };
        Dirty = true;
        return s;
    }

    private string Name(string id) => settings.TryGetValue(id, out var s) && s.Name.Length > 0 ? s.Name : id;

    private void Add(DateTimeOffset now, string id, string kind, string text, bool persist)
    {
        var entry = new LogEntry(now, id, Name(id), kind, text);
        Append(log, entry);
        if (windows.TryGetValue(id, out var w)) Append(w.Log, entry);
        if (persist) record(entry);
    }

    private static void Append(List<LogEntry> list, LogEntry entry)
    {
        list.Add(entry);
        if (list.Count > LogLimit) list.RemoveAt(0);
    }
}
