namespace GetMount.Data;

/// <summary>読み込み済みのマウント一覧。読み込みはバックグラウンドで行う。</summary>
public sealed class MountCatalog : IDisposable
{
    private readonly FfxivCollectClient client;
    private readonly CancellationTokenSource cancellation = new();
    private Task? loading;

    public MountCatalog(FfxivCollectClient client) => this.client = client;

    public IReadOnlyList<MountEntry> Mounts { get; private set; } = [];

    public bool IsLoading => loading is { IsCompleted: false };

    public string? Error { get; private set; }

    public void Reload(bool forceRefresh = false)
    {
        if (IsLoading)
            return;

        Error = null;
        var token = cancellation.Token;
        loading = Task.Run(async () =>
        {
            try
            {
                var mounts = await client.LoadAsync(forceRefresh, token);
                Mounts = mounts.OrderByDescending(m => m.Id).ToList();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // アンロード中
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, "マウント一覧を読み込めませんでした");
                Error = ex.Message;
            }
        }, token);
    }

    public void Dispose()
    {
        cancellation.Cancel();
        client.Dispose();
        cancellation.Dispose();
    }
}
