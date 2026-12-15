using MsqToGc.Shared;

namespace MsqToGc.Coordinator;

/// <summary>排他区間の期限付きリース。待ちは申し込み順。</summary>
public sealed class LeaseManager
{
    private readonly Dictionary<string, DateTimeOffset> holders = [];
    private readonly List<string> queue = [];
    private readonly Dictionary<string, DateTimeOffset> queued = [];
    private readonly Dictionary<string, DateTimeOffset> external = [];

    public int Limit { get; set; } = 1;
    public TimeSpan Ttl { get; set; } = TimeSpan.FromSeconds(30);

    public IReadOnlyCollection<string> Holders => holders.Keys;
    public IReadOnlyList<string> Waiting => queue;
    public bool Holds(string id) => holders.ContainsKey(id);

    public bool Request(string id, DateTimeOffset now)
    {
        Expire(now);
        if (holders.ContainsKey(id))
        {
            holders[id] = now + Ttl;
            return true;
        }
        if (!queued.ContainsKey(id)) queue.Add(id);
        queued[id] = now + Ttl;

        var free = Limit - holders.Keys.Union(external.Keys.Where(k => k != id)).Count();
        // 自分が生成中なら順番待ちを飛ばす（先頭の窓は自分の生成のせいで進めないため）
        var position = external.ContainsKey(id) ? 0 : queue.IndexOf(id);
        if (position >= free) return false;
        Claim(id, now);
        return true;
    }

    /// <summary>上限を無視して持たせる（すでにダンジョンの中にいる場合）。</summary>
    public void Claim(string id, DateTimeOffset now)
    {
        Dequeue(id);
        holders[id] = now + Ttl;
    }

    public void Release(string id)
    {
        holders.Remove(id);
        Dequeue(id);
    }

    /// <summary>リースを使わないが枠を埋めるもの（ナビメッシュ生成中）。</summary>
    public void SetExternal(string id, bool busy, DateTimeOffset now)
    {
        if (busy) external[id] = now + Ttl;
        else external.Remove(id);
    }

    public void Expire(DateTimeOffset now)
    {
        foreach (var k in holders.Where(h => h.Value <= now).Select(h => h.Key).ToList()) holders.Remove(k);
        foreach (var k in queued.Where(h => h.Value <= now).Select(h => h.Key).ToList()) Dequeue(k);
        foreach (var k in external.Where(h => h.Value <= now).Select(h => h.Key).ToList()) external.Remove(k);
    }

    private void Dequeue(string id)
    {
        queue.Remove(id);
        queued.Remove(id);
    }
}

public sealed record Peer(string Id, string Name, int Done, bool Participating);

/// <summary>進行差を最小〜最大に保つ。並び順は開始順。単位はクエスト数。</summary>
public static class GapRule
{
    public static string? Evaluate(IReadOnlyList<Peer> ordered, string id, int min, int max)
    {
        var list = ordered.Where(p => p.Participating).ToList();
        var i = list.FindIndex(p => p.Id == id);
        if (i < 0) return null;
        var me = list[i];

        if (i > 0 && list[i - 1].Done - me.Done < min)
            return $"進行差の待ち: 前の窓（{list[i - 1].Name}）との差が {min} 未満";
        if (i + 1 < list.Count && me.Done - list[i + 1].Done > max)
            return $"進行差の待ち: 後ろの窓（{list[i + 1].Name}）より {max} を超えて先行";
        return null;
    }
}
