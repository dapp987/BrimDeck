namespace BrimDeck.Core;

// Only forward release checks. Even reading the stock backend's pending state can erase a
// shared download or consume a failed-restart notification belonging to a stock installation.
public sealed class EnhancedUpdates(IAppUpdateBackend upstream) : IAppUpdateBackend
{
    public string CurrentVersion => upstream.CurrentVersion;
    public bool CanInstall => false;
    public AppRelease? PendingRelease => null;

    public Task<AppRelease?> CheckAsync(CancellationToken cancellation) => upstream.CheckAsync(cancellation);
    public Task<AppRelease?> CheckAsync(bool beta, CancellationToken cancellation) => upstream.CheckAsync(beta, cancellation);

    public Task DownloadAsync(AppRelease release, Action<int> progress, CancellationToken cancellation) =>
        throw new InvalidOperationException("Enhanced cannot download stock updates.");
    public void PrepareRestart() => throw new InvalidOperationException("Enhanced cannot install stock updates.");

    public static bool BlocksHelper(string[] args) => args is [PortableUpdate.HelperArgument or PortableUpdate.ElevatedArgument, ..];
}
