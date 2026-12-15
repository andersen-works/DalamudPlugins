using System;
using System.Collections.Generic;
using System.Linq;

namespace BlueMagicLover.Combat;

public enum Decision
{
    /// <summary>倒してよい。</summary>
    Attack,

    /// <summary>目当ての技を待つ。攻撃しない。</summary>
    Hold,

    /// <summary>まだ戦闘になっていないので、ダメージを与えずに引き寄せる。</summary>
    Pull,
}

/// <summary>この敵から覚えたい、未習得の魔法。</summary>
public sealed record Wanted(int Spell, int? HoldAtHpPercent = null, bool SelfDestructs = false);

/// <summary>敵ごとに、どの技を見たかを覚えて、攻撃するか待つかを決めます。</summary>
public sealed class LearnTracker
{
    private sealed class Enemy
    {
        public HashSet<int> Seen { get; } = [];
        public DateTime? HoldingSince { get; set; }
        public bool GaveUp { get; set; }
    }

    private readonly Dictionary<ulong, Enemy> enemies = [];

    public void Reset() => enemies.Clear();

    /// <returns>初めて見た場合は true。</returns>
    public bool MarkSeen(ulong enemyId, int spell) => Get(enemyId).Seen.Add(spell);

    public bool GaveUp(ulong enemyId) => enemies.TryGetValue(enemyId, out var e) && e.GaveUp;

    public Decision Decide(ulong enemyId, IReadOnlyList<Wanted> wanted, double hpPercent, bool engaged, DateTime now, TimeSpan timeout)
    {
        if (wanted.Count == 0)
            return Decision.Attack;

        var enemy = Get(enemyId);
        var unseen = wanted.Where(w => !enemy.Seen.Contains(w.Spell)).ToList();
        if (unseen.Count == 0)
        {
            // 自滅する技は、使った敵が勝手に倒れるのを待つ
            return wanted.Any(w => w.SelfDestructs) ? Decision.Hold : Decision.Attack;
        }

        if (enemy.GaveUp)
            return Decision.Attack;

        // 残りの技がすべて「HPが減ってから使う」ものなら、そこまでは削る
        if (unseen.All(w => w.HoldAtHpPercent != null) && hpPercent > unseen.Max(w => w.HoldAtHpPercent!.Value))
            return Decision.Attack;

        if (!engaged)
            return Decision.Pull;

        enemy.HoldingSince ??= now;
        if (now - enemy.HoldingSince.Value >= timeout)
        {
            enemy.GaveUp = true;
            return Decision.Attack;
        }

        return Decision.Hold;
    }

    private Enemy Get(ulong id)
    {
        if (!enemies.TryGetValue(id, out var enemy))
            enemies[id] = enemy = new Enemy();
        return enemy;
    }
}
