using System.Text.RegularExpressions;
using Dalamud.Memory;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;
using MsqToGc.Shared;

namespace MsqToGc.Plugin;

/// <summary>SelectYesno を読んで <see cref="PopupGuard"/> の判断どおりに処理する。</summary>
internal sealed class PopupWatcher(Services services, Ipc ipc)
{
    private PopupGuard? guard;

    public unsafe void Tick(WindowAgent agent, DateTimeOffset now)
    {
        guard ??= Build();
        // 署名の依頼は状態に関係なく受ける。移動・購入の確認は実行中だけ
        var running = agent.Machine.State == RunState.Running;
        var addon = (AtkUnitBase*)services.GameGui.GetAddonByName("SelectYesno").Address;
        var prompt = addon != null && addon->IsVisible && addon->AtkValuesCount > 0
            && addon->AtkValues[0].String.Value != null
            ? MemoryHelper.ReadSeStringNullTerminated((nint)addon->AtkValues[0].String.Value).TextValue
            : null;

        // Questionable への問い合わせはポップアップが出ている間だけ
        var purchasing = running && prompt != null && ipc.QuestionableStep()?.InteractionType == "PurchaseItem";

        switch (guard.Update(prompt, purchasing, now, agent.FcFounder, running))
        {
            case PopupAction.Accept:
                agent.Notify("popup", (PopupGuard.SignaturePrompt.IsMatch(Normalized(prompt)) ? "署名の依頼に「はい」と答えました: " : "残っていた確認に「はい」と答えました: ") + prompt);
                addon->FireCallbackInt(0);
                break;
            case PopupAction.Report:
                agent.Notify("popup", "未対応の確認が出ています: " + prompt);
                break;
        }
    }

    private static string Normalized(string? text) => string.Concat((text ?? "").Where(c => !char.IsWhiteSpace(c)));

    private PopupGuard Build()
    {
        var travel = services.Data.GetExcelSheet<Warp>()
            .Select(w => Pattern(w.Question))
            .OfType<Regex>()
            .ToList();
        var purchase = services.Data.GetExcelSheet<Addon>().GetRowOrDefault(3406) is { } row ? Pattern(row.Text) : null;
        return new PopupGuard(travel, purchase);
    }

    private static Regex? Pattern(ReadOnlySeString text)
    {
        var parts = new List<string?>();
        foreach (var payload in text)
        {
            if (payload.Type == ReadOnlySePayloadType.Text) parts.Add(payload.ToString());
            else if (payload.MacroCode is not (MacroCode.NewLine or MacroCode.SoftHyphen))
                parts.Add(payload.MacroCode switch { MacroCode.NonBreakingSpace => " ", MacroCode.Hyphen => "-", _ => null });
        }
        return PopupGuard.Pattern(parts);
    }
}
