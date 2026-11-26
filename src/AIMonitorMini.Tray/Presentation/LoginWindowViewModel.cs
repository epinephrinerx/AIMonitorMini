using System.ComponentModel;
using System.Runtime.CompilerServices;
using AIMonitorMini.Application.Login;
using AIMonitorMini.Application.Time;

namespace AIMonitorMini.Tray.Presentation;

public interface IDelay { Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken); }

public sealed class SystemDelay : IDelay
{
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.Delay(delay, cancellationToken);
}

public sealed class LoginWindowViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly ILoginStatusProvider _provider;
    private readonly ILoginLauncher _launcher;
    private readonly IClock _clock;
    private readonly IDelay _delay;
    private readonly Func<string, Task> _refreshProvider;
    private readonly Dictionary<string, DateTimeOffset> _pollUntil = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource _stop = new();
    private IReadOnlyList<LoginStatus> _statuses = [];

    public LoginWindowViewModel(ILoginStatusProvider provider, ILoginLauncher launcher, IClock clock, IDelay delay, Func<string, Task> refreshProvider)
    { _provider = provider; _launcher = launcher; _clock = clock; _delay = delay; _refreshProvider = refreshProvider; }

    public IReadOnlyList<LoginStatus> Statuses { get => _statuses; private set { _statuses = value; Changed(); } }
    public event PropertyChangedEventHandler? PropertyChanged;
    public async Task RefreshAsync(IReadOnlyDictionary<string, AIMonitorMini.Domain.ProviderSnapshot>? latest = null)
    {
        try { Statuses = await _provider.GetStatusesAsync(latest, _stop.Token); }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch { Statuses = [new("claude", LoginState.Unknown, "Couldn't check", null), new("openai", LoginState.Unknown, "Couldn't check", null), new("agy", LoginState.Unknown, "Couldn't check", null)]; }
    }
    public async Task LogInAsync(string providerId)
    {
        var row = Statuses.FirstOrDefault(x => x.ProviderId == providerId);
        if (row?.LoginCommand is null || _pollUntil.ContainsKey(providerId)) return;
        if (!_launcher.TryLaunch(row.LoginCommand)) { Replace(row with { Detail = "Could not open a terminal." }); return; }
        _pollUntil[providerId] = _clock.UtcNow.AddMinutes(10);
        _ = PollAsync(providerId);
    }
    private async Task PollAsync(string id)
    {
        try
        {
            while (!_stop.IsCancellationRequested && _pollUntil.TryGetValue(id, out var until) && _clock.UtcNow < until)
            {
                await _delay.DelayAsync(TimeSpan.FromSeconds(5), _stop.Token);
                await RefreshAsync();
                var row = Statuses.FirstOrDefault(x => x.ProviderId == id);
                if (row?.State == LoginState.SignedIn) { _pollUntil.Remove(id); await _refreshProvider(id); return; }
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        _pollUntil.Remove(id);
    }
    private void Replace(LoginStatus value) => Statuses = Statuses.Select(x => x.ProviderId == value.ProviderId ? value : x).ToArray();
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    public void Dispose() { _stop.Cancel(); _stop.Dispose(); }
}
