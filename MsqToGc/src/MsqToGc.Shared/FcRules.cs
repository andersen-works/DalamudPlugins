namespace MsqToGc.Shared;

/// <summary>FC設立の設定。設立者の窓と、結成書に入れる名前、署名を頼むキャラ。</summary>
public sealed class FcSettings
{
    public string FounderId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Abbreviation { get; set; } = "";
    public List<string> Signers { get; set; } = ["", "", ""];

    public void Normalize()
    {
        Name = Name.Trim();
        Abbreviation = Abbreviation.Trim();
        Signers = (Signers ?? []).Select(s => (s ?? "").Trim()).Take(3).ToList();
        while (Signers.Count < 3) Signers.Add("");
    }
}

/// <summary>結成書の名前の規則（ゲームの入力画面の表示どおり）と、設定の検証。</summary>
public static class FcRules
{
    public const int MaxName = 20;
    public const int MaxAbbreviation = 5;
    public const int SignerCount = 3;

    private const string Symbols = "'.,:;!?&-_";

    /// <summary>問題があれば理由を返す。無ければ null。</summary>
    public static string? ValidateText(string text, int max, string label)
    {
        if (text.Length == 0) return $"{label}を入力してください";
        if (text.Length > max) return $"{label}は{max}文字までです";
        foreach (var c in text)
        {
            var ok = c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or ' ' || Symbols.Contains(c);
            if (!ok) return $"{label}に使えない文字があります（英数字・スペース・{Symbols}）";
        }
        if (text[0] == ' ' || text[^1] == ' ') return $"{label}の先頭と末尾にスペースは使えません";
        for (var i = 1; i < text.Length; i++)
            if (text[i] is ' ' or '_' && text[i - 1] is ' ' or '_')
                return $"{label}でスペースと_は2文字以上続けて使えません";
        if (!text.Any(char.IsAsciiLetterOrDigit)) return $"{label}を記号だけにはできません";
        return null;
    }

    /// <summary>キャラ名の比較用。大文字小文字と空白の違いは無視する。</summary>
    public static string Key(string name) => string.Concat(name.Where(c => !char.IsWhiteSpace(c))).ToLowerInvariant();

    public static IReadOnlyList<string> Validate(FcSettings s, string? founderName)
    {
        var errors = new List<string>();
        if (s.FounderId.Length == 0) errors.Add("設立者の窓を選んでください");
        if (ValidateText(s.Name, MaxName, "FC名") is { } n) errors.Add(n);
        if (ValidateText(s.Abbreviation, MaxAbbreviation, "略称") is { } a) errors.Add(a);

        var signers = s.Signers.Select(x => x.Trim()).ToList();
        if (signers.Count != SignerCount || signers.Any(x => x.Length == 0)) errors.Add($"署名の相手を{SignerCount}人分入力してください");
        var keys = signers.Where(x => x.Length > 0).Select(Key).ToList();
        if (keys.Distinct().Count() != keys.Count) errors.Add("署名の相手に同じ名前があります");
        if (founderName != null && keys.Contains(Key(founderName))) errors.Add("署名の相手に設立者自身は入れられません");
        return errors;
    }
}
