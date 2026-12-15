namespace MsqToGc.Shared;

/// <summary>ある瞬間のゲーム側の状態。</summary>
public sealed record GameSnapshot
{
    public int Level { get; init; }
    public bool CombatJob { get; init; } = true;
    public int Done { get; init; }
    public int Total { get; init; }
    public bool TargetComplete { get; init; }
    public int NextQuestId { get; init; }
    public string NextQuestName { get; init; } = "";
    public int NextQuestLevel { get; init; }
    public bool NextQuestAccepted { get; init; }
    public int Sequence { get; init; }
    public int Step { get; init; }
    public bool Questing { get; init; }
    public float X { get; init; }
    public float Y { get; init; }
    public float Z { get; init; }
    /// <summary>カットシーン・ロード中など。停滞に数えない。</summary>
    public bool Busy { get; init; }
    public bool InDuty { get; init; }
    public bool NavReady { get; init; } = true;
    public bool NavBuilding { get; init; }
    /// <summary>AutoDuty が動いている。</summary>
    public bool DutyRunning { get; init; }
    public bool InCombat { get; init; }
    public int Territory { get; init; }
}

/// <summary>司令塔からの許可。単独動作では常に <see cref="Standalone"/>。</summary>
public sealed record Policy(bool LeaseGranted, string? LeaseReason, string? HoldReason, string? NearReason = null, string? FcFounder = null)
{
    public static readonly Policy Standalone = new(true, null, null);
    public static readonly Policy Pending = new(false, "司令塔の返事待ち", null);
}

public interface IRunnerActions
{
    bool StartQuest(int questId, bool single);
    void StopQuesting();
    void StopDutyRunner();
    void ReloadNavmesh();
    void StartLeveling();
    void EndLeveling();
    void Emit(string kind, string text);
    /// <summary>NPC売却の操作。null なら売却しない。</summary>
    IShop? Shop => null;
}

public sealed record RunnerOptions
{
    public int TargetQuest { get; init; } = 681;
    public TimeSpan StallTimeout { get; init; } = TimeSpan.FromSeconds(180);
    public TimeSpan NotRunningTimeout { get; init; } = TimeSpan.FromSeconds(20);
    public int MaxStallRetries { get; init; } = 3;
    public int MaxLevelingRuns { get; init; } = 10;
    public TimeSpan DutyTimeout { get; init; } = TimeSpan.FromMinutes(60);
    /// <summary>Run を呼んでから AutoDuty が動き出すまでの猶予。</summary>
    public TimeSpan LevelingGrace { get; init; } = TimeSpan.FromSeconds(20);
    /// <summary>この実行で目標クエストを完了したら、持ち物を全部NPCに売る。</summary>
    public bool SellOnComplete { get; init; }
}

public sealed class RunnerMachine(IRunnerActions actions, RunnerOptions options)
{
    /// <summary>排他区間の入口（クエストID, 段階）。Questionable の経路データに依存する。</summary>
    public static readonly IReadOnlySet<(int Quest, int Sequence)> DutyGates =
        new HashSet<(int, int)> { (245, 4), (677, 2), (660, 2), (343, 4) };

    private const int MinLevelingLevel = 15;

    private bool needStart;
    private DateTimeOffset notBefore;
    private (int, int, int, int, int, int, bool) signature;
    private DateTimeOffset signatureSince;
    private DateTimeOffset? notRunningSince;
    private DateTimeOffset? dutySince;
    private int retriesOnQuest;
    private int lastDone = -1;
    private bool leveling;
    private DateTimeOffset? levelingRunStarted;
    private int levelingRuns;
    private DateTimeOffset startedAt;
    private DateTimeOffset? finishedAt;
    private SellRoutine? sale;
    private bool sawIncomplete;

    public RunnerOptions Options => options;
    public RunState State { get; private set; } = RunState.Idle;
    public bool WantsLease { get; private set; }
    public bool HasLease { get; private set; }
    public int StallCount { get; private set; }
    public string LastError { get; private set; } = "";
    public string WaitReason { get; private set; } = "";

