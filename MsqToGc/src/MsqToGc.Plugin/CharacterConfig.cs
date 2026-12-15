using System.Text.Json;

namespace MsqToGc.Plugin;

/// <summary>キャラ（ContentId）ごとの設定。1キャラ1ファイルで、他の窓のものは触らない。</summary>
internal sealed class CharacterConfig
{
    public string CoordinatorUrl { get; set; } = "ws://127.0.0.1:5757/ws";
    public string Token { get; set; } = "";
    public int TargetQuest { get; set; } = 681;
    /// <summary>開始都市が判定できないときに使う最初のクエスト（107 = リムサ）。</summary>
    public int OpeningQuest { get; set; } = 107;
    public int StallSeconds { get; set; } = 180;
    public int MaxStallRetries { get; set; } = 3;
    /// <summary>目標クエストを完了したら、持ち物を全部NPCに売る。</summary>
    public bool SellOnComplete { get; set; } = true;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private static string FileFor(string directory, ulong contentId) => Path.Combine(directory, $"char_{contentId}.json");

    public static CharacterConfig Load(string directory, ulong contentId)
    {
        var path = FileFor(directory, contentId);
        if (!File.Exists(path))
        {
            var fresh = new CharacterConfig();
            fresh.Save(directory, contentId);
            return fresh;
        }
        try { return JsonSerializer.Deserialize<CharacterConfig>(File.ReadAllText(path), Json) ?? new(); }
        catch (JsonException) { return new(); }
    }

    public void Save(string directory, ulong contentId)
    {
        Directory.CreateDirectory(directory);
        var path = FileFor(directory, contentId);
        var temp = $"{path}.{Environment.ProcessId}.tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, path, true);
    }
}
