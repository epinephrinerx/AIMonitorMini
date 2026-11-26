using AIMonitorMini.Application.Time;

namespace AIMonitorMini.Infrastructure.Time;

public sealed class SystemDelay : IDelay
{
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken = default)
    {
        return Task.Delay(delay, cancellationToken);
    }
}
