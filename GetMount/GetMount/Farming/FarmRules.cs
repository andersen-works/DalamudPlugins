namespace GetMount.Farming;

public enum FarmStopReason
{
    None,
    MountOwned,
    DropObtained,
    CurrencyReached,
    RunLimit,
}

/// <param name="CurrencyTarget">0 以下なら通貨では停止しない。</param>
public readonly record struct FarmProgress(
    bool MountOwned,
    int DropItemCount,
    int CurrencyCount,
    int CurrencyTarget,
    int CompletedRuns,
    int MaxRuns);

public static class FarmRules
{
    /// <summary>次の周回に進まず終了すべき理由。続行なら <see cref="FarmStopReason.None"/>。</summary>
    public static FarmStopReason Evaluate(FarmProgress p)
    {
        if (p.MountOwned)
            return FarmStopReason.MountOwned;
        if (p.DropItemCount > 0)
            return FarmStopReason.DropObtained;
        if (p.CurrencyTarget > 0 && p.CurrencyCount >= p.CurrencyTarget)
            return FarmStopReason.CurrencyReached;
        if (p.CompletedRuns >= p.MaxRuns)
            return FarmStopReason.RunLimit;
        return FarmStopReason.None;
    }

    public static string Describe(FarmStopReason reason) => reason switch
    {
        FarmStopReason.MountOwned => "マウントを習得済みです",
        FarmStopReason.DropObtained => "マウントの笛がドロップしました",
        FarmStopReason.CurrencyReached => "交換に必要な数が集まりました",
        FarmStopReason.RunLimit => "周回上限に達しました",
        _ => string.Empty,
    };
}
