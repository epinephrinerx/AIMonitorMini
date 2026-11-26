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
    Action retryNow)
{
    private bool _asked;

    public async Task OnBusyPortsChangedAsync(IReadOnlyList<string> ports, bool feedConnected)
    {
        if (ports.Count == 0 || feedConnected) { _asked = false; return; }
        if (_asked) return;
        IReadOnlyList<LegacyMonitorProcess> targets;
        try { targets = processes.Find(); } catch { return; }
        if (targets.Count == 0) return;
        _asked = true;
        var choice = await ask(ports);
        if (choice == BusyPortChoice.DoNothing) return;
        if (choice == BusyPortChoice.FindAnotherPort)
        {
            var port = await Task.Run(() => findPort(ports));
            if (port is null) { notify("No other AIMonitor display was found."); return; }
            usePort(port);
            notify($"Display found on {port}. Port set to {port}.");
            return;
        }
        notify("Closing AIMonitor… You can also choose Exit in AIMonitor's tray menu.");
        if (await processes.RequestCloseAsync(targets, TimeSpan.FromSeconds(10), CancellationToken.None)) { retryNow(); return; }
        if (await askForce() && processes.ForceClose(targets)) retryNow();
        else notify("Could not close AIMonitor.");
    }
}
