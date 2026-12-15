namespace GetMount.Ipc;

public static class PluginPresence
{
    public static bool IsLoaded(string internalName)
        => Plugin.PluginInterface.InstalledPlugins.Any(p => p.InternalName == internalName && p.IsLoaded);
}
