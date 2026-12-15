using System.Numerics;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc.Exceptions;
using Dalamud.Plugin.Services;

namespace MsqToGc.Plugin;

/// <summary>他プラグインの IPC。名前と型は docs/ipc.md のとおり。失敗は呼び出し元に既定値で返す。</summary>
internal sealed class Ipc(IDalamudPluginInterface pi, IPluginLog log)
{
    /// <summary>Questionable の StepData。Dalamud が同名プロパティに詰め替える。</summary>
    public sealed class StepData
    {
        public string QuestId { get; set; } = "";
        public byte Sequence { get; set; }
        public int Step { get; set; }
        public string InteractionType { get; set; } = "";
        public Vector3? Position { get; set; }
        public uint TerritoryId { get; set; }
    }

    public bool QuestionableRunning() => Try(() => pi.GetIpcSubscriber<bool>("Questionable.IsRunning").InvokeFunc(), false);

    public StepData? QuestionableStep() =>
        Try(() => pi.GetIpcSubscriber<StepData?>("Questionable.GetCurrentStepData").InvokeFunc(), null);

    public bool StartQuest(string questId, bool single)
    {
        var name = single ? "Questionable.StartSingleQuest" : "Questionable.StartQuest";
        return Try(() => pi.GetIpcSubscriber<string, bool>(name).InvokeFunc(questId), false);
    }

    public void StopQuestionable() =>
        Try(() => pi.GetIpcSubscriber<string, bool>("Questionable.Stop").InvokeFunc("MsqToGc"), false);

    public float NavBuildProgress() => Try(() => pi.GetIpcSubscriber<float>("vnavmesh.Nav.BuildProgress").InvokeFunc(), -1f);
    public bool NavReady() => Try(() => pi.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady").InvokeFunc(), true);
    public void NavReload() => Try(() => pi.GetIpcSubscriber<bool>("vnavmesh.Nav.Reload").InvokeFunc(), false);

    public void NavMoveCloseTo(Vector3 destination, float range) =>
        Try(() => pi.GetIpcSubscriber<Vector3, bool, float, bool>("vnavmesh.SimpleMove.PathfindAndMoveCloseTo")
            .InvokeFunc(destination, false, range), false);
    public bool NavMoving() =>
        Try(() => pi.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress").InvokeFunc(), false)
        || Try(() => pi.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning").InvokeFunc(), false);
    public void NavStop() => Do(() => pi.GetIpcSubscriber<object>("vnavmesh.Path.Stop").InvokeAction());

    public void LifestreamAbort() => Do(() => pi.GetIpcSubscriber<object>("Lifestream.Abort").InvokeAction());

    public bool AutoDutyStopped() => Try(() => pi.GetIpcSubscriber<bool>("AutoDuty.IsStopped").InvokeFunc(), true);
    public bool AutoDutyHasPath(uint territory) =>
        Try(() => pi.GetIpcSubscriber<uint, bool>("AutoDuty.ContentHasPath").InvokeFunc(territory), false);
    public void AutoDutyStop() => Do(() => pi.GetIpcSubscriber<object>("AutoDuty.Stop").InvokeAction());
    public void AutoDutyLevelingMode(int mode) =>
        Do(() => pi.GetIpcSubscriber<int, object>("AutoDuty.SetLevelingMode").InvokeAction(mode));
    public void AutoDutySetConfig(string name, string value) =>
        Do(() => pi.GetIpcSubscriber<string, string, object>("AutoDuty.SetConfig").InvokeAction(name, value));
    public void AutoDutyRun(uint territory, int loops, bool bareMode) =>
        Do(() => pi.GetIpcSubscriber<uint, int, bool, object>("AutoDuty.Run").InvokeAction(territory, loops, bareMode));

    private T Try<T>(Func<T> call, T fallback)
    {
        try { return call(); }
        catch (IpcError e)
        {
            log.Verbose(e, "IPC failed");
            return fallback;
        }
    }

    private void Do(Action call) => Try(() => { call(); return true; }, false);
}
