using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;

namespace AIMonitorMini.Application.Providers;

public sealed record ProviderRegistration(string Id, string Name, IProviderQuotaClient Client);

/// <summary>Refreshes enabled providers concurrently and returns one coherent round.</summary>
public sealed class RefreshAllUseCase
{
    private readonly IReadOnlyList<ProviderRegistration> _clients;
    private readonly IClock _clock;
    private readonly TimeSpan _perClientTimeout;

    public RefreshAllUseCase(IEnumerable<ProviderRegistration> clients, IClock clock, TimeSpan? perClientTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(clients);
        _clients = clients.ToArray();
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
        _perClientTimeout = perClientTimeout ?? TimeSpan.FromSeconds(60);
        if (_perClientTimeout <= TimeSpan.Zero || _perClientTimeout == Timeout.InfiniteTimeSpan)
            throw new ArgumentOutOfRangeException(nameof(perClientTimeout));
    }

    public async Task<IReadOnlyDictionary<string, ProviderSnapshot>> RefreshAsync(ProviderSnapshotRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        var tasks = _clients.Where(c => !request.DisabledProviders.Contains(c.Id)
            && (request.OnlyProviderId is null || string.Equals(request.OnlyProviderId, c.Id, StringComparison.OrdinalIgnoreCase)))
            .Select(c => RefreshOneAsync(c, request, ct)).ToArray();
        var snapshots = await Task.WhenAll(tasks).ConfigureAwait(false);
        return snapshots.ToDictionary(s => s.Id, s => s.Snapshot, StringComparer.OrdinalIgnoreCase);
    }

    private async Task<(string Id, ProviderSnapshot Snapshot)> RefreshOneAsync(ProviderRegistration registration, ProviderSnapshotRequest request, CancellationToken callerToken)
    {
        using var timeout = new CancellationTokenSource(_perClientTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(callerToken, timeout.Token);
        try { return (registration.Id, await registration.Client.GetSnapshotAsync(request, linked.Token).ConfigureAwait(false)); }
        catch (OperationCanceledException) when (callerToken.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            return (registration.Id, new ProviderSnapshot(registration.Id, configured: true, error: "Timed out", fetchedAt: _clock.UtcNow));
        }
        catch (Exception)
        {
            callerToken.ThrowIfCancellationRequested();
            return (registration.Id, new ProviderSnapshot(registration.Id, configured: true, error: "Refresh failed", fetchedAt: _clock.UtcNow));
        }
    }
}
