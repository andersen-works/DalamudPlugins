using GetMount.Data;
using GetMount.Game;
using GetMount.Ipc;

namespace GetMount.Farming;

public sealed record FarmRequest(MountEntry Mount, Duty Duty, CurrencyCost? Currency);

/// <summary>AutoDuty を1周ずつ実行し、周回の合間に終了条件を確認する。</summary>
public sealed class FarmController
{
    private static readonly TimeSpan EnterTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan StuckInDutyTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(5);

    private readonly AutoDutyIpc autoDuty;
    private readonly Configuration config;

    private FarmRequest? request;
    private DateTime runStarted;
    private DateTime? idleSince;
    private bool enteredDuty;
    private bool dutyCompleted;
    private bool waitingForNextRun;

    public FarmController(AutoDutyIpc autoDuty, Configuration config)
    {
        this.autoDuty = autoDuty;
        this.config = config;
    }

    public bool IsActive => request != null;

    public FarmRequest? Current => request;

    public int CompletedRuns { get; private set; }

    public void Start(FarmRequest newRequest)
    {
        if (IsActive)
            return;

        if (!autoDuty.IsAvailable)
        {
            Plugin.Notify("AutoDuty が有効になっていません");
            return;
        }

        if (GameState.InDuty)
        {
            Plugin.Notify("コンテンツの外で開始してください");
            return;
        }

        try
        {
            if (!autoDuty.IsStopped())
            {
                Plugin.Notify("AutoDuty が実行中です。停止してから開始してください");
                return;
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "AutoDuty の状態を取得できませんでした");
            Plugin.Notify("AutoDuty と通信できませんでした");
            return;
        }

        request = newRequest;
        CompletedRuns = 0;

        var reason = Evaluate();
        if (reason != FarmStopReason.None)
        {
            Finish(FarmRules.Describe(reason));
            return;
        }

        BeginRun();
    }

    public void Stop() => Abort("停止しました");

    public void OnDutyCompleted()
    {
        if (request != null && enteredDuty)
            dutyCompleted = true;
    }

    public void Update()
    {
        if (request == null)
            return;

        try
        {
            Tick();
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "周回中にエラーが発生しました");
            Abort("エラーが発生したため停止しました(/xllog を確認してください)");
        }
    }

    private void Tick()
    {
        var now = DateTime.UtcNow;

        if (GameState.BetweenAreas)
        {
            idleSince = null;
            return;
        }

        var inDuty = GameState.InDuty;
        var stopped = autoDuty.IsStopped();

        if (waitingForNextRun)
        {
            // 戦利品がインベントリに反映されるまで少し待ってから判定する
            if (now - idleSince < SettleTime)
                return;

            var reason = Evaluate();
            if (reason != FarmStopReason.None)
                Finish(FarmRules.Describe(reason));
            else
                BeginRun();
            return;
        }

        if (inDuty)
        {
            enteredDuty = true;

            if (now - runStarted > TimeSpan.FromMinutes(config.RunTimeoutMinutes))
            {
                Abort("1周の制限時間を超えたため停止しました");
                return;
            }

            if (!stopped)
            {
                idleSince = null;
                return;
            }

            idleSince ??= now;
            if (now - idleSince > StuckInDutyTimeout)
                Abort("AutoDuty がコンテンツ内で停止したままのため中断しました");
            return;
        }

        if (!enteredDuty)
        {
            if (now - runStarted > EnterTimeout)
                Abort("コンテンツに入れなかったため停止しました");
            else if (stopped && now - runStarted > TimeSpan.FromSeconds(15))
                Abort("AutoDuty が開始できませんでした");
            return;
        }

        if (!stopped)
        {
            idleSince = null;
            return;
        }

        if (!dutyCompleted)
        {
            Abort("クリアせずに退出したため停止しました");
            return;
        }

        idleSince ??= now;
        CompletedRuns++;
        waitingForNextRun = true;
    }

    private FarmStopReason Evaluate()
    {
        var mount = request!.Mount;
        var currency = config.StopAtCurrencyTarget ? request.Currency : null;

        return FarmRules.Evaluate(new FarmProgress(
            GameState.IsMountOwned(mount.Id),
            mount.ItemId is { } item ? GameState.ItemCount(item) : 0,
            currency == null ? 0 : GameState.ItemCount(currency.ItemId),
            currency?.Count ?? 0,
            CompletedRuns,
            config.MaxRuns));
    }

    private void BeginRun()
    {
        enteredDuty = false;
        dutyCompleted = false;
        waitingForNextRun = false;
        idleSince = null;
        runStarted = DateTime.UtcNow;

        try
        {
            if (!autoDuty.OverrideForUnrestrictedTrial())
            {
                Abort("AutoDuty の設定を上書きできませんでした");
                return;
            }

            autoDuty.RunOnce(request!.Duty.TerritoryId, !config.UseAutoDutyActions);
            Plugin.Log.Information("周回 {Run} 開始: {Duty}", CompletedRuns + 1, request.Duty.Name);
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "AutoDuty を開始できませんでした");
            Abort("AutoDuty を開始できませんでした");
        }
    }

    private void Abort(string message)
    {
        if (request == null)
            return;

        autoDuty.Stop();
        Finish(message);
    }

    private void Finish(string message)
    {
        var name = request!.Mount.Name;
        request = null;
        autoDuty.RestoreSettings();
        Plugin.Notify($"{name}: {message}({CompletedRuns}周)");
    }
}
