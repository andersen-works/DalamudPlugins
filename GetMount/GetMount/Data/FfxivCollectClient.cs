namespace GetMount.Data;

/// <summary>FFXIV Collect からマウント一覧を取得し、プラグイン設定フォルダにキャッシュする。</summary>
public sealed class FfxivCollectClient : IDisposable
{
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromDays(7);

    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly string englishPath;
    private readonly string japanesePath;

    public FfxivCollectClient(string cacheDirectory)
    {
        Directory.CreateDirectory(cacheDirectory);
        englishPath = Path.Combine(cacheDirectory, "mounts_en.json");
        japanesePath = Path.Combine(cacheDirectory, "mounts_ja.json");
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GetMount/0.1");
    }

    public async Task<List<MountEntry>> LoadAsync(bool forceRefresh, CancellationToken token)
    {
        var hasCache = File.Exists(englishPath) && File.Exists(japanesePath);
        var isFresh = hasCache && DateTime.UtcNow - File.GetLastWriteTimeUtc(englishPath) < CacheLifetime;

        if (!forceRefresh && isFresh)
            return await ReadCacheAsync(token);

        try
        {
            var english = await http.GetStringAsync("https://ffxivcollect.com/api/mounts?language=en", token);
            var japanese = await http.GetStringAsync("https://ffxivcollect.com/api/mounts?language=ja", token);
            var mounts = MountDataParser.Parse(english, japanese); // 壊れた応答はキャッシュしない
            await File.WriteAllTextAsync(japanesePath, japanese, token);
            await File.WriteAllTextAsync(englishPath, english, token);
            return mounts;
        }
        catch (Exception ex) when (hasCache && !token.IsCancellationRequested)
        {
            Plugin.Log.Warning(ex, "マウント一覧の更新に失敗したためキャッシュを使います");
            return await ReadCacheAsync(token);
        }
    }

    private async Task<List<MountEntry>> ReadCacheAsync(CancellationToken token)
        => MountDataParser.Parse(
            await File.ReadAllTextAsync(englishPath, token),
            await File.ReadAllTextAsync(japanesePath, token));

    public void Dispose() => http.Dispose();
}
