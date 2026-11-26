namespace AIMonitorMini.Application.Time;

public interface IDelay
{
    Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken = default);
}
