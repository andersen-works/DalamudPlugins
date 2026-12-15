namespace MsqToGc.Shared;

/// <summary>Quest シート1行分。Id は行ID - 65536。</summary>
public sealed record QuestNode(int Id, string Name, int Level, bool RequireAll, int[] Previous);

/// <summary>進行の1コマ。クラス別の分岐クエストは Ids が複数になり、どれか1つで完了。</summary>
public sealed record QuestSlot(int[] Ids, string Name, int Level);

public static class QuestChain
{
    public static readonly int[] GrandCompanyQuests = [680, 681, 682];

    /// <summary>開始都市の最初のクエスト: グリダニア / リムサ / ウルダハ。</summary>
    public static readonly int[] OpeningQuests = [39, 107, 594];

    public static IReadOnlyList<QuestSlot> Build(Func<int, QuestNode?> lookup, int startId, int targetId)
    {
        // 目標の前提を逆にたどる
        var closure = new Dictionary<int, QuestNode>();
        var stack = new Stack<int>([targetId]);
        while (stack.TryPop(out var id))
        {
            if (closure.ContainsKey(id) || lookup(id) is not { } node) continue;
            closure[id] = node;
            foreach (var p in node.Previous) stack.Push(p);
        }

        // 開始都市から到達できるものだけ残す
        var reachable = new HashSet<int> { startId };
        bool changed;
        do
        {
            changed = false;
            foreach (var n in closure.Values)
            {
                if (reachable.Contains(n.Id) || n.Previous.Length == 0) continue;
                var ok = n.RequireAll ? n.Previous.All(reachable.Contains) : n.Previous.Any(reachable.Contains);
                if (ok) changed = reachable.Add(n.Id);
            }
        } while (changed);

        if (!reachable.Contains(targetId)) return [];

        var ordered = new List<QuestNode>();
        var visited = new HashSet<int>();
        void Visit(int id)
        {
            if (!reachable.Contains(id) || !closure.TryGetValue(id, out var node) || !visited.Add(id)) return;
            foreach (var p in node.Previous) Visit(p);
            ordered.Add(node);
        }
        Visit(targetId);

        // 同じ名前・同じ前提 = 分岐クエスト
        return ordered
            .GroupBy(n => (n.Name, Prev: string.Join(',', n.Previous.Order())))
            .Select(g => new QuestSlot(g.Select(n => n.Id).Order().ToArray(), g.Key.Name, g.Max(n => n.Level)))
            .ToList();
    }
}
