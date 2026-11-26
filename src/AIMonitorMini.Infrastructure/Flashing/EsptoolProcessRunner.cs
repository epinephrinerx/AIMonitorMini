using System.Diagnostics;
using System.Text;
using AIMonitorMini.Application.Flashing;

namespace AIMonitorMini.Infrastructure.Flashing;

public sealed class EsptoolProcessRunner : IEsptoolRunner
{
    public static readonly TimeSpan ProcessTimeout = TimeSpan.FromSeconds(180);

    private readonly TimeSpan _timeout;

    public EsptoolProcessRunner(TimeSpan? timeout = null)
    {
        _timeout = timeout ?? ProcessTimeout;
    }

    public async Task<EsptoolRunResult> RunAsync(
        string esptoolPath,
        string portName,
        string binPath,
        Action<int>? onProgress = null,
        Action<string>? onLogLine = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(esptoolPath) || !File.Exists(esptoolPath))
        {
            return new EsptoolRunResult(-1, string.Empty, ExecutableMissing: true);
        }

        var psi = new ProcessStartInfo
        {
            FileName = esptoolPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var arg in EsptoolArguments.Build(portName, binPath))
        {
            psi.ArgumentList.Add(arg);
        }

        Process? process = null;
        try
        {
            process = Process.Start(psi);
        }
        catch
        {
            return new EsptoolRunResult(-1, string.Empty, StartFailed: true);
        }

        if (process is null)
        {
            return new EsptoolRunResult(-1, string.Empty, StartFailed: true);
        }

        using (process)
        {
            var logBuilder = new StringBuilder();
            var logGate = new object();

            void AppendLine(string? line)
            {
                if (line is null)
                {
                    return;
                }

                lock (logGate)
                {
                    logBuilder.AppendLine(line);
                }

                onLogLine?.Invoke(line);
                if (EsptoolProgress.TryParse(line, out var pct))
                {
                    onProgress?.Invoke(pct);
                }
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_timeout);

            var stdoutTask = ReadStreamLinesAsync(process.StandardOutput, AppendLine, timeoutCts.Token);
            var stderrTask = ReadStreamLinesAsync(process.StandardError, AppendLine, timeoutCts.Token);

            var timedOut = false;
            try
            {
                await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                timedOut = true;
                TryKillProcessTree(process);
            }
            catch (OperationCanceledException)
            {
                TryKillProcessTree(process);
                throw;
            }

            if (!timedOut)
            {
                try
                {
                    await Task.WhenAll(stdoutTask, stderrTask).WaitAsync(timeoutCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    timedOut = true;
                    TryKillProcessTree(process);
                }
            }

            if (timedOut)
            {
                try
                {
                    await Task.WhenAll(stdoutTask, stderrTask).WaitAsync(TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    // Pipe remained open (e.g., orphaned child); proceed with TimedOut.
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // Expected when timeoutCts cancelled the readers.
                }
            }

            string fullLog;
            lock (logGate)
            {
                fullLog = logBuilder.ToString();
            }

            return new EsptoolRunResult(
                timedOut ? -1 : process.ExitCode,
                fullLog,
                TimedOut: timedOut);
        }
    }

    private static async Task ReadStreamLinesAsync(
        StreamReader reader,
        Action<string?> onLine,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
            {
                break;
            }

            onLine(line);
        }
    }

    private static void TryKillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Best-effort process tree kill.
        }
    }
}
