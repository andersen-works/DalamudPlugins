using System.Text.Json;
using System.Text.Json.Serialization;

namespace GetMount.Data;

/// <summary>FFXIV Collect の英語版と日本語版の応答を1つの一覧にまとめる。</summary>
public static class MountDataParser
{
    public static List<MountEntry> Parse(string englishJson, string japaneseJson)
    {
        var english = Deserialize(englishJson);
        var japanese = Deserialize(japaneseJson).ToDictionary(m => m.Id);

        return english.Select(en =>
        {
            japanese.TryGetValue(en.Id, out var ja);
            var enSources = en.Sources ?? [];
            var jaSources = ja?.Sources ?? [];

            var sources = enSources.Select((s, i) => new MountSource(
                s.Type ?? string.Empty,
                // 件数が合わない場合は対応がずれるので英語のまま表示する
                jaSources.Count == enSources.Count ? jaSources[i].Text ?? string.Empty : s.Text ?? string.Empty,
                s.Text ?? string.Empty,
                s.RelatedType,
                s.RelatedId)).ToList();

            return new MountEntry(en.Id, ja?.Name ?? en.Name ?? $"#{en.Id}", en.ItemId, sources);
        }).ToList();
    }

    private static List<ApiMount> Deserialize(string json)
        => JsonSerializer.Deserialize<ApiResponse>(json)?.Results
           ?? throw new JsonException("results がありません");

    private sealed class ApiResponse
    {
        [JsonPropertyName("results")] public List<ApiMount>? Results { get; set; }
    }

    private sealed class ApiMount
    {
        [JsonPropertyName("id")] public uint Id { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("item_id")] public uint? ItemId { get; set; }
        [JsonPropertyName("sources")] public List<ApiSource>? Sources { get; set; }
    }

    private sealed class ApiSource
    {
        [JsonPropertyName("type")] public string? Type { get; set; }
        [JsonPropertyName("text")] public string? Text { get; set; }
        [JsonPropertyName("related_type")] public string? RelatedType { get; set; }
        [JsonPropertyName("related_id")] public uint? RelatedId { get; set; }
    }
}
