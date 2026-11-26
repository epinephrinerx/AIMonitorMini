using AIMonitorMini.Application.Display;

namespace AIMonitorMini.Tray.Presentation;

public enum BusyPortChoice { CloseMonitor, FindAnotherPort, DoNothing, Cancel }

internal sealed class BusyPortPrompter(
    ILegacyMonitorProcesses processes,
    Func<IReadOnlyList<string>, Task<BusyPortChoice>> ask,
    Func<Task<bool>> askForce,
    Action<string> notify,
    Func<IReadOnlyCollection<string>, string?> findPort,
    Action<string> usePort,
    Action retryNow,
    Func<bool> feedConnected,
    Func<bool> feedSuspended)
{
    private readonly SemaphoreSlim _dialogGate = new(1, 1);
    private long _eventSequence;
    private long _askedSequence = -1;
    private bool _wasBusy;

    public async Task OnBusyPortsChangedAsync(IReadOnlyList<string> ports)
    {
        if (ports.Count == 0)
        {
            _wasBusy = false;
            return;
        }

        if (!_wasBusy)
        {
            _wasBusy = true;
            _eventSequence++;
        }
        var sequence = _eventSequence;
        if (!CanPrompt(sequence) || _askedSequence == sequence || !_dialogGate.Wait(0)) return;
        try
        {
            if (!CanPrompt(sequence) || _askedSequence == sequence) return;
            IReadOnlyList<LegacyMonitorProcess> targets;
            try { targets = processes.Find(); } catch { return; }
            if (targets.Count == 0) return;

            _askedSequence = sequence;
            var choice = await ask(ports);
            if (!CanPrompt(sequence)) return;
            if (choice == BusyPortChoice.DoNothing || choice == BusyPortChoice.Cancel) return;
            if (choice == BusyPortChoice.FindAnotherPort)
            {
                var port = await Task.Run(() => findPort(ports));
                if (!CanPrompt(sequence)) return;
                if (port is null) { notify("No other AIMonitor display was found."); return; }
                usePort(port);
                notify($"Display found on {port}. Port set to {port}.");
                return;
            }

            notify("Closing AIMonitor… You can also choose Exit in AIMonitor's tray menu.");
            if (await processes.RequestCloseAsync(targets, TimeSpan.FromSeconds(10), CancellationToken.None))
            {
                if (CanPrompt(sequence)) retryNow();
                return;
            }
            if (!CanPrompt(sequence)) return;
            var force = await askForce();
            if (!CanPrompt(sequence)) return;
            if (force && processes.ForceClose(targets) && CanPrompt(sequence)) retryNow();
            else if (CanPrompt(sequence)) notify("Could not close AIMonitor.");
        }
        finally { _dialogGate.Release(); }
    }

    private bool CanPrompt(long sequence) => sequence == _eventSequence && !feedConnected() && !feedSuspended();
}
