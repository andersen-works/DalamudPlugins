using Lumina.Excel.Sheets;

namespace GetMount.Data;

public sealed record Duty(uint TerritoryId, string Name, bool AllowsUnrestricted);

public static class DutyResolver
{
    /// <summary>FFXIV Collect の related_id は ContentFinderCondition の行ID。</summary>
    public static Duty? Resolve(MountSource source)
    {
        if (source.Type != SourceTypes.Trial || source.RelatedType != "Instance" || source.RelatedId is not { } id)
            return null;

        if (!Plugin.DataManager.GetExcelSheet<ContentFinderCondition>().TryGetRow(id, out var row))
            return null;

        var territory = row.TerritoryType.RowId;
        return territory == 0 ? null : new Duty(territory, row.Name.ExtractText(), row.AllowUndersized);
    }
}
