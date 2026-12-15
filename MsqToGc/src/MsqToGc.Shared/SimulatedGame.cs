namespace MsqToGc.Shared;

/// <summary>ゲームなしで動作確認するための模擬。クエストは一定の tick 数で完了する。</summary>
public sealed class SimulatedGame(string id, string name, int ticksPerQuest = 4, int dutyTicks = 6) : IGameAdapter
{
    // リムサのチェーンのうち、排他区間の確認に必要な並びを残した縮約版
    private static readonly (int Id, int Level)[] Quests =
    [
        (107, 1), (108, 1), (462, 4), (397, 10), (414, 14), (546, 14), (674, 14), (245, 15), (676, 15),
        (677, 16), (678, 16), (660, 17), (509, 17), (574, 19), (343, 20), (511, 20), (681, 20),
    ];

    private int progress;
    private bool accepted;
    private int sequence;
    private int dutyLeft;
    private int moved;

    public int Done { get; private set; }
    public bool Questing { get; private set; }
    public bool Stuck { get; set; }
    public bool InDuty => dutyLeft > 0;
    public int Level { get; set; } = 20;
    public Action<string>? Log { get; set; }

    /// <summary>ゲーム内の時間を1つ進める。</summary>
    public void Advance()
    {
        if (!Questing || Stuck || Done >= Quests.Length) return;
        var quest = Quests[Done].Id;
        if (dutyLeft > 0)
        {
            if (--dutyLeft == 0) sequence = 255;
            return;
        }
        moved++;
        if (!accepted)
        {
            accepted = true;
            sequence = 1;
            progress = 0;
            return;
        }
        progress++;
        var gate = RunnerMachine.DutyGates.FirstOrDefault(g => g.Quest == quest);
        if (gate != default && sequence < gate.Sequence)
        {
            sequence = gate.Sequence;
            return;
        }
        if (gate != default && sequence == gate.Sequence)
        {
            dutyLeft = dutyTicks;
            return;
        }
        if (progress < ticksPerQuest) return;
        Done++;
        accepted = false;
        sequence = 0;
        if (quest == 681) Questing = false;
    }

    public (Identity Identity, GameSnapshot Snapshot)? Read()
    {
        var next = Quests[Math.Min(Done, Quests.Length - 1)];
        return (new Identity(id, name, "Simulated", "斧術士", InDuty ? "ダンジョン" : "リムサ・ロミンサ"), new GameSnapshot
        {
            Level = Level,
            Done = Done,
            Total = Quests.Length,
            TargetComplete = Done >= Quests.Length,
            NextQuestId = next.Id,
            NextQuestName = $"quest {next.Id}",
            NextQuestLevel = next.Level,
            NextQuestAccepted = accepted,
            Sequence = sequence,
            Questing = Questing,
            X = moved * 3,
            InDuty = InDuty,
            DutyRunning = InDuty,
        });
    }

    public PreCheckResult PreCheck() => new([], []);
    public bool StartQuest(int questId, bool single) { Questing = true; return true; }
    public void StopQuesting() => Questing = false;
    public void StopDutyRunner() => dutyLeft = 0;
    public void ReloadNavmesh() { }
    public void StartLeveling() => Level++;
    public void EndLeveling() { }
    public void Emit(string kind, string text) { }
    public void Tell(string text) => Log?.Invoke($"[{name}] {text}");
}
