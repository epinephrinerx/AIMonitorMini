using System.Diagnostics;
using AIMonitorMini.Application.Display;
using AIMonitorMini.Infrastructure.Display;

namespace AIMonitorMini.Infrastructure.Tests.Spec.P5;

/// <summary>Skipped (not passed) when a real AIUsageMonitor process is running; nothing is ever closed or killed.</summary>
public sealed class RequiresNoLegacyMonitorFactAttribute : FactAttribute
{
    public RequiresNoLegacyMonitorFactAttribute()
    {
        var running = Process.GetProcessesByName("AIUsageMonitor");
        try
        {
            if (running.Length > 0)
            {
                Skip = "A real AIUsageMonitor process is running on this machine.";
            }
        }
        finally
        {
            foreach (var p in running)
            {
                p.Dispose();
            }
        }
    }
}

/// <summary>SPEC_MINI 31.2 P3 + K44.3/K44.4/31.5: only the no-process case is testable.</summary>
public sealed class LegacyMonitorProcessesSpecTests
{
    [RequiresNoLegacyMonitorFact]
    public void Find_returns_empty_when_no_AIUsageMonitor_process_exists()
    {
        Assert.Empty(new LegacyMonitorProcesses().Find());
    }

    [RequiresNoLegacyMonitorFact]
    public async Task RequestCloseAsync_with_an_empty_target_list_succeeds_and_ForceClose_is_harmless()
    {
        var p = new LegacyMonitorProcesses();

        Assert.True(await p.RequestCloseAsync([], TimeSpan.FromMilliseconds(300), CancellationToken.None));
        Assert.True(p.ForceClose([]));
    }

    [RequiresNoLegacyMonitorFact]
    public async Task A_target_that_is_not_a_running_AIUsageMonitor_counts_as_gone_and_is_never_touched() // K44.3 revalidation
    {
        var self = Process.GetCurrentProcess();
        var stale = new LegacyMonitorProcess(self.Id, self.StartTime.ToUniversalTime()); // a real PID, but not AIUsageMonitor
        var p = new LegacyMonitorProcesses();

        Assert.True(await p.RequestCloseAsync([stale], TimeSpan.FromMilliseconds(300), CancellationToken.None));
        Assert.True(p.ForceClose([stale]));
        Assert.False(self.HasExited); // the test process itself is still alive
    }

    [RequiresNoLegacyMonitorFact]
    public async Task A_cancelled_token_throws_OperationCanceledException() // K44.4
    {
        var p = new LegacyMonitorProcesses();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => p.RequestCloseAsync([new LegacyMonitorProcess(int.MaxValue, DateTime.UtcNow)], TimeSpan.FromSeconds(5), cts.Token));
    }
}