    public bool Active => State is RunState.Running or RunState.Leveling or RunState.WaitingPermit or RunState.Selling;

    public TimeSpan Elapsed(DateTimeOffset now) => startedAt == default ? TimeSpan.Zero : (finishedAt ?? now) - startedAt;

    /// <summary>開始要求。呼び出し側は事前チェックをして <see cref="CompletePreCheck"/> を呼ぶ。</summary>
    public bool RequestStart()
    {
        if (State is not (RunState.Idle or RunState.Failed or RunState.Completed)) return false;
        State = RunState.PreCheck;
        LastError = "";
        return true;
    }

    public void CompletePreCheck(IReadOnlyList<string> errors, DateTimeOffset now)
    {
        if (State != RunState.PreCheck) return;
        if (errors.Count > 0)
        {
            Fail("事前チェック: " + string.Join(" / ", errors), now);
            return;
        }
        startedAt = now;
        finishedAt = null;
        StallCount = retriesOnQuest = levelingRuns = 0;
        lastDone = -1;
        leveling = false;
        sale = null;
        sawIncomplete = false;
        Enter(RunState.Running, now);
    }

    /// <summary>手動の売却。目標クエストを完了した窓が止まっているときだけ。</summary>
    /// <returns>始められないときは理由。</returns>
    public string? RequestSell(GameSnapshot s, DateTimeOffset now)
    {
        if (State is not (RunState.Idle or RunState.Failed or RunState.Completed)) return "実行中は売却を始められません。先に停止してください";
        if (!s.TargetComplete) return $"目標クエスト {options.TargetQuest} を完了するまで売却しません";
        if (actions.Shop is not { } shop) return "この窓では売却できません";
        startedAt = now;
        finishedAt = null;
        LastError = "";
        BeginSale(shop);
        return null;
    }

    public void Pause()
    {
        if (!Active) return;
        actions.StopQuesting();
        EndLevelingIfNeeded();
        sale?.Interrupt();
        State = RunState.Paused;
        WaitReason = "手動で一時停止";
    }

    public void Resume(DateTimeOffset now)
    {
        if (State != RunState.Paused) return;
        // 売却の途中で止めた場合は、売り先へ向かうところからやり直す
        if (sale != null && actions.Shop is { } shop) BeginSale(shop);
        else Enter(RunState.Running, now);
    }

    public void Stop(DateTimeOffset now)
    {
        if (State == RunState.Idle) return;
        var wasRunning = Active || State is RunState.Paused or RunState.PreCheck;
        if (wasRunning)
        {
            actions.StopQuesting();
            actions.StopDutyRunner();
            EndLevelingIfNeeded();
            sale?.Interrupt();
            actions.Emit("stopped", "停止しました");
        }
        sale = null;
        State = RunState.Idle;
        WantsLease = HasLease = false;
        WaitReason = "";
        finishedAt ??= now;
    }

