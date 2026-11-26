// Ported from AIMonitor 2.0 src/AIMonitor.Infrastructure/Providers/Agy/AgyQuotaClient.cs
using AIMonitorMini.Application.Providers;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;

namespace AIMonitorMini.Infrastructure.Providers.Agy;

/// <summary>
/// Quota client adapter for Google Antigravity (AGY) CLI usage and quota reporting.
/// </summary>
public sealed class AgyQuotaClient : IProviderQuotaClient
{
    public const string ProviderId = "agy";
    public const string ValueNote = "AGY shared model-pool quotas; used percentage. Token, cost and history data are not reported.";
    public const string SourceId = "agy_cli";
    public const string SourceLabel = "AGY CLI";
    public const string SetupHint = "Install or sign in to AGY CLI, then refresh.";
    public const string ActionableError = "AGY CLI is not available or not signed in. Install and sign in to AGY, then refresh.";
    public const string NotInstalledError = "AGY CLI was not found. Add agy.exe to PATH and restart AIMonitor.";
    public const string TimeoutError = "AGY usage timed out or exceeded its output limit. Check AGY, then refresh.";
    public const string InvalidResponseError = "AGY returned no usable quota data. Check AGY /usage or update AGY, then refresh.";
    public const string RateLimitedError = "AGY usage checks are temporarily limited. Try again later.";

    private readonly IAgyUsageRunner _runner;
    private readonly IClock _clock;

    public AgyQuotaClient(IAgyUsageRunner runner, IClock clock)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<ProviderSnapshot> GetSnapshotAsync(
        ProviderSnapshotRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            string output = await _runner.ReadUsageAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<Meter> meters = AgyUsageMapper.MapUsage(output);

            return new ProviderSnapshot(
                providerId: ProviderId,
                configured: true,
                meters: meters,
                valueNote: ValueNote,
                fetchedAt: _clock.UtcNow,
                detection: new DetectionInfo(
                    providerId: ProviderId,
                    state: DetectionState.Connected,
                    sourceId: SourceId,
                    sourceLabel: SourceLabel));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (AgyUsageException ex)
        {
            var state = ex.Kind is AgyErrorKind.RateLimited or AgyErrorKind.Timeout or AgyErrorKind.InvalidResponse
                ? DetectionState.Limited
                : DetectionState.NotConnected;

            string safeError = ex.Kind switch
            {
                AgyErrorKind.NotInstalled => NotInstalledError,
                AgyErrorKind.Timeout => TimeoutError,
                AgyErrorKind.InvalidResponse => InvalidResponseError,
                AgyErrorKind.RateLimited => RateLimitedError,
                _ => ActionableError
            };

            return CreateFailureSnapshot(safeError, state);
        }
        catch (Exception)
        {
            // Unexpected runner exception message is never echoed.
            return CreateFailureSnapshot(ActionableError, DetectionState.NotConnected);
        }
    }

    private static ProviderSnapshot CreateFailureSnapshot(string errorMessage, DetectionState state)
    {
        return new ProviderSnapshot(
            providerId: ProviderId,
            configured: state == DetectionState.Limited,
            error: errorMessage,
            setupHint: SetupHint,
            detection: new DetectionInfo(
                providerId: ProviderId,
                state: state,
                sourceId: SourceId,
                sourceLabel: SourceLabel,
                hint: SetupHint));
    }
}
