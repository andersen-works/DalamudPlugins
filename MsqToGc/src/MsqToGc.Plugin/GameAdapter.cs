using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using MsqToGc.Shared;

namespace MsqToGc.Plugin;

/// <summary>ゲームの状態を読み、他プラグインを動かす。フレームワークのスレッドから呼ぶこと。</summary>
internal sealed class GameAdapter(Services services, Ipc ipc, CharacterConfig config) : IGameAdapter
{
    private static readonly string[] Required = ["Questionable", "vnavmesh", "Lifestream", "TextAdvance", "BossMod", "AutoDuty"];

    /// <summary>サスタシャ、タムタラ、カッパーベル、イフリート討滅戦。</summary>
    private static readonly uint[] DutyCfcIds = [4, 2, 3, 56];

    private IReadOnlyList<QuestSlot> chain = [];
    private int chainOpening;
    private Ipc.StepData? step;
    private long stepReadAt;
    private (float X, float Y, float Z) position;

    public unsafe (Identity Identity, GameSnapshot Snapshot)? Read()
    {
        var player = services.PlayerState;
        if (!services.ClientState.IsLoggedIn || !player.IsLoaded) return null;

        var slots = Chain();
        var done = 0;
        QuestSlot? next = null;
        foreach (var slot in slots)
        {
            if (slot.Ids.Any(IsComplete)) done++;
            else next ??= slot;
        }

        var accepted = 0;
        var manager = QuestManager.Instance();
        if (next != null) accepted = next.Ids.FirstOrDefault(id => manager->IsQuestAccepted((ushort)id));
        var nextId = accepted != 0 ? accepted : next?.Ids[0] ?? config.TargetQuest;

        // Questionable は呼ぶたびにデバッグログを出すので間引く
        if (Environment.TickCount64 - stepReadAt > 2000)
        {
            stepReadAt = Environment.TickCount64;
            step = ipc.QuestionableStep();
        }

        var condition = services.Condition;
        var local = services.ObjectTable.LocalPlayer;
        if (local != null) position = (local.Position.X, local.Position.Y, local.Position.Z);

        var job = player.ClassJob.Value;
        var area = services.Data.GetExcelSheet<TerritoryType>().GetRowOrDefault(services.ClientState.TerritoryType)
            ?.PlaceName.ValueNullable?.Name.ExtractText() ?? "";

        var snapshot = new GameSnapshot
        {
            Level = player.Level,
            CombatJob = job.Role != 0,
            Done = done,
            Total = slots.Count,
            TargetComplete = IsComplete(config.TargetQuest),
            NextQuestId = nextId,
            NextQuestName = next?.Name ?? "",
            NextQuestLevel = next?.Level ?? 0,
            NextQuestAccepted = accepted != 0,
            Sequence = accepted != 0 ? QuestManager.GetQuestSequence((ushort)accepted) : 0,
            Step = step?.Step ?? 0,
            Questing = ipc.QuestionableRunning(),
            X = position.X,
            Y = position.Y,
            Z = position.Z,
            Busy = local == null || condition.Any(ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51,
                ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78, ConditionFlag.OccupiedInCutSceneEvent,
                ConditionFlag.WaitingForDuty),
            InDuty = condition.Any(ConditionFlag.BoundByDuty, ConditionFlag.BoundByDuty56),
            NavReady = ipc.NavReady(),
            // 0 より大きい = キャッシュ読み込みではなく生成が進んでいる
            NavBuilding = ipc.NavBuildProgress() > 0,
            DutyRunning = !ipc.AutoDutyStopped(),
            InCombat = condition[ConditionFlag.InCombat],
            Territory = (int)services.ClientState.TerritoryType,
        };

        var identity = new Identity(player.ContentId.ToString(), player.CharacterName,
            player.HomeWorld.ValueNullable?.Name.ExtractText() ?? "", job.Name.ExtractText(), area);
        return (identity, snapshot);
    }