    public void Tick(GameSnapshot s, Policy policy, DateTimeOffset now)
    {
        // ダンジョンの中にいる間はリースを持ち続ける
        var keepForDuty = HasLease && (s.InDuty || s.DutyRunning);

        if (State == RunState.Completed)
        {
            if (s.Questing) actions.StopQuesting();
            WantsLease = HasLease = false;
            return;
        }

        if (State == RunState.Selling)
        {
            TickSelling(s, now);
            return;
        }

        if (Active && !s.TargetComplete) sawIncomplete = true;

        if ((Active || State == RunState.Paused) && s.TargetComplete && sale == null)
        {
            actions.StopQuesting();
            EndLevelingIfNeeded();
            actions.Emit("completed", $"目標クエスト {options.TargetQuest} を完了しました");
            // 開始した時点で完了していたキャラの持ち物は、勝手に売らない
            if (options.SellOnComplete && sawIncomplete && actions.Shop is { } shop) BeginSale(shop);
            else Complete(now);
            return;
        }

        if (!Active)
        {
            WantsLease = keepForDuty;
            HasLease = keepForDuty && policy.LeaseGranted;
            return;
        }

        if (lastDone != s.Done)
        {
            if (lastDone >= 0) retriesOnQuest = 0;
            lastDone = s.Done;
        }

        // 先行する窓が近くにいる間の待ち。戦闘・カットシーン・ダンジョンの途中では止めない
        if (policy.NearReason != null && !leveling && !s.InDuty && !s.DutyRunning
            && (State == RunState.WaitingPermit || (!s.Busy && !s.InCombat)))
        {
            WantsLease = HasLease = false;
            Wait(policy.NearReason, s);
            return;
        }

        var atGate = s.NextQuestAccepted && DutyGates.Contains((s.NextQuestId, s.Sequence));
        var between = !s.NextQuestAccepted && !s.InDuty;
        var underLevel = between && s.Level < s.NextQuestLevel;
        if (underLevel && !leveling && policy.HoldReason == null)
        {
            if (s.Level < MinLevelingLevel || !s.CombatJob)
            {
                actions.StopQuesting();
                Fail($"レベル不足（現在 {s.Level}、必要 {s.NextQuestLevel}）。AutoDuty のレベル上げは Lv{MinLevelingLevel} 以上の戦闘職のみ", now);
                return;
            }
            actions.StopQuesting();
            leveling = true;
            levelingRunStarted = null;
        }

        WantsLease = atGate || leveling || keepForDuty;
        HasLease = WantsLease && policy.LeaseGranted;

        // 進行差の待ち: クエストの区切りだけ
        if (policy.HoldReason != null && between && !leveling)
        {
            Wait(policy.HoldReason, s);
            return;
        }

        // 排他区間の待ち: すでに中にいる場合は止めない
        if (WantsLease && !HasLease && !s.InDuty && !s.DutyRunning)
        {
            Wait(policy.LeaseReason ?? "排他区間の空き待ち", s);
            return;
        }

        if (leveling)
        {
            TickLeveling(s, now);
            return;
        }

        if (State != RunState.Running) Enter(RunState.Running, now);
        TickRunning(s, now);
    }

    private void BeginSale(IShop shop)
    {
        sale = new SellRoutine(shop, actions.Emit);
        State = RunState.Selling;
        WaitReason = "持ち物を売却中";
        WantsLease = HasLease = false;
        actions.Emit("sell", "持ち物の売却を始めます");
    }

    private void TickSelling(GameSnapshot s, DateTimeOffset now)
    {
        // カットシーンやロードの間は操作しない
        if (s.Busy || s.InCombat || s.InDuty) return;
        var result = sale!.Tick(now);
        WaitReason = $"持ち物を売却中（{sale.Sold} 件）";
        if (result.Error != null)
        {
            sale.Interrupt();
            sale = null;
            Fail("売却: " + result.Error, now);
        }
        else if (result.Done)
        {
            sale = null;
            Complete(now);
        }
    }

    private void Complete(DateTimeOffset now)
    {
        State = RunState.Completed;
        finishedAt = now;
        WaitReason = "";
        WantsLease = HasLease = false;
    }

    private void TickLeveling(GameSnapshot s, DateTimeOffset now)
    {
        State = RunState.Leveling;
        WaitReason = "";
        var runnerIdle = !s.DutyRunning && !s.InDuty;

        if (s.Level >= s.NextQuestLevel && runnerIdle)
        {
            EndLevelingIfNeeded();
            Enter(RunState.Running, now);
            return;
        }
        if (!runnerIdle)
        {
            CheckDutyTimeout(s, now);
            return;
        }
        dutySince = null;
        if (levelingRunStarted is { } t && now - t < options.LevelingGrace) return;
        if (levelingRuns >= options.MaxLevelingRuns)
        {
            EndLevelingIfNeeded();
            Fail($"AutoDuty を {options.MaxLevelingRuns} 回実行してもレベルが足りません", now);
            return;
        }
        levelingRuns++;
        levelingRunStarted = now;
        actions.StartLeveling();
    }

