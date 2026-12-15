using MsqToGc.Shared;

namespace MsqToGc.Tests;

public class RunnerMachineTests
{
    private sealed class Actions : IRunnerActions
    {
        public List<string> Calls { get; } = [];
        public bool StartQuest(int questId, bool single) { Calls.Add($"start {questId} {single}"); return true; }
        public void StopQuesting() => Calls.Add("stop");
        public void StopDutyRunner() => Calls.Add("stopDuty");
        public void ReloadNavmesh() => Calls.Add("reload");
        public void StartLeveling() => Calls.Add("level");
        public void EndLeveling() => Calls.Add("endLevel");
        public void Emit(string kind, string text) => Calls.Add("emit " + kind);
        public int Count(string call) => Calls.Count(c => c == call);
    }

    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset At(int seconds) => T0.AddSeconds(seconds);

    private static GameSnapshot Snap => new()
    {
        Level = 20, Total = 39, NextQuestId = 245, NextQuestLevel = 15, NextQuestAccepted = true,
        Sequence = 1, Questing = true,
    };

    private static (RunnerMachine, Actions) Started()
    {
        var actions = new Actions();
        var machine = new RunnerMachine(actions, new RunnerOptions());
        Assert.True(machine.RequestStart());
        machine.CompletePreCheck([], T0);
        return (machine, actions);
    }

    [Fact]
    public void PreCheckFailureStopsWithReason()
    {
        var actions = new Actions();
        var machine = new RunnerMachine(actions, new RunnerOptions());
        machine.RequestStart();
        machine.CompletePreCheck(["AutoDuty がありません"], T0);
        Assert.Equal(RunState.Failed, machine.State);
        Assert.Contains("AutoDuty", machine.LastError);
    }

    [Fact]
    public void StartsQuestionableThenCompletesAndKeepsItStopped()
    {
        var (m, a) = Started();
        m.Tick(Snap, Policy.Standalone, At(1));
        Assert.Contains("start 245 False", a.Calls);

        m.Tick(Snap with { TargetComplete = true }, Policy.Standalone, At(2));
        Assert.Equal(RunState.Completed, m.State);
        var stops = a.Count("stop");
        m.Tick(Snap with { TargetComplete = true, Questing = true }, Policy.Standalone, At(3));
        Assert.Equal(stops + 1, a.Count("stop"));
    }

    [Fact]
    public void TargetQuestRunsAsSingleQuest()
    {
        var (m, a) = Started();
        m.Tick(Snap with { NextQuestId = 681 }, Policy.Standalone, At(1));
        Assert.Contains("start 681 True", a.Calls);
    }

    [Fact]
    public void WaitsAtDutyGateUntilLeaseIsGranted()
    {
        var (m, a) = Started();
        var gate = Snap with { Sequence = 4 };
        m.Tick(gate, new Policy(false, "空き待ち", null), At(1));
        Assert.Equal(RunState.WaitingPermit, m.State);
        Assert.True(m.WantsLease);
        Assert.Equal("空き待ち", m.WaitReason);

        m.Tick(gate with { Questing = false }, new Policy(true, null, null), At(2));
        m.Tick(gate with { Questing = false }, new Policy(true, null, null), At(3));
        Assert.Equal(RunState.Running, m.State);
        Assert.Contains("start 245 False", a.Calls);

        // ダンジョンを出るまでは持ち続け、出たら返す
        m.Tick(gate with { Sequence = 255, InDuty = true }, new Policy(true, null, null), At(4));
        Assert.True(m.WantsLease);
        m.Tick(gate with { Sequence = 255 }, new Policy(true, null, null), At(5));
        Assert.False(m.WantsLease);
    }

    [Fact]
    public void GapHoldAppliesOnlyBetweenQuests()
    {
        var (m, _) = Started();
        var hold = new Policy(false, null, "進行差");
        m.Tick(Snap, hold, At(1));
        Assert.Equal(RunState.Running, m.State);
        m.Tick(Snap with { NextQuestAccepted = false }, hold, At(2));
        Assert.Equal(RunState.WaitingPermit, m.State);
    }

    [Fact]
    public void StallRetriesThenFails()
    {
        var (m, a) = Started();
        for (var t = 1; t <= 1000 && m.State != RunState.Failed; t++)
            m.Tick(Snap with { NavReady = false }, Policy.Standalone, At(t));
        Assert.Equal(RunState.Failed, m.State);
        Assert.Equal(4, m.StallCount);
        Assert.Equal(3, a.Count("emit stall"));
        Assert.Contains("reload", a.Calls);
    }

    [Fact]
    public void CutscenesAndDutiesAreNotStalls()
    {
        var (m, _) = Started();
        m.Tick(Snap, Policy.Standalone, At(1));
        for (var t = 2; t < 600; t++) m.Tick(Snap with { Busy = true }, Policy.Standalone, At(t));
        for (var t = 600; t < 1200; t++) m.Tick(Snap with { InDuty = true }, Policy.Standalone, At(t));
        Assert.Equal(0, m.StallCount);
    }

    [Fact]
    public void LevelsWithAutoDutyThenReturns()
    {
        var (m, a) = Started();
        var low = Snap with { NextQuestAccepted = false, Level = 15, NextQuestLevel = 16, Questing = false };
        m.Tick(low, Policy.Standalone, At(1));
        Assert.Equal(RunState.Leveling, m.State);
        Assert.Equal(1, a.Count("level"));
        m.Tick(low with { Level = 16 }, Policy.Standalone, At(60));
        Assert.Equal(RunState.Running, m.State);
        Assert.Equal(1, a.Count("endLevel"));
    }

    [Fact]
    public void UnderLevel15CannotLevel()
    {
        var (m, _) = Started();
        m.Tick(Snap with { NextQuestAccepted = false, Level = 9, NextQuestLevel = 10 }, Policy.Standalone, At(1));
        Assert.Equal(RunState.Failed, m.State);
    }

    [Fact]
    public void PausedWindowStaysPausedWhenCoordinatorIsLost()
    {
        var (m, _) = Started();
        m.Pause();
        m.Tick(Snap, Policy.Standalone, At(1));
        Assert.Equal(RunState.Paused, m.State);
        m.Resume(At(2));
        Assert.Equal(RunState.Running, m.State);
    }
}
