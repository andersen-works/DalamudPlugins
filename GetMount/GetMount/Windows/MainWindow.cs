using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using GetMount.Data;
using GetMount.Farming;
using GetMount.Game;
using GetMount.Ipc;

namespace GetMount.Windows;

public sealed class MainWindow : Window
{
    private static readonly Vector4 Green = new(0.45f, 0.85f, 0.45f, 1f);

    private static readonly (string Label, Func<MountEntry, bool> Filter)[] Tabs =
    [
        ("討滅戦", m => m.HasSourceType(SourceTypes.Trial)),
        ("友好部族", m => m.HasSourceType(SourceTypes.AlliedSociety)),
        ("FATE", m => m.HasSourceType(SourceTypes.Fate)),
        ("モブハント", m => m.HasSourceType(SourceTypes.Hunts)),
        ("すべて", _ => true),
    ];

    private readonly Configuration config;
    private readonly MountCatalog catalog;
    private readonly ShopCostResolver shops;
    private readonly AetheryteResolver aetherytes;
    private readonly AutoDutyIpc autoDuty;
    private readonly LifestreamIpc lifestream;
    private readonly FarmController farm;
    private readonly FateWatcher fate;
    private string search = string.Empty;

    public MainWindow(
        Configuration config,
        MountCatalog catalog,
        ShopCostResolver shops,
        AetheryteResolver aetherytes,
        AutoDutyIpc autoDuty,
        LifestreamIpc lifestream,
        FarmController farm,
        FateWatcher fate)
        : base("GetMount###GetMountMain")
    {
        this.config = config;
        this.catalog = catalog;
        this.shops = shops;
        this.aetherytes = aetherytes;
        this.autoDuty = autoDuty;
        this.lifestream = lifestream;
        this.farm = farm;
        this.fate = fate;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(720, 400),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public override void Draw()
    {
        if (!Plugin.ClientState.IsLoggedIn)
        {
            ImGui.TextUnformatted("ログインすると表示されます。");
            return;
        }

        DrawStatus();
        DrawToolbar();

        if (catalog.Error != null)
            ImGui.TextWrapped($"読み込みエラー: {catalog.Error}");

        using var tabBar = ImRaii.TabBar("tabs");
        if (!tabBar)
            return;

        foreach (var (label, filter) in Tabs)
        {
            using var tab = ImRaii.TabItem(label);
            if (tab)
                DrawTable(label, filter);
        }

        using var settings = ImRaii.TabItem("設定");
        if (settings)
            DrawSettings();
    }

    private void DrawStatus()
    {
        if (farm.Current is { } current)
        {
            if (ImGui.Button("周回を停止"))
                farm.Stop();
            ImGui.SameLine();
            ImGui.TextColored(Green, $"周回中: {current.Mount.Name} / {current.Duty.Name} ({farm.CompletedRuns}/{config.MaxRuns}周完了)");
        }

        if (fate.Target is { } target)
        {
            if (ImGui.Button("FATEを停止"))
                fate.Stop();
            ImGui.SameLine();
            ImGui.TextColored(Green, $"FATE周回中: {target.Name} {GameState.ItemCount(target.ItemId)}/{target.Count}");
        }
    }

    private void DrawToolbar()
    {
        var unownedOnly = config.UnownedOnly;
        if (ImGui.Checkbox("未所持のみ", ref unownedOnly))
        {
            config.UnownedOnly = unownedOnly;
            config.Save();
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##search", "名前・入手方法で検索", ref search, 100);

        ImGui.SameLine();
        using (ImRaii.Disabled(catalog.IsLoading))
        {
            if (ImGui.Button(catalog.IsLoading ? "読み込み中..." : "一覧を更新"))
                catalog.Reload(forceRefresh: true);
        }

        ImGui.SameLine();
        ImGui.TextDisabled("データ: FFXIV Collect");
    }

    private bool IsVisible(MountEntry mount)
    {
        if (config.UnownedOnly && GameState.IsMountOwned(mount.Id))
            return false;

        return search.Length == 0
               || mount.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
               || mount.Sources.Any(s => s.Text.Contains(search, StringComparison.OrdinalIgnoreCase));
    }

    private void DrawTable(string id, Func<MountEntry, bool> filter)
    {
        var rows = catalog.Mounts
            .Where(m => filter(m) && IsVisible(m))
            .OrderByDescending(m => config.Favorites.Contains(m.Id))
            .ToList();

        ImGui.TextUnformatted($"{rows.Count} 件");

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH
                                      | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable;
        using var table = ImRaii.Table($"mounts{id}", 5, flags);
        if (!table)
            return;

        var scale = ImGuiHelpers.GlobalScale;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("★", ImGuiTableColumnFlags.WidthFixed, 28 * scale);
        ImGui.TableSetupColumn("マウント", ImGuiTableColumnFlags.WidthStretch, 2);
        ImGui.TableSetupColumn("入手方法", ImGuiTableColumnFlags.WidthStretch, 4);
        ImGui.TableSetupColumn("進捗", ImGuiTableColumnFlags.WidthStretch, 3);
        ImGui.TableSetupColumn("操作", ImGuiTableColumnFlags.WidthStretch, 3);
        ImGui.TableHeadersRow();

        foreach (var mount in rows)
        {
            using var rowId = ImRaii.PushId((int)mount.Id);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            var favorite = config.Favorites.Contains(mount.Id);
            if (ImGui.Checkbox("##fav", ref favorite))
            {
                if (favorite)
                    config.Favorites.Add(mount.Id);
                else
                    config.Favorites.Remove(mount.Id);
                config.Save();
            }

            ImGui.TableNextColumn();
            if (GameState.IsMountOwned(mount.Id))
                ImGui.TextColored(Green, $"{mount.Name}(所持)");
            else
                ImGui.TextWrapped(mount.Name);

            ImGui.TableNextColumn();
            foreach (var source in mount.Sources)
                ImGui.TextWrapped(source.Text);

            var options = mount.ItemId is { } itemId ? shops.OptionsFor(itemId) : [];

            ImGui.TableNextColumn();
            DrawProgress(mount, options);

            ImGui.TableNextColumn();
            DrawActions(mount, options);
        }
    }

    private static void DrawProgress(MountEntry mount, IReadOnlyList<ExchangeOption> options)
    {
        if (mount.ItemId is { } itemId && !GameState.IsMountOwned(mount.Id) && GameState.ItemCount(itemId) > 0)
            ImGui.TextColored(Green, "笛を所持しています(使用すると習得)");

        foreach (var option in options)
        {
            foreach (var cost in option.Costs)
            {
                var have = GameState.ItemCount(cost.ItemId);
                var text = $"{cost.Name} {have}/{cost.Count}";
                if (have >= cost.Count)
                    ImGui.TextColored(Green, text);
                else
                    ImGui.TextWrapped(text);
            }
        }
    }

    private void DrawActions(MountEntry mount, IReadOnlyList<ExchangeOption> options)
    {
        if (GameState.IsMountOwned(mount.Id))
            return;

        // 通貨が1種類で済む交換方法を周回の目標にする
        var currency = options.FirstOrDefault(o => o.Costs.Count == 1)?.Costs[0];

        DrawTrialButtons(mount, currency);

        if (mount.HasSourceType(SourceTypes.Fate) && currency != null)
        {
            DrawButton("FATE周回を開始", FateRequirement(), () => fate.Start(currency));
        }

        if (mount.HasSourceType(SourceTypes.Hunts))
            DrawOpenPluginButton("モブハントを開く", "AutoHuntGrinder", "/ahg");

        if (mount.HasSourceType(SourceTypes.AlliedSociety))
            DrawOpenPluginButton("部族クエストを開く", "AutoDailyTribes", "/adt");

        DrawTeleportButtons(mount);
    }

    private void DrawTrialButtons(MountEntry mount, CurrencyCost? currency)
    {
        foreach (var source in mount.Sources)
        {
            if (DutyResolver.Resolve(source) is not { } duty)
                continue;

            using var id = ImRaii.PushId((int)duty.TerritoryId);
            string? blocked =
                !duty.AllowsUnrestricted ? "制限解除で入れないコンテンツです"
                : !autoDuty.IsAvailable ? "AutoDuty が有効になっていません"
                : !autoDuty.HasPath(duty.TerritoryId) ? "AutoDuty にこのコンテンツのパスがありません"
                : farm.IsActive || fate.IsActive ? "別の周回を実行中です"
                : null;

            DrawButton($"周回: {duty.Name}", blocked, () => farm.Start(new FarmRequest(mount, duty, currency)));
        }
    }

    private string? FateRequirement()
        => !PluginPresence.IsLoaded(FateWatcher.PluginName) ? "Auto FATE Grind が有効になっていません"
            : farm.IsActive || fate.IsActive ? "別の周回を実行中です"
            : null;

    private static void DrawOpenPluginButton(string label, string pluginName, string command)
        => DrawButton(
            label,
            PluginPresence.IsLoaded(pluginName) ? null : $"{pluginName} が有効になっていません",
            () => Plugin.CommandManager.ProcessCommand(command));

    private void DrawTeleportButtons(MountEntry mount)
    {
        if (!lifestream.IsAvailable)
            return;

        var destinations = mount.Sources
            // 交換先は「NPC - 場所 - 価格」の形で書かれている
            .Where(s => s.TextEn.Contains(" - ", StringComparison.Ordinal))
            .Select(s => aetherytes.Resolve(s.TextEn))
            .OfType<Destination>()
            .Distinct();

        foreach (var destination in destinations)
        {
            using var id = ImRaii.PushId((int)destination.AetheryteId);
            DrawButton($"テレポ: {destination.Name}", null, () => lifestream.Teleport(destination.AetheryteId));
        }
    }

    /// <param name="blockedReason">null でなければボタンを無効にして理由を表示する。</param>
    private static void DrawButton(string label, string? blockedReason, Action onClick)
    {
        using (ImRaii.Disabled(blockedReason != null))
        {
            if (ImGui.SmallButton(label))
                onClick();
        }

        if (blockedReason != null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(blockedReason);
    }

    private void DrawSettings()
    {
        var changed = false;
        var width = 120 * ImGuiHelpers.GlobalScale;

        var maxRuns = config.MaxRuns;
        ImGui.SetNextItemWidth(width);
        if (ImGui.InputInt("周回上限", ref maxRuns))
        {
            config.MaxRuns = Math.Clamp(maxRuns, 1, 999);
            changed = true;
        }

        var timeout = config.RunTimeoutMinutes;
        ImGui.SetNextItemWidth(width);
        if (ImGui.InputInt("1周の制限時間(分)", ref timeout))
        {
            config.RunTimeoutMinutes = Math.Clamp(timeout, 3, 120);
            changed = true;
        }

        var stopAtCurrency = config.StopAtCurrencyTarget;
        if (ImGui.Checkbox("トーテムが交換数に達したら周回を停止する", ref stopAtCurrency))
        {
            config.StopAtCurrencyTarget = stopAtCurrency;
            changed = true;
        }

        var useActions = config.UseAutoDutyActions;
        if (ImGui.Checkbox("AutoDuty の事前・合間・終了アクションも実行する", ref useActions))
        {
            config.UseAutoDutyActions = useActions;
            changed = true;
        }

        ImGui.Spacing();
        ImGui.TextWrapped("戦利品のロールはこのプラグインでは行いません。AutoDuty などの設定で自動ロールを有効にしてください。");
        ImGui.TextWrapped("自動化はFFXIVの利用規約で禁止されています。利用は自己責任です。");

        if (changed)
            config.Save();
    }
}