    public unsafe PreCheckResult PreCheck()
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        var loaded = services.Interface.InstalledPlugins.Where(p => p.IsLoaded).Select(p => p.InternalName).ToHashSet();
        var missing = Required.Where(r => !loaded.Contains(r)).ToList();
        if (missing.Count > 0) errors.Add("読み込まれていないプラグイン: " + string.Join(", ", missing));
        if (loaded.Contains("BossModReborn")) errors.Add("BossMod Reborn を無効にしてください");

        if (!QuestChain.GrandCompanyQuests.Contains(config.TargetQuest))
            errors.Add("目標クエストは 680 / 681 / 682 のいずれかです");
        if (Chain().Count == 0) errors.Add("クエストの流れを計算できません");

        if (services.PlayerState.ClassJob.Value.Role == 0) errors.Add("戦闘職に切り替えてください");

        var company = PlayerState.Instance()->GrandCompany;
        var wanted = config.TargetQuest switch { 681 => 1, 680 => 2, _ => 3 };
        if (company != 0 && company != wanted) errors.Add("すでに別のグランドカンパニーに所属しています");

        var questionable = Path.Combine(services.Interface.ConfigFile.DirectoryName!, "Questionable.json");
        if (File.Exists(questionable))
        {
            var result = PreCheckRules.CheckQuestionable(File.ReadAllText(questionable),
                services.PlayerState.ContentId.ToString(), config.TargetQuest, chainOpening == 107);
            errors.AddRange(result.Errors);
            warnings.AddRange(result.Warnings);
        }
        else errors.Add("Questionable の設定ファイルがありません");

        if (loaded.Contains("AutoDuty"))
        {
            var conditions = services.Data.GetExcelSheet<ContentFinderCondition>();
            foreach (var id in DutyCfcIds)
            {
                var duty = conditions.GetRow(id);
                if (!ipc.AutoDutyHasPath(duty.TerritoryType.RowId))
                    errors.Add($"AutoDuty に経路がありません: {duty.Name.ExtractText()}");
            }
        }
        return new PreCheckResult(errors, warnings);
    }

    public IShop Shop { get; } = new ShopAdapter(services, ipc);

    public bool StartQuest(int questId, bool single) => ipc.StartQuest(questId.ToString(), single);

    public void StopQuesting() => ipc.StopQuestionable();

    public void StopDutyRunner()
    {
        ipc.AutoDutyStop();
        ipc.LifestreamAbort();
    }

    public void ReloadNavmesh() => ipc.NavReload();

    public void StartLeveling()
    {
        ipc.AutoDutySetConfig("Meta.Unsynced", "False");
        ipc.AutoDutySetConfig("Meta.DutyModeEnum", "Support");
        ipc.AutoDutyLevelingMode(1);
        ipc.AutoDutyRun(0, 1, true);
    }

    public void EndLeveling() => ipc.AutoDutyLevelingMode(0);

    public void Emit(string kind, string text) => services.Log.Information("[{Kind}] {Text}", kind, text);

    // 自分の画面にだけ出る表示。他プレイヤーには送らない
    public void Tell(string text) => services.Chat.Print("[MsqToGc] " + text);

    private static bool IsComplete(int questId) => QuestManager.IsQuestComplete((ushort)questId);

    private unsafe IReadOnlyList<QuestSlot> Chain()
    {
        var manager = QuestManager.Instance();
        var opening = QuestChain.OpeningQuests.FirstOrDefault(
            id => IsComplete(id) || manager->IsQuestAccepted((ushort)id));
        if (opening == 0) opening = config.OpeningQuest;
        if (opening == chainOpening) return chain;

        var sheet = services.Data.GetExcelSheet<Quest>();
        chain = QuestChain.Build(id =>
        {
            if (sheet.GetRowOrDefault((uint)id + 65536) is not { } q) return null;
            return new QuestNode(id, q.Name.ExtractText(), q.ClassJobLevel[0], q.PreviousQuestJoin != 2,
                q.PreviousQuest.Where(p => p.RowId != 0).Select(p => (int)(p.RowId - 65536)).ToArray());
        }, opening, config.TargetQuest);
        chainOpening = opening;
        return chain;
    }
}
