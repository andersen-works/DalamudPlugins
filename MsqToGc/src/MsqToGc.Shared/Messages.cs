using System.Text.Json;
using System.Text.Json.Serialization;

namespace MsqToGc.Shared;

public enum RunState { Idle, PreCheck, WaitingPermit, Running, Leveling, Selling, Paused, Completed, Failed }

public enum CommandKind { Start, Pause, Resume, Stop }

/// <summary>窓の現在の状況。Id はキャラクターの ContentId（JSで丸められないよう文字列）。</summary>
public sealed record StatusReport
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string World { get; init; } = "";
    public int Level { get; init; }
    public string Job { get; init; } = "";
    public int QuestId { get; init; }
    public string QuestName { get; init; } = "";
    public int Sequence { get; init; }
    public int Step { get; init; }
    public int Done { get; init; }
    public int Total { get; init; }
    public RunState State { get; init; }
    public string Area { get; init; } = "";
    public int StallCount { get; init; }
    public string LastError { get; init; } = "";
    public string WaitReason { get; init; } = "";
    public long ElapsedSeconds { get; init; }
    public bool WantsLease { get; init; }
    public bool HasLease { get; init; }
    public bool InDuty { get; init; }
    public bool DutyRunning { get; init; }
    public bool NavBuilding { get; init; }
    /// <summary>近接の判定に使う。0 は不明。</summary>
    public int Territory { get; init; }
    public float X { get; init; }
    public float Y { get; init; }
    public float Z { get; init; }
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ReportMessage), "report")]
[JsonDerivedType(typeof(EventMessage), "event")]
[JsonDerivedType(typeof(CommandMessage), "command")]
[JsonDerivedType(typeof(PolicyMessage), "policy")]
public abstract record Message;

/// <summary>窓 → 司令塔。数秒ごとと状態が変わったとき。リースの更新も兼ねる。</summary>
public sealed record ReportMessage(StatusReport Report) : Message;

/// <summary>窓 → 司令塔。記録に残す出来事。</summary>
public sealed record EventMessage(string Id, string Kind, string Text) : Message;

/// <summary>司令塔 → 窓。</summary>
public sealed record CommandMessage(CommandKind Command) : Message;

/// <summary>司令塔 → 窓。report への返事。HoldReason があるとクエストの区切りで、NearReason があるとすぐに待つ。</summary>
public sealed record PolicyMessage(bool LeaseGranted, string? LeaseReason, string? HoldReason, string? NearReason = null, string? FcFounder = null) : Message;

public static class Wire
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static byte[] Serialize(Message message) => JsonSerializer.SerializeToUtf8Bytes(message, Options);

    public static Message? Deserialize(ReadOnlySpan<byte> bytes)
    {
        try { return JsonSerializer.Deserialize<Message>(bytes, Options); }
        catch (Exception e) when (e is JsonException or NotSupportedException) { return null; }
    }
}
