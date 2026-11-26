namespace AIMonitorMini.Application.Display;

public sealed record LegacyMonitorProcess(int ProcessId, DateTime StartTimeUtc);

public interface ILegacyMonitorProcesses
{
    IReadOnlyList<LegacyMonitorProcess> Find();
    Task<bool> RequestCloseAsync(IReadOnlyList<LegacyMonitorProcess> targets, TimeSpan wait, CancellationToken cancellationToken);
    bool ForceClose(IReadOnlyList<LegacyMonitorProcess> targets);
}
