using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using AIMonitorMini.Application.Login;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;

namespace AIMonitorMini.Tray.Presentation;

public sealed class LoginStatusRowViewModel : INotifyPropertyChanged
{
    private LoginStatus _status;
    private bool _canLogIn;
    private string? _actionError;
    private string? _actionDetail;

    internal LoginStatusRowViewModel(LoginStatus status, bool canLogIn)
    {
        _status = status;
        _canLogIn = canLogIn;
    }

    public string ProviderId => _status.ProviderId;
    public LoginState State => _status.State;
    public string StatusText => ActionError ?? (State switch
    {
        LoginState.SignedIn => "Signed in",
        LoginState.NotSignedIn => "Not signed in",
        LoginState.Expired => "Expired",
        LoginState.ToolMissing => "Not installed",
        LoginState.Unknown => "Couldn't check",
        _ => "Checking..."
    });
    public string Hint => State == LoginState.ToolMissing
        ? $"Install {ProviderId switch { "claude" => "Claude Code", "openai" => "Codex", _ => "AGY" }} and make sure it is on PATH."
        : ProviderId switch
        {
            "claude" => "Signs in through Claude Code. AIMonitor Mini only reads that login.",
            "openai" => "Signs in with your ChatGPT account through Codex. AIMonitor Mini only reads that login.",
            _ => "Opens AGY; sign in when it asks. AIMonitor Mini only reads that login."
        };
    public string Detail => _actionDetail ?? _status.Detail;
    public string? ActionError { get => _actionError; internal set { if (_actionError != value) { _actionError = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusText)); } } }
    public LoginCommand? LoginCommand => _status.LoginCommand;
    public bool CanLogIn { get => _canLogIn; internal set { if (_canLogIn != value) { _canLogIn = value; OnPropertyChanged(); } } }

    internal void SetLaunchFailure()
    {
        const string message = "Could not open a terminal.";
        if (_actionDetail != message)
        {
            _actionDetail = message;
            OnPropertyChanged(nameof(Detail));
        }
    }

    internal void ClearLaunchFailure()
    {
        if (_actionDetail is not null)
        {
            _actionDetail = null;
            OnPropertyChanged(nameof(Detail));
        }
    }

    internal void Update(LoginStatus status)
    {
        _status = status;
        ClearLaunchFailure();
        ActionError = null;
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(Hint));
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(LoginCommand));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}

public sealed class LoginWindowViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly ILoginStatusProvider _provider;
    private readonly ILoginLauncher _launcher;
    private readonly IClock _clock;
    private readonly IDelay _delay;
    private readonly Func<IReadOnlyDictionary<string, ProviderSnapshot>> _latestSnapshots;
    private readonly Func<string, Task> _refreshProvider;
    private readonly Dictionary<string, DateTimeOffset> _pollUntil = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _polling = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _awaitingSignIn = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _stop = new();
    private bool _refreshing;
    private bool _refreshQueued;
    private bool _disposed;

    public LoginWindowViewModel(ILoginStatusProvider provider, ILoginLauncher launcher, IClock clock, IDelay delay,
        Func<IReadOnlyDictionary<string, ProviderSnapshot>> latestSnapshots, Func<string, Task> refreshProvider)
    {
        _provider = provider;
        _launcher = launcher;
        _clock = clock;
        _delay = delay;
        _latestSnapshots = latestSnapshots;
        _refreshProvider = refreshProvider;
    }

    public ObservableCollection<LoginStatusRowViewModel> Statuses { get; } = [];
    public event PropertyChangedEventHandler? PropertyChanged;

    public async Task RefreshAsync()
    {
        if (_disposed) return;
        if (_refreshing) { _refreshQueued = true; return; }
        _refreshing = true;
        try
        {
            do
            {
                _refreshQueued = false;
                IReadOnlyList<LoginStatus> statuses;
                try { statuses = await _provider.GetStatusesAsync(_latestSnapshots(), _stop.Token); }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
                catch
                {
                    statuses = [new("claude", LoginState.Unknown, "", null), new("openai", LoginState.Unknown, "", null), new("agy", LoginState.Unknown, "", null)];
                }
                PublishStatuses(statuses);
            } while (_refreshQueued && !_stop.IsCancellationRequested);
        }
        finally { _refreshing = false; }
    }

    public Task LogInAsync(string providerId)
    {
        if (_disposed) return Task.CompletedTask;
        var row = Statuses.FirstOrDefault(x => string.Equals(x.ProviderId, providerId, StringComparison.OrdinalIgnoreCase));
        row?.ClearLaunchFailure();
        var command = row?.LoginCommand;
        if (command is null) return Task.CompletedTask;
        if (!_launcher.TryLaunch(command))
        {
            row!.SetLaunchFailure();
            return Task.CompletedTask;
        }
        if (row!.State != LoginState.SignedIn)
        {
            _awaitingSignIn.Add(providerId);
            _pollUntil[providerId] = _clock.UtcNow.AddMinutes(10);
        }
        row!.ActionError = null;
        row.CanLogIn = true;
        if (_awaitingSignIn.Contains(providerId) && _polling.Add(providerId)) _ = PollAsync(providerId);
        return Task.CompletedTask;
    }

    private async Task PollAsync(string id)
    {
        try
        {
            while (!_stop.IsCancellationRequested && _awaitingSignIn.Contains(id) && _pollUntil.TryGetValue(id, out var until) && _clock.UtcNow < until)
            {
                await _delay.DelayAsync(TimeSpan.FromSeconds(5), _stop.Token);
                await RefreshAsync();
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch { }
        finally
        {
            _pollUntil.Remove(id);
            _polling.Remove(id);
            var row = Statuses.FirstOrDefault(x => string.Equals(x.ProviderId, id, StringComparison.OrdinalIgnoreCase));
            if (row is not null) row.CanLogIn = true;
        }
    }

    private void PublishStatuses(IReadOnlyList<LoginStatus> statuses)
    {
        var existing = Statuses.ToDictionary(x => x.ProviderId, StringComparer.OrdinalIgnoreCase);
        var updated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var status in statuses)
        {
            updated.Add(status.ProviderId);
            if (existing.TryGetValue(status.ProviderId, out var row))
            {
                row.Update(status);
                row.CanLogIn = status.LoginCommand is not null;
            }
            else
                Statuses.Add(new(status, status.LoginCommand is not null));
            if (status.State == LoginState.SignedIn && _awaitingSignIn.Remove(status.ProviderId))
            {
                _pollUntil.Remove(status.ProviderId);
                _ = RefreshAfterSignInAsync(status.ProviderId);
            }
        }
        for (var index = Statuses.Count - 1; index >= 0; index--)
            if (!updated.Contains(Statuses[index].ProviderId)) Statuses.RemoveAt(index);
        PropertyChanged?.Invoke(this, new(nameof(Statuses)));
    }

    private async Task RefreshAfterSignInAsync(string providerId)
    {
        try { await _refreshProvider(providerId); }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stop.Cancel();
        _stop.Dispose();
    }
}
