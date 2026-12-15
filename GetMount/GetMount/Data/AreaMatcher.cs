namespace GetMount.Data;

public static class AreaMatcher
{
    /// <summary>
    /// 入手方法の文章に最初に現れるエリア名を返す。
    /// 交換NPCの場所は FATE の発生場所より前に書かれるため、出現位置が早いものを優先し、
    /// 同じ位置なら長い名前を優先する。
    /// </summary>
    public static string? FindFirstArea(string text, IEnumerable<string> areaNames)
    {
        string? best = null;
        var bestIndex = int.MaxValue;

        foreach (var name in areaNames)
        {
            if (name.Length == 0)
                continue;

            var index = text.IndexOf(name, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
                continue;

            if (index < bestIndex || (index == bestIndex && name.Length > best!.Length))
            {
                best = name;
                bestIndex = index;
            }
        }

        return best;
    }
}
