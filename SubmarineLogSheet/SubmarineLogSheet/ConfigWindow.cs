using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace SubmarineLogSheet;

internal sealed class ConfigWindow : Window
{
    private readonly Plugin plugin;

    public ConfigWindow(Plugin plugin) : base("潜水艦ログ → Googleシート###SubmarineLogSheetConfig")
    {
        this.plugin = plugin;
        Size = new Vector2(560, 320);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        var c = plugin.Config;
        var changed = false;

        var enabled = c.Enabled;
        if (ImGui.Checkbox("自動で送信する", ref enabled)) { c.Enabled = enabled; changed = true; }

        var url = c.WebAppUrl;
        if (ImGui.InputText("WebアプリのURL", ref url, 512)) { c.WebAppUrl = url.Trim(); changed = true; }

        var secret = c.Secret;
        if (ImGui.InputText("合言葉（SECRET）", ref secret, 128, ImGuiInputTextFlags.Password)) { c.Secret = secret; changed = true; }

        var interval = c.IntervalMinutes;
        if (ImGui.SliderInt("確認の間隔（分）", ref interval, 1, 60)) { c.IntervalMinutes = interval; changed = true; }

        var db = c.DbPathOverride;
        if (ImGui.InputText("DBの場所（空なら自動）", ref db, 512)) { c.DbPathOverride = db.Trim(); changed = true; }

        if (changed)
            plugin.SaveConfig();

        ImGui.Separator();
        var ex = plugin.Exporter;
        ImGui.TextUnformatted($"状態：{ex.Status}");
        ImGui.TextUnformatted($"最後に成功：{(ex.LastSuccess?.ToLocalTime().ToString("MM/dd HH:mm:ss") ?? "まだ")}　送信済み rowid：{c.LastRowId}");
        if (!string.IsNullOrEmpty(ex.LastError))
            ImGui.TextColored(new Vector4(1f, 0.4f, 0.4f, 1f), $"エラー：{ex.LastError}");
        ImGui.TextDisabled($"DB：{ex.DbPath}");

        if (ImGui.Button("今すぐ送信"))
            ex.RunInBackground(true);

        ImGui.SameLine();
        if (ImGui.Button("最初から全部送り直す") && ImGui.GetIO().KeyCtrl)
        {
            c.LastRowId = 0;
            plugin.SaveConfig();
            ex.RunInBackground(true);
        }
        ImGui.SameLine();
        ImGui.TextDisabled("（Ctrlを押しながらクリック）");
    }
}
