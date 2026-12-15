using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using MsqToGc.Shared;

namespace MsqToGc.Plugin;

internal sealed class MainWindow : Window
{
    private readonly Plugin plugin;
    private ulong editing;
    private string url = "";
    private string token = "";
    private bool sell;

    public MainWindow(Plugin plugin) : base("MsqToGc###MsqToGcMain")
    {
        this.plugin = plugin;
        Size = new Vector2(460, 420);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        if (plugin.Session is not { } session)
        {
            ImGui.TextUnformatted("ログインすると表示されます。");
            return;
        }

        if (session.Agent.Standalone)
            ImGui.TextColored(new Vector4(1f, 0.75f, 0.2f, 1f), "司令塔なし: 単独で動作中（ずらし制御なし）");
        else
            ImGui.TextUnformatted(session.Link.Connected ? "司令塔に接続中" : "司令塔に接続しています…");

        if (ImGui.Button("開始")) plugin.Command(CommandKind.Start);
        ImGui.SameLine();
        if (ImGui.Button("一時停止")) plugin.Command(CommandKind.Pause);
        ImGui.SameLine();
        if (ImGui.Button("再開")) plugin.Command(CommandKind.Resume);
        ImGui.SameLine();
        if (ImGui.Button("停止")) plugin.Command(CommandKind.Stop);
        ImGui.Separator();

        if (session.Agent.LastStatus is { } s)
        {
            ImGui.TextUnformatted($"状態: {s.State}");
            ImGui.ProgressBar(s.Total > 0 ? (float)s.Done / s.Total : 0, new Vector2(-1, 0), $"{s.Done} / {s.Total}");
            ImGui.TextUnformatted($"クエスト: {s.QuestName} ({s.QuestId}) 段階 {s.Sequence}");
            ImGui.TextUnformatted($"止まった回数: {s.StallCount}  経過: {TimeSpan.FromSeconds(s.ElapsedSeconds):hh\\:mm\\:ss}");
            if (s.WaitReason.Length > 0) ImGui.TextWrapped(s.WaitReason);
            if (s.LastError.Length > 0) ImGui.TextWrapped("最後のエラー: " + s.LastError);
        }

        ImGui.Separator();
        if (editing != session.ContentId)
        {
            editing = session.ContentId;
            url = session.Config.CoordinatorUrl;
            token = session.Config.Token;
            sell = session.Config.SellOnComplete;
        }
        ImGui.TextUnformatted($"このキャラの設定（目標クエスト {session.Config.TargetQuest}）");
        ImGui.InputText("司令塔のURL", ref url, 200);
        ImGui.InputText("トークン", ref token, 100, ImGuiInputTextFlags.Password);
        ImGui.Checkbox("完走したら持ち物を全部NPCに売る", ref sell);
        ImGui.BeginDisabled(session.Agent.Machine.Active);
        if (ImGui.Button("保存して接続し直す"))
        {
            session.Config.CoordinatorUrl = url.Trim();
            session.Config.Token = token.Trim();
            session.Config.SellOnComplete = sell;
            editing = 0;
            plugin.ApplySettings();
        }
        ImGui.EndDisabled();
    }
}
