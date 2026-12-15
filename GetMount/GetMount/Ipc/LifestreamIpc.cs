using Dalamud.Plugin.Ipc;

namespace GetMount.Ipc;

public sealed class LifestreamIpc
{
    private readonly ICallGateSubscriber<uint, byte, bool> teleport =
        Plugin.PluginInterface.GetIpcSubscriber<uint, byte, bool>("Lifestream.Teleport");

    private readonly ICallGateSubscriber<bool> isBusy =
        Plugin.PluginInterface.GetIpcSubscriber<bool>("Lifestream.IsBusy");

    public bool IsAvailable => PluginPresence.IsLoaded("Lifestream");

    public void Teleport(uint aetheryteId)
    {
        try
        {
            if (isBusy.InvokeFunc())
                Plugin.Notify("Lifestream が実行中です");
            else if (!teleport.InvokeFunc(aetheryteId, 0))
                Plugin.Notify("テレポできませんでした(エーテライト未開放などを確認してください)");
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Lifestream の呼び出しに失敗しました");
            Plugin.Notify("Lifestream の呼び出しに失敗しました");
        }
    }
}
