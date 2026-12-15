using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlueMagicLover.Automation;
using BlueMagicLover.Data;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Lumina.Excel.Sheets;
using Action = System.Action;

namespace BlueMagicLover.Windows;

internal sealed class MainWindow : Window
{
    private readonly Plugin plugin;
    private bool missingOnly = true;

    // AutoDuty への問い合わせを毎フレーム行わないためのキャッシュ
    private List<string> planLines = [];
    private DateTime planExpires;

    private Configuration Config => plugin.Configuration;
    private SpellCatalog Catalog => plugin.Catalog;

    public MainWindow(Plugin plugin) : base("Blue Magic Lover##BlueMagicLover")
    {
        this.plugin = plugin;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(640, 420),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public override void Draw()
    {
        if (!Plugin.ClientState.IsLoggedIn)
        {
            ImGui.Text("ログインしてください。");
            return;
        }

        if (Catalog.DataError != null)
            ImGui.TextWrapped(Catalog.DataError);

        var missing = Catalog.Missing.Count();
        var total = Catalog.Spells.Count;
        ImGui.ProgressBar((float)(total - missing) / Math.Max(1, total), new Vector2(-1, 0), $"{total - missing} / {total}（残り {missing}）");

        using var tabs = ImRaii.TabBar("tabs");
        if (!tabs)
            return;

        Tab("実行", DrawRun);
        Tab("魔法一覧", DrawSpells);
        Tab("設定", DrawSettings);
    }

    private static void Tab(string label, Action draw)
    {
        using var tab = ImRaii.TabItem(label);
        if (tab)
            draw();
    }

    private void DrawRun()
    {
        var runner = plugin.Runner;
        if (runner.Running)
        {
            if (ImGui.Button("停止", new Vector2(120, 0)))
                plugin.StopAll();
            ImGui.SameLine();
            ImGui.Text($"実行中: {runner.TaskName}");
        }
        else
        {
            Start("開始（すべて）", "すべて", plugin.Tasks.All);
            ImGui.SameLine();
            Start("フィールドのみ", "フィールド", plugin.Tasks.Fields);
            ImGui.SameLine();
            Start("コンテンツ周回のみ", "コンテンツ周回", plugin.Tasks.Duties);

            var assist = plugin.Combat.Manual;
            if (ImGui.Checkbox("ラーニング支援（手動で戦うとき用。技を見るまで攻撃を止め、見たら倒します）", ref assist))
                plugin.ToggleAssist();
        }

        ImGui.TextWrapped($"状態: {runner.Status}");
        if (plugin.Combat.Active)
            ImGui.TextWrapped($"戦闘: {plugin.Combat.Status}");

        ImGui.Text("プラグイン:");
        foreach (var name in new[] { "BlueMageHelper", "vnavmesh", "Lifestream", "AutoDuty" })
        {
            ImGui.SameLine();
            ImGui.Text($"{(Ipc.Loaded(name) ? "[OK]" : "[なし]")} {name}");
        }

        ImGui.Separator();
        using var child = ImRaii.Child("run");
        if (!child)
            return;

        foreach (var message in runner.Messages)
            ImGui.TextWrapped(message);

        if (ImGui.CollapsingHeader("今後の予定"))
        {
            foreach (var line in PlanLines())
                ImGui.TextWrapped(line);
        }
    }

    private List<string> PlanLines()
    {
        if (DateTime.UtcNow < planExpires)
            return planLines;

        planExpires = DateTime.UtcNow.AddSeconds(5);
        var lines = new List<string>();
        foreach (var area in plugin.Tasks.FieldPlan())
            lines.Add($"[フィールド] {area.First().Source.Place}: {string.Join("、", area.Select(x => x.Spell.Name))}");

        foreach (var duty in plugin.Tasks.DutyPlan())
        {
            var path = Ipc.Loaded("AutoDuty") && TryHasPath(duty.Key) ? "周回" : "手動";
            var source = duty.First().Source;
            lines.Add($"[{path}] Lv{source.Level} {source.Place}: {string.Join("、", duty.Select(x => x.Spell.Name))}");
        }

        var manual = Catalog.Missing.Count(s => s.Sources.All(x => x.Kind == SourceKind.Manual));
        lines.Add($"手動で入手する魔法（FATE・モブハント・トーテム・クエスト等）: {manual} 個");
        return planLines = lines;
    }

    private static bool TryHasPath(uint territory)
    {
        try
        {
            return Ipc.DutyHasPath(territory);
        }
        catch (Exception ex)
        {
            Plugin.Log.Debug(ex, "AutoDuty.ContentHasPath failed");
            return false;
        }
    }

    private void Start(string label, string name, Func<IEnumerator> routine)
    {
        if (!ImGui.Button(label))
            return;
        plugin.Combat.Stop();
        plugin.Runner.Start(name, routine());
    }

    private void DrawSpells()
    {
        ImGui.Checkbox("未習得のみ", ref missingOnly);
        ImGui.SameLine();
        ImGui.TextDisabled("チェックを外した魔法は自動実行の対象外です。");

        using var table = ImRaii.Table("spells", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.ScrollY);
        if (!table)
            return;

        ImGui.TableSetupColumn("対象", ImGuiTableColumnFlags.WidthFixed, 40);
        ImGui.TableSetupColumn("魔法", ImGuiTableColumnFlags.WidthFixed, 200);
        ImGui.TableSetupColumn("入手元（カーソルを合わせるとコツを表示）", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableHeadersRow();

        foreach (var spell in Catalog.Spells)
        {
            var learned = spell.Learned;
            if (learned && missingOnly)
                continue;

            using var id = ImRaii.PushId(spell.Number);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (learned)
            {
                ImGui.Text("済");
            }
            else
            {
                var selected = !Config.Excluded.Contains(spell.Number);
                if (ImGui.Checkbox("##target", ref selected))
                {
                    if (selected)
                        Config.Excluded.Remove(spell.Number);
                    else
                        Config.Excluded.Add(spell.Number);
                    Config.Save();
                    planExpires = default;
                }
            }

            ImGui.TableNextColumn();
            ImGui.Text($"{spell.Number}. {spell.Name}");
            ImGui.TableNextColumn();
            if (spell.Sources.Count == 0)
                ImGui.TextWrapped(spell.GameHint);

            for (var i = 0; i < spell.Sources.Count; i++)
                DrawSource(spell.Sources[i], i);
        }
    }

    private void DrawSource(Source source, int index)
    {
        using var id = ImRaii.PushId(index);
        var hasPosition = source.Kind != SourceKind.Duty && source.Data.X > 0;
        if (hasPosition)
        {
            if (ImGui.SmallButton("地図"))
                OpenMap(source);
            ImGui.SameLine();
            using (ImRaii.Disabled(plugin.Runner.Running || !Ipc.Loaded("Lifestream") || Game.Aetheryte(source.Territory) == null))
            {
                if (ImGui.SmallButton("テレポ"))
                    plugin.Runner.Start("テレポ", Game.TeleportTo(plugin.Runner, source.Territory));
            }

            ImGui.SameLine();
        }

        var kind = source.Kind switch
        {
            SourceKind.Duty => "コンテンツ",
            SourceKind.Field => "フィールド",
            _ => "手動",
        };
        var position = hasPosition ? $" X:{source.Data.X} Y:{source.Data.Y}" : string.Empty;
        ImGui.TextWrapped($"[{kind}] {source.Place}{position} {source.Data.Info}");
        if (source.Data.Tips.Length > 0 && ImGui.IsItemHovered())
            ImGui.SetTooltip(source.Data.Tips);
    }

    private static void OpenMap(Source source)
    {
        var territory = Plugin.DataManager.GetExcelSheet<TerritoryType>().GetRow(source.Territory);
        Plugin.GameGui.OpenMapWithMapLink(new MapLinkPayload(source.Territory, territory.Map.RowId, source.Data.X, source.Data.Y));
    }

    private void DrawSettings()
    {
        var current = Catalog.ByNumber(Config.AttackSpell)?.Name ?? string.Empty;
        using (var combo = ImRaii.Combo("攻撃に使う魔法", current))
        {
            if (combo)
            {
                foreach (var spell in Catalog.Spells.Where(s => s.Learned))
                {
                    if (!ImGui.Selectable($"{spell.Number}. {spell.Name}", spell.Number == Config.AttackSpell))
                        continue;
                    Config.AttackSpell = spell.Number;
                    Config.Save();
                }
            }
        }

        ImGui.TextWrapped("単体攻撃の魔法を選び、青魔導書でセットしておいてください。範囲攻撃は、待っている敵まで倒すことがあります。");

        var pull = Config.PullWithAttack;
        if (ImGui.Checkbox("引き寄せ用の魔法が無いときは、攻撃魔法で引き寄せる（弱い敵は一撃で倒れます）", ref pull))
        {
            Config.PullWithAttack = pull;
            Config.Save();
        }

        var timeout = Config.HoldTimeoutSeconds;
        if (ImGui.InputInt("技を待つ最大秒数", ref timeout, 10))
        {
            Config.HoldTimeoutSeconds = Math.Clamp(timeout, 10, 600);
            Config.Save();
        }

        var runs = Config.MaxDutyRuns;
        if (ImGui.InputInt("コンテンツ周回の上限（0 = 覚えるまで）", ref runs))
        {
            Config.MaxDutyRuns = Math.Max(0, runs);
            Config.Save();
        }

        var wait = Config.FieldWaitMinutes;
        if (ImGui.InputInt("フィールドの敵を待つ最大の分数", ref wait))
        {
            Config.FieldWaitMinutes = Math.Clamp(wait, 1, 60);
            Config.Save();
        }

        var fly = Config.Fly;
        if (ImGui.Checkbox("フィールドの移動で飛行する（飛行を解放済みの場合）", ref fly))
        {
            Config.Fly = fly;
            Config.Save();
        }
    }
}
