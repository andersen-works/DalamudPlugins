using System.Text.RegularExpressions;

namespace MsqToGc.Shared;

public enum PopupAction { None, Accept, Report }

/// <summary>
/// 誰も答えないまま残った確認ポップアップの受け皿。
/// 移動の確認と、購入ステップ中の購入確認だけ「はい」にする。ほかは知らせるだけ。
/// </summary>
public sealed class PopupGuard(IReadOnlyList<Regex> travel, Regex? purchase, Regex? signature = null)
{
    /// <summary>「〈名前〉のカンパニー結成書に署名します。よろしいですか？」（実機の文面）</summary>
    public static readonly Regex SignaturePrompt = new("^(?<name>.+)のカンパニー結成書に署名します。よろしいですか？$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    /// <summary>先に Questionable が答えられるように待つ時間。</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(3);

    private string? prompt;
    private DateTimeOffset since;
    private bool handled;

    /// <summary>
    /// ゲームの定型文から照合パターンを作る。null の要素はゲームが埋める部分。
    /// 固定の文字が無いと何にでも一致するので null を返す。
    /// </summary>
    public static Regex? Pattern(IEnumerable<string?> parts)
    {
        var pieces = parts.Select(p => p == null ? null : Normalize(p)).ToList();
        if (pieces.All(string.IsNullOrEmpty)) return null;
        return new Regex("^" + string.Concat(pieces.Select(p => p == null ? ".*" : Regex.Escape(p))) + "$",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    }

    /// <summary>ポップアップが無いときは <paramref name="current"/> に null を渡す。</summary>
    /// <param name="founder">署名してよい設立者の名前。null なら署名の依頼は知らせるだけ。</param>
    /// <param name="standard">移動・購入の確認も扱うか。false のときは署名の依頼だけ扱う。</param>
    public PopupAction Update(string? current, bool purchasing, DateTimeOffset now, string? founder = null, bool standard = true)
    {
        if (current != prompt)
        {
            prompt = current;
            since = now;
            handled = false;
        }
        if (current == null || handled || now - since < Delay) return PopupAction.None;

        handled = true;
        var text = Normalize(current);
        if ((signature ?? SignaturePrompt).Match(text) is { Success: true } sign)
        {
            return founder != null && FcRules.Key(sign.Groups["name"].Value) == FcRules.Key(founder)
                ? PopupAction.Accept : PopupAction.Report;
        }
        if (!standard) return PopupAction.None;
        if (travel.Any(r => r.IsMatch(text))) return PopupAction.Accept;
        if (purchasing && purchase?.IsMatch(text) == true) return PopupAction.Accept;
        return PopupAction.Report;
    }

    // 改行位置や空白の違いは無視する
    private static string Normalize(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c) && c != '­'));
}
