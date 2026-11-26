// Ported from AIMonitor 2.0 src/AIMonitor.Infrastructure/Providers/Agy/IAgyUsageRunner.cs
namespace AIMonitorMini.Infrastructure.Providers.Agy;

/// <summary>
/// Abstraction for invoking the AGY CLI command that produces raw usage JSON.
/// </summary>
public interface IAgyUsageRunner
{
    Task<string> ReadUsageAsync(CancellationToken cancellationToken);
}
