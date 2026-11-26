using AIMonitorMini.Application.Display;
using AIMonitorMini.Application.Settings;
using AIMonitorMini.Application.Time;

namespace AIMonitorMini.Application.Flashing;

public enum FlashResult
{
    Succeeded,
    FlashedNoReply,
    PortBusy,
    Failed,
    TimedOut,
}

public sealed record FlashOutcome(FlashResult Result, string Message, string Log);

public sealed class FirmwareFlasher
{
    public static readonly TimeSpan SuspendTimeout = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan VerifyTimeout = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan VerifyRetryInterval = TimeSpan.FromSeconds(1);

    private readonly IDisplayFeedControl _displayFeed;
    private readonly IEsptoolRunner _esptoolRunner;
    private readonly ISerialDisplayPort _serialPort;
    private readonly IClock _clock;
    private readonly IDelay _delay;
    private readonly ISettingsStore _settingsStore;

    public FirmwareFlasher(
        IDisplayFeedControl displayFeed,
        IEsptoolRunner esptoolRunner,
        ISerialDisplayPort serialPort,
        IClock clock,
        IDelay delay,
        ISettingsStore settingsStore)
    {
        _displayFeed = displayFeed ?? throw new ArgumentNullException(nameof(displayFeed));
        _esptoolRunner = esptoolRunner ?? throw new ArgumentNullException(nameof(esptoolRunner));
        _serialPort = serialPort ?? throw new ArgumentNullException(nameof(serialPort));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _delay = delay ?? throw new ArgumentNullException(nameof(delay));
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
    }

    public async Task<FlashOutcome> FlashAsync(
        string esptoolPath,
        string portName,
        string binPath,
        string firmwareVersion,
        Action<int>? onProgress = null,
        Action<string>? onLogLine = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(portName);
        ArgumentException.ThrowIfNullOrWhiteSpace(binPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(firmwareVersion);

        ISerialDisplayConnection? verifyConnection = null;
        var suspendAttempted = false;
        try
        {
            if (string.IsNullOrWhiteSpace(esptoolPath) || !File.Exists(esptoolPath))
            {
                return new FlashOutcome(
                    FlashResult.Failed,
                    "esptool.exe is missing. Reinstall AIMonitor Mini.",
                    string.Empty);
            }

            using var suspendCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            try
            {
                suspendAttempted = true;
                var suspendTask = _displayFeed.SuspendAsync(suspendCts.Token);
                var timeoutTask = _delay.DelayAsync(SuspendTimeout, timeoutCts.Token);
                var completedTask = await Task.WhenAny(suspendTask, timeoutTask).ConfigureAwait(false);
                if (completedTask != suspendTask)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    suspendCts.Cancel();
                    return new FlashOutcome(FlashResult.Failed, "Could not pause the display feed.", string.Empty);
                }

                timeoutCts.Cancel();
                await suspendTask.ConfigureAwait(false);
                suspendCts.Cancel();
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return new FlashOutcome(FlashResult.Failed, "Could not pause the display feed.", string.Empty);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return new FlashOutcome(FlashResult.Failed, "Could not pause the display feed.", string.Empty);
            }

            var runResult = await _esptoolRunner.RunAsync(
                esptoolPath,
                portName,
                binPath,
                onProgress,
                onLogLine,
                cancellationToken).ConfigureAwait(false);

            if (runResult.ExecutableMissing)
            {
                return new FlashOutcome(
                    FlashResult.Failed,
                    "esptool.exe is missing. Reinstall AIMonitor Mini.",
                    runResult.Log);
            }

            if (runResult.StartFailed)
            {
                return new FlashOutcome(
                    FlashResult.Failed,
                    "Could not start esptool.",
                    runResult.Log);
            }

            if (runResult.TimedOut)
            {
                return new FlashOutcome(
                    FlashResult.TimedOut,
                    "Flashing timed out after 180 s.",
                    runResult.Log);
            }

            if (runResult.ExitCode != 0)
            {
                if (IsPortBusy(runResult.Log))
                {
                    return new FlashOutcome(
                        FlashResult.PortBusy,
                        "The port is in use by another program. Close it and try again.",
                        runResult.Log);
                }

                return new FlashOutcome(
                    FlashResult.Failed,
                    $"esptool exited with code {runResult.ExitCode}.",
                    runResult.Log);
            }

            var (verified, connection) = await VerifyBoardAsync(portName, cancellationToken).ConfigureAwait(false);
            verifyConnection = connection;
            if (!verified)
            {
                return new FlashOutcome(
                    FlashResult.FlashedNoReply,
                    "Flashed, but the board did not answer. Unplug and replug it.",
                    runResult.Log);
            }

            var settings = _settingsStore.Load();
            _settingsStore.Save(settings with { LastFlashedFirmware = firmwareVersion });

            return new FlashOutcome(
                FlashResult.Succeeded,
                $"Flashed {firmwareVersion} to {portName}.",
                runResult.Log);
        }
        finally
        {
            try
            {
                verifyConnection?.Dispose();
            }
            catch
            {
                // Best-effort cleanup of verify port.
            }

            try
            {
                if (suspendAttempted)
                {
                    _displayFeed.Resume();
                }
            }
            catch
            {
                // K5: Resume must never throw.
            }
        }
    }

    private async Task<(bool Verified, ISerialDisplayConnection? Connection)> VerifyBoardAsync(
        string portName,
        CancellationToken cancellationToken)
    {
        var deadline = _clock.UtcNow + VerifyTimeout;
        ISerialDisplayConnection? connection = null;

        var nextPingAt = _clock.UtcNow;
        try
        {
            while (_clock.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (_clock.UtcNow < nextPingAt)
                {
                    await _delay.DelayAsync(nextPingAt - _clock.UtcNow, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                nextPingAt = _clock.UtcNow + VerifyRetryInterval;

                if (connection is null)
                {
                    try
                    {
                        connection = _serialPort.Open(portName);
                    }
                    catch
                    {
                        await _delay.DelayAsync(VerifyRetryInterval, cancellationToken).ConfigureAwait(false);
                        continue;
                    }
                }

                try
                {
                    connection.WriteLine(DisplayFeed.PingLine);
                    string? line;
                    while (_clock.UtcNow < nextPingAt &&
                           (line = connection.ReadLine(nextPingAt - _clock.UtcNow)) is not null)
                    {
                        if (string.Equals(line.Trim(), DisplayFeed.ExpectedPong, StringComparison.Ordinal))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            return (true, connection);
                        }
                    }
                }
                catch (Exception)
                {
                    try
                    {
                        connection.Dispose();
                    }
                    catch
                    {
                        // Ignore dispose errors on retry.
                    }

                    connection = null;
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }
        }
        catch
        {
            try
            {
                connection?.Dispose();
            }
            catch
            {
                // Best-effort cleanup on cancellation or error.
            }

            throw;
        }

        try
        {
            connection?.Dispose();
        }
        catch
        {
            // Best-effort cleanup when verification times out.
        }

        cancellationToken.ThrowIfCancellationRequested();
        return (false, null);
    }

    private static bool IsPortBusy(string log)
    {
        if (string.IsNullOrEmpty(log))
        {
            return false;
        }

        return log.Contains("could not open port", StringComparison.OrdinalIgnoreCase)
            || log.Contains("PermissionError", StringComparison.OrdinalIgnoreCase)
            || log.Contains("Access is denied", StringComparison.OrdinalIgnoreCase);
    }
}