    private void TickRunning(GameSnapshot s, DateTimeOffset now)
    {
        if (needStart)
        {
            if (now < notBefore || s.Busy) return;
            // ダンジョン内で Questionable が動いていれば呼び直さない
            if (!(s.Questing && (s.InDuty || s.DutyRunning)))
            {
                var single = s.NextQuestId == options.TargetQuest;
                if (!actions.StartQuest(s.NextQuestId, single))
                    actions.Emit("warning", $"Questionable がクエスト {s.NextQuestId} を開始できませんでした");
            }
            needStart = false;
            ResetStallTimer(s, now);
            return;
        }

        if (s.InDuty || s.DutyRunning)
        {
            ResetStallTimer(s, now);
            CheckDutyTimeout(s, now);
            return;
        }
        dutySince = null;

        if (s.Busy || s.NavBuilding)
        {
            ResetStallTimer(s, now);
            return;
        }

        if (s.Questing) notRunningSince = null;
        else notRunningSince ??= now;

        var current = Signature(s);
        if (current != signature)
        {
            signature = current;
            signatureSince = now;
        }

        var stalled = now - signatureSince >= options.StallTimeout;
        var halted = notRunningSince is { } since && now - since >= options.NotRunningTimeout;
        if (!stalled && !halted) return;

        StallCount++;
        retriesOnQuest++;
        var why = halted ? "Questionable が停止したまま" : $"{options.StallTimeout.TotalSeconds:0}秒間進展なし";
        actions.StopQuesting();
        if (retriesOnQuest > options.MaxStallRetries)
        {
            Fail($"{s.NextQuestName}（{s.NextQuestId} 段階{s.Sequence}）で{why}。再開を{options.MaxStallRetries}回試しました", now);
            return;
        }
        actions.Emit("stall", $"{why}: {s.NextQuestName} 再開 {retriesOnQuest}/{options.MaxStallRetries}");
        if (!s.NavReady) actions.ReloadNavmesh();
        needStart = true;
        notBefore = now + TimeSpan.FromSeconds(3);
    }

    private void CheckDutyTimeout(GameSnapshot s, DateTimeOffset now)
    {
        dutySince ??= now;
        if (now - dutySince < options.DutyTimeout) return;
        actions.StopQuesting();
        actions.StopDutyRunner();
        EndLevelingIfNeeded();
        Fail($"コンテンツが {options.DutyTimeout.TotalMinutes:0} 分以内に終わりません", now);
    }

    private void Wait(string reason, GameSnapshot s)
    {
        if (State != RunState.WaitingPermit || s.Questing) actions.StopQuesting();
        State = RunState.WaitingPermit;
        WaitReason = reason;
    }

    private void Enter(RunState state, DateTimeOffset now)
    {
        State = state;
        WaitReason = "";
        needStart = true;
        notBefore = now;
        notRunningSince = null;
        dutySince = null;
    }

    private void ResetStallTimer(GameSnapshot s, DateTimeOffset now)
    {
        signature = Signature(s);
        signatureSince = now;
        notRunningSince = null;
    }

    private static (int, int, int, int, int, int, bool) Signature(GameSnapshot s) =>
        (s.NextQuestId, s.Sequence, s.Step, (int)MathF.Round(s.X / 2), (int)MathF.Round(s.Y / 2), (int)MathF.Round(s.Z / 2), s.Questing);

    private void EndLevelingIfNeeded()
    {
        if (!leveling) return;
        leveling = false;
        levelingRunStarted = null;
        actions.EndLeveling();
    }

    private void Fail(string reason, DateTimeOffset now)
    {
        State = RunState.Failed;
        LastError = reason;
        WaitReason = "";
        WantsLease = HasLease = false;
        finishedAt = now;
        actions.Emit("error", reason);
    }
}
