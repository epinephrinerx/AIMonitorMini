using System.Diagnostics;
using AIMonitorMini.Application.Display;

namespace AIMonitorMini.Infrastructure.Display;

public sealed class LegacyMonitorProcesses : ILegacyMonitorProcesses
{
    private const string ProcessName = "AIUsageMonitor";
    private static readonly TimeSpan ClosePollInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan ForceCloseTimeout = TimeSpan.FromSeconds(5);

    public IReadOnlyList<LegacyMonitorProcess> Find()
    {
        try
        {
            var processes = Process.GetProcessesByName(ProcessName);
            var result = new List<LegacyMonitorProcess>(processes.Length);
            foreach (var process in processes)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        result.Add(new LegacyMonitorProcess(process.Id, process.StartTime.ToUniversalTime()));
                    }
                }
                catch (Exception)
                {
                    // Process exited or access denied; skip it.
                }
                finally
                {
                    process.Dispose();
                }
            }

            return result;
        }
        catch (Exception)
        {
            return [];
        }
    }

    public async Task<bool> RequestCloseAsync(
        IReadOnlyList<LegacyMonitorProcess> targets,
        TimeSpan wait,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (targets.Count == 0)
        {
            return true;
        }

        foreach (var target in targets)
        {
            try
            {
                using var process = TryGetValidatedProcess(target);
                process?.CloseMainWindow();
            }
            catch (Exception)
            {
                // Access denied or exited; handled by remaining-check below.
            }
        }

        if (AllExited(targets))
        {
            return true;
        }

        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < wait)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var remaining = wait - deadline.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                break;
            }

            var delay = remaining < ClosePollInterval ? remaining : ClosePollInterval;
            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            if (AllExited(targets))
            {
                return true;
            }
        }

        return AllExited(targets);
    }

    public bool ForceClose(IReadOnlyList<LegacyMonitorProcess> targets)
    {
        if (targets.Count == 0)
        {
            return true;
        }

        foreach (var target in targets)
        {
            try
            {
                using var process = TryGetValidatedProcess(target);
                process?.Kill();
            }
            catch (Exception)
            {
                // Access denied or exited; handled by remaining-check below.
            }
        }

        if (AllExited(targets))
        {
            return true;
        }

        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < ForceCloseTimeout)
        {
            Thread.Sleep(100);
            if (AllExited(targets))
            {
                return true;
            }
        }

        return AllExited(targets);
    }

    private static bool AllExited(IReadOnlyList<LegacyMonitorProcess> targets)
    {
        foreach (var target in targets)
        {
            if (IsTargetStillRunning(target))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsTargetStillRunning(LegacyMonitorProcess target)
    {
        Process? process = null;
        try
        {
            process = Process.GetProcessById(target.ProcessId);
            if (process.HasExited)
            {
                return false;
            }

            if (!string.Equals(process.ProcessName, ProcessName, StringComparison.OrdinalIgnoreCase)
                || process.StartTime.ToUniversalTime() != target.StartTimeUtc)
            {
                return false;
            }

            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (Exception)
        {
            return true;
        }
        finally
        {
            process?.Dispose();
        }
    }

    private static Process? TryGetValidatedProcess(LegacyMonitorProcess target)
    {
        Process? process = null;
        try
        {
            process = Process.GetProcessById(target.ProcessId);
            if (process.HasExited)
            {
                process.Dispose();
                return null;
            }

            if (!string.Equals(process.ProcessName, ProcessName, StringComparison.OrdinalIgnoreCase)
                || process.StartTime.ToUniversalTime() != target.StartTimeUtc)
            {
                process.Dispose();
                return null;
            }

            return process;
        }
        catch (Exception)
        {
            process?.Dispose();
            return null;
        }
    }
}
