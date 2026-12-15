using System.Text.Json;

namespace MsqToGc.Shared;

/// <summary>Questionable.json を読むだけの設定チェック。</summary>
public static class PreCheckRules
{
    /// <summary>414「ヴィクトリー号炎上」のソロ戦闘。Questionable の経路では既定で無効。</summary>
    public const int LimsaVictoryDutyCfc = 313;

    public static PreCheckResult CheckQuestionable(string json, string contentId, int targetQuest, bool limsa)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var general = Child(root, "General");
            var stop = Child(root, "Stop");
            var duties = Child(root, "Duties");
            var solo = Child(root, "SinglePlayerDuties");

            // FFXIVClientStructs の GrandCompany: 1=黒渦団 2=双蛇党 3=不滅隊
            var wanted = targetQuest switch { 681 => 1, 680 => 2, _ => 3 };
            if (Number(general, "GrandCompany") != wanted)
                errors.Add($"Questionable の Grand Company を目標（{targetQuest}）に合わせてください");
            if (Number(general, "CombatModule") == 0)
                errors.Add("Questionable の戦闘モジュールが未設定です");
            if (!Flag(duties, "RunInstancedContentWithAutoDuty"))
                errors.Add("Questionable の AutoDuty 連携がオフです");
            if (!Flag(solo, "RunSoloInstancesWithBossMod"))
                errors.Add("Questionable のソロ戦闘の Boss Mod 連携がオフです");

            if (limsa && !Values(solo, "WhitelistedSinglePlayerDutyCfcIds").Contains(LimsaVictoryDutyCfc.ToString()))
                warnings.Add("「ヴィクトリー号炎上」のソロ戦闘が無効です。手動操作が必要になります");
            if (!Flag(stop, "Enabled") || !Values(stop, "QuestsToStopAfter").Contains(targetQuest.ToString()))
                warnings.Add($"Questionable 側の停止条件に {targetQuest} がありません（保険として推奨）");
            if (Flag(stop, "RemoveWhenCompleteConditionMet"))
                warnings.Add("停止条件の「達成したら削除」がオンです");
            if (Flag(general, "UseEscToCancelQuesting"))
                warnings.Add("ESC で Questionable が止まる設定です");
            if (root.TryGetProperty("CharacterProfiles", out var profiles) && profiles.ValueKind == JsonValueKind.Object &&
                profiles.TryGetProperty(contentId, out _))
                warnings.Add("このキャラは Questionable のプロファイルを使っています。事前チェックは基本設定だけを見ます");
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            errors.Add("Questionable.json を読めません: " + e.Message);
        }
        return new PreCheckResult(errors, warnings);
    }

    private static JsonElement Child(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : default;

    private static int Number(JsonElement e, string name) =>
        Child(e, name) is { ValueKind: JsonValueKind.Number } v ? v.GetInt32() : 0;

    private static bool Flag(JsonElement e, string name) => Child(e, name).ValueKind == JsonValueKind.True;

    /// <summary>配列、または Newtonsoft の {"$values": [...]}。</summary>
    private static HashSet<string> Values(JsonElement e, string name)
    {
        var v = Child(e, name);
        if (v.ValueKind == JsonValueKind.Object) v = Child(v, "$values");
        return v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.ToString()).ToHashSet() : [];
    }
}
