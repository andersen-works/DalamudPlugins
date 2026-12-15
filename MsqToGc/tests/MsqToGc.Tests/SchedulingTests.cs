using MsqToGc.Coordinator;
using MsqToGc.Shared;

namespace MsqToGc.Tests;

public class SchedulingTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static Peer P(string id, int done, bool on = true) => new(id, id, done, on);

    [Fact]
    public void GapRuleHoldsFollowerAndLeader()
    {
        List<Peer> peers = [P("a", 3), P("b", 2), P("c", 0)];
        Assert.Null(GapRule.Evaluate(peers, "a", 2, 6));
        Assert.NotNull(GapRule.Evaluate(peers, "b", 2, 6));
        Assert.NotNull(GapRule.Evaluate([P("a", 10), P("b", 3)], "a", 2, 6));
        // 参加していない窓は比較しない
        Assert.Null(GapRule.Evaluate([P("a", 3, false), P("b", 2)], "b", 2, 6));
    }

    [Fact]
    public void GapRuleNeverHoldsEveryone()
    {
        var random = new Random(1);
        for (var n = 0; n < 5000; n++)
        {
            var min = random.Next(0, 5);
            var max = Math.Max(1, min + random.Next(0, 5));
            List<Peer> peers = [P("a", random.Next(20)), P("b", random.Next(20)), P("c", random.Next(20))];
            Assert.Contains(peers, p => GapRule.Evaluate(peers, p.Id, min, max) == null);
        }
    }

    [Fact]
    public void LeaseIsExclusiveFifoAndExpires()
    {
        var leases = new LeaseManager();
        Assert.True(leases.Request("a", T0));
        Assert.False(leases.Request("b", T0.AddSeconds(1)));
        Assert.False(leases.Request("c", T0.AddSeconds(2)));
        leases.Release("a");
        Assert.False(leases.Request("c", T0.AddSeconds(3)));
        Assert.True(leases.Request("b", T0.AddSeconds(4)));
        // b が更新しなくなる（窓が落ちた）
        Assert.False(leases.Request("c", T0.AddSeconds(20)));
        Assert.True(leases.Request("c", T0.AddSeconds(40)));
        Assert.False(leases.Holds("b"));
    }

    [Fact]
    public void NavmeshBuildOccupiesASlotForOthersOnly()
    {
        var leases = new LeaseManager();
        leases.SetExternal("a", true, T0);
        Assert.False(leases.Request("b", T0));
        Assert.True(leases.Request("a", T0));
    }

    [Fact]
    public void ForceReleaseLetsTheNextWindowIn()
    {
        var s = new Scheduler(new Rules { GapEnabled = false }, []);
        var a = new StatusReport { Id = "a", State = RunState.Running, WantsLease = true, HasLease = true, InDuty = true };
        var b = new StatusReport { Id = "b", State = RunState.WaitingPermit, WantsLease = true };
        Assert.True(s.OnReport(a, T0).LeaseGranted);
        Assert.False(s.OnReport(b, T0).LeaseGranted);
        s.ForceRelease("a", T0);
        Assert.False(s.OnReport(a, T0.AddSeconds(1)).LeaseGranted);
        Assert.True(s.OnReport(b, T0.AddSeconds(2)).LeaseGranted);
    }

    [Fact]
    public void FollowerWaitsUntilTheLeaderLeavesTheMap()
    {
        var s = new Scheduler(new Rules { GapEnabled = false }, []);
        StatusReport At(string id, int done, int map, float x, RunState state = RunState.Running) =>
            new() { Id = id, Done = done, Territory = map, X = x, State = state };
        s.OnReport(At("a", 5, 1, 0), T0);
        Assert.NotNull(s.OnReport(At("b", 4, 1, 10), T0).NearReason);
        Assert.Null(s.OnReport(At("a", 5, 1, 0), T0).NearReason);
        // 離れただけでは再開しない
        s.OnReport(At("a", 5, 1, 500), T0);
        Assert.NotNull(s.OnReport(At("b", 4, 1, 10, RunState.WaitingPermit), T0).NearReason);
        s.OnReport(At("a", 5, 2, 0), T0);
        Assert.Null(s.OnReport(At("b", 4, 1, 10, RunState.WaitingPermit), T0).NearReason);
    }

    [Fact]
    public void ProximityWaitEndsWhenTheLeaderStopsAdvancing()
    {
        var s = new Scheduler(new Rules { GapEnabled = false }, []);
        var a = new StatusReport { Id = "a", Done = 5, Territory = 1, State = RunState.Running };
        var b = new StatusReport { Id = "b", Done = 4, Territory = 1, State = RunState.Running };
        s.OnReport(a, T0);
        Assert.NotNull(s.OnReport(b, T0).NearReason);
        s.OnDisconnect("a", T0);
        Assert.Null(s.OnReport(b with { State = RunState.WaitingPermit }, T0).NearReason);
    }

    [Fact]
    public void StartAllHonoursDelays()
    {
        var s = new Scheduler(new Rules(), []);
        foreach (var id in new[] { "a", "b", "c" }) s.OnReport(new StatusReport { Id = id }, T0);
        s.StartAll(T0);
        Assert.Equal(["a"], s.Tick(T0));
        Assert.Empty(s.Tick(T0.AddMinutes(9)));
        Assert.Equal(["b"], s.Tick(T0.AddMinutes(10)));
        s.Command("c", CommandKind.Stop, T0.AddMinutes(11));
        Assert.Empty(s.Tick(T0.AddMinutes(30)));
    }

    /// <summary>3窓を実際の WindowAgent + Scheduler で最後まで回す。</summary>
    private sealed class MemoryLink : ICoordinatorLink
    {
        public Scheduler? Scheduler;
        public DateTimeOffset Now;
        private readonly Queue<Message> inbox = new();
        public bool Connected { get; set; } = true;
        public void Send(Message message)
        {
            if (!Connected) return;
            if (message is ReportMessage r) inbox.Enqueue(Scheduler!.OnReport(r.Report, Now));
            else if (message is EventMessage e) Scheduler!.OnEvent(e, Now);
        }
        public bool TryReceive(out Message message) => inbox.TryDequeue(out message!);
        public void Dispose() { }
    }

    [Fact]
    public void ThreeWindowsFinishWithoutSharingTheDungeon()
    {
        var events = new List<LogEntry>();
        var scheduler = new Scheduler(new Rules(), [], events.Add);
        var windows = new[] { "1", "2", "3" }.Select(id =>
        {
            var game = new SimulatedGame(id, id);
            var link = new MemoryLink { Scheduler = scheduler, Now = T0 };
            return (game, link, agent: new WindowAgent(game, link, new RunnerOptions()));
        }).ToList();

        var now = T0;
        foreach (var w in windows) w.agent.Command(CommandKind.Start, now);
        for (var t = 0; t < 3000 && windows.Any(w => w.agent.Machine.State != RunState.Completed); t++)
        {
            now = now.AddSeconds(1);
            foreach (var w in windows)
            {
                w.link.Now = now;
                w.game.Advance();
                w.agent.Tick(now);
            }
            Assert.True(windows.Count(w => w.game.InDuty) <= 1, $"t={t} に複数窓がダンジョン内");
        }

        Assert.All(windows, w => Assert.Equal(RunState.Completed, w.agent.Machine.State));
        Assert.All(windows, w => Assert.False(w.game.Questing));
        Assert.Equal(3, events.Count(e => e.Kind == "completed"));
        Assert.DoesNotContain(events, e => e.Kind is "error" or "stall" or "lease-violation");
    }

    [Fact]
    public void DroppedWindowReleasesItsLock()
    {
        var scheduler = new Scheduler(new Rules { GapEnabled = false }, []);
        scheduler.OnReport(new StatusReport { Id = "a", State = RunState.Running, WantsLease = true }, T0);
        scheduler.OnDisconnect("a", T0.AddSeconds(1));
        var b = new StatusReport { Id = "b", State = RunState.WaitingPermit, WantsLease = true };
        Assert.False(scheduler.OnReport(b, T0.AddSeconds(10)).LeaseGranted);
        Assert.False(scheduler.OnReport(b, T0.AddSeconds(25)).LeaseGranted);
        Assert.True(scheduler.OnReport(b, T0.AddSeconds(31)).LeaseGranted);
    }

    private sealed class LoggedOutGame : IGameAdapter
    {
        public (Identity Identity, GameSnapshot Snapshot)? Read() => null;
        public PreCheckResult PreCheck() => new([], []);
        public bool StartQuest(int questId, bool single) => false;
        public void StopQuesting() { }
        public void StopDutyRunner() { }
        public void ReloadNavmesh() { }
        public void StartLeveling() { }
        public void EndLeveling() { }
        public void Emit(string kind, string text) { }
        public void Tell(string text) { }
    }

    [Fact]
    public void StartWhileLoggedOutStaysIdle()
    {
        var agent = new WindowAgent(new LoggedOutGame(), new MemoryLink { Connected = false }, new RunnerOptions());
        agent.Command(CommandKind.Start, T0);
        Assert.Equal(RunState.Idle, agent.Machine.State);
    }

    [Fact]
    public void RunsAloneWhenThereIsNoCoordinator()
    {
        var game = new SimulatedGame("1", "1");
        var messages = new List<string>();
        game.Log = messages.Add;
        var agent = new WindowAgent(game, new MemoryLink { Connected = false }, new RunnerOptions());
        agent.Command(CommandKind.Start, T0);
        for (var t = 1; t < 1000 && agent.Machine.State != RunState.Completed; t++)
        {
            game.Advance();
            agent.Tick(T0.AddSeconds(t));
        }
        Assert.Equal(RunState.Completed, agent.Machine.State);
        Assert.True(agent.Standalone);
        Assert.Single(messages, m => m.Contains("単独で動作"));
    }
}
