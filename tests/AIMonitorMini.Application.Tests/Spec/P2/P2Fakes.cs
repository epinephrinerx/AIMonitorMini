using AIMonitorMini.Application.Providers;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;

namespace AIMonitorMini.Application.Tests.Spec.P2;

internal sealed class P2FakeClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = now;
}

/// <summary>Quota client whose behaviour is a delegate; records calls and the token it received.</summary>
internal sealed class P2FakeClient(Func<ProviderSnapshotRequest, CancellationToken, Task<ProviderSnapshot>> behaviour)
    : IProviderQuotaClient
{
    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public CancellationToken ReceivedToken { get; private set; }

    public ProviderSnapshotRequest? ReceivedRequest { get; private set; }

    public Task<ProviderSnapshot> GetSnapshotAsync(ProviderSnapshotRequest request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        ReceivedToken = cancellationToken;
        ReceivedRequest = request;
        Started.TrySetResult();
        return behaviour(request, cancellationToken);
    }

    public static ProviderSnapshot OkSnapshot(string providerId, double percent = 10)
    {
        Meter[] meters = [new("session", "five_hour", "Session", "5-hour window", percent)];
        return new ProviderSnapshot(providerId, configured: true, meters: meters);
    }

    public static P2FakeClient Ok(string providerId, double percent = 10) =>
        new((_, _) => Task.FromResult(OkSnapshot(providerId, percent)));

    public static P2FakeClient Throws(Exception exception) =>
        new((_, _) => Task.FromException<ProviderSnapshot>(exception));

    /// <summary>Hangs until its token is cancelled (cooperative client).</summary>
    public static P2FakeClient HangsUntilCancelled() =>
        new(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return OkSnapshot("never");
        });

    /// <summary>Ignores its token and completes only when the gate is opened (uncooperative client).</summary>
    public static P2FakeClient Gated(TaskCompletionSource<ProviderSnapshot> gate) =>
        new((_, _) => gate.Task);
}
