using AIMonitorMini.Application.Display;
using AIMonitorMini.Application.Login;
using AIMonitorMini.Application.Settings;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;
using AIMonitorMini.Tray.Presentation;

namespace AIMonitorMini.Tray.Tests.Spec;

/// <summary>
/// THE ONLY FILE that touches API names/signatures NOT fixed by SPEC K29 (§17). Every member marked ASSUMED must be
/// aligned with the real code after merge; the tests themselves only use this adapter (plus K29-fixed names).
/// </summary>
internal static class TrayAdapter
{
    public static readonly DateTimeOffset Now = new(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);

    // ---- TrayMenuModel (K29 fixes Build's parameters; the return shape is ASSUMED to be IReadOnlyList<string>) ----
    public static IReadOnlyList<string> Menu(IReadOnlyList<DisplayReading> readings, DisplayFeedState state = DisplayFeedState.Searching,
        string? port = null, bool suspended = false, DateTimeOffset? now = null)
        => TrayMenuModel.Build(readings, state, port, suspended, now ?? Now).ToList();

    // ---- TooltipText (K29 fixes Build(state, port, suspended) -> string) ----
    public static string Tooltip(DisplayFeedState state, string? port = null, bool suspended = false)
        => TooltipText.Build(state, port, suspended);

    // ---- RefreshIntervalMenu ----
    // ASSUMED: RefreshIntervalMenu.Build(int currentSeconds) -> IReadOnlyList<RefreshIntervalMenu.Item>,
    //          Item has int Seconds, string Text, bool IsChecked.
    public sealed record MenuItem(int Seconds, string Text, bool IsChecked);

    public static IReadOnlyList<MenuItem> IntervalMenu(int currentSeconds)
        => RefreshIntervalMenu.Build(currentSeconds).Select(i => new MenuItem(i.Seconds, i.Label, i.IsChecked)).ToList();

    // ---- StartupArgs.Parse(string[]) -> { OpenFlash } is fixed by K29 ----
    public static bool OpenFlash(params string[] args) => StartupArgs.Parse(args).OpenFlash;

    // ---- FirstRunLoginPrompt.ShouldOpen(MiniSettings, IReadOnlyList<LoginStatus>) is fixed by K29 ----

    // ---- Fakes ----
    public sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = Now;
    }

    // ASSUMED: interface AIMonitorMini.Application.Time.IDelay { Task DelayAsync(TimeSpan delay, CancellationToken ct); }
    public sealed class FakeDelay(FakeClock clock) : IDelay
    {
        public List<TimeSpan> Requested { get; } = [];

        /// <summary>Invoked with the 1-based index of the delay that is about to complete.</summary>
        public Action<int>? OnDelay { get; set; }

        /// <summary>When set, the next delays block on this gate (until completed) instead of completing instantly.</summary>
        public TaskCompletionSource? Hold { get; set; }

        public Task DelayAsync(TimeSpan delay, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (Hold is { } gate)
            {
                Requested.Add(delay);
                return gate.Task.WaitAsync(ct);
            }

            if (Requested.Count > 5000)
            {
                throw new InvalidOperationException("Polling never stopped (test guard).");
            }

            Requested.Add(delay);
            clock.UtcNow += delay;          // virtual time: a delay completes instantly and advances the clock
            OnDelay?.Invoke(Requested.Count);
            return Task.CompletedTask;
        }
    }

    public sealed class FakeStatusProvider : ILoginStatusProvider
    {
        public IReadOnlyList<LoginStatus> Statuses { get; set; } = [];

        public int Calls { get; private set; }

        /// <summary>The `latest` argument of every GetStatusesAsync call, in order.</summary>
        public List<IReadOnlyDictionary<string, ProviderSnapshot>?> LatestArgs { get; } = [];

        /// <summary>When set, computes statuses from the snapshots passed in (e.g. AGY via snapshot).</summary>
        public Func<IReadOnlyDictionary<string, ProviderSnapshot>?, IReadOnlyList<LoginStatus>>? FromLatest { get; set; }

        /// <summary>When set, the call that sees it blocks until the gate completes (its result is taken at call time).</summary>
        public TaskCompletionSource? Gate { get; set; }

        public async Task<IReadOnlyList<LoginStatus>> GetStatusesAsync(IReadOnlyDictionary<string, ProviderSnapshot>? latest, CancellationToken ct)
        {
            Calls++;
            LatestArgs.Add(latest);
            var result = FromLatest is null ? Statuses : FromLatest(latest);
            if (Gate is { } gate)
            {
                await gate.Task;
            }

            return result;
        }
    }

    public sealed class FakeLauncher : ILoginLauncher
    {
        public bool Result { get; set; } = true;

        public List<LoginCommand> Launched { get; } = [];

        public bool TryLaunch(LoginCommand command)
        {
            Launched.Add(command);
            return Result;
        }
    }

    public sealed record Row(string ProviderId, string StatusText, string Detail, string Hint, bool CanLogIn);

    /// <summary>Wraps LoginWindowViewModel; ASSUMED members are confined to this class.</summary>
    public sealed class LoginHarness
    {
        public FakeClock Clock { get; } = new();
        public FakeDelay Delay { get; }
        public FakeStatusProvider Provider { get; } = new();
        public FakeLauncher Launcher { get; } = new();
        public List<string> Refreshed { get; } = [];
        public LoginWindowViewModel Vm { get; }

        /// <summary>The snapshot dictionary the VM is given through its snapshot Func (K33.3).</summary>
        public Dictionary<string, ProviderSnapshot> Snapshots { get; } = [];

        public LoginHarness()
        {
            Delay = new FakeDelay(Clock);
            // ASSUMED ctor order (K33.3): (ILoginStatusProvider, ILoginLauncher, IClock, IDelay,
            //   Func<IReadOnlyDictionary<string, ProviderSnapshot>> latestSnapshots, Func<string, Task> refreshProvider)
            Vm = new LoginWindowViewModel(Provider, Launcher, Clock, Delay, () => Snapshots, id => { Refreshed.Add(id); return Task.CompletedTask; });
        }

        // ASSUMED: Task RefreshAsync() — used for open, Activated and the Refresh button (T6 "re-check" triggers).
        public Task RefreshAsync() => Vm.RefreshAsync();

        // ASSUMED: Task LogInAsync(string providerId) — the row's Log in button.
        public async Task LogInAsync(string providerId)
        {
            await Vm.LogInAsync(providerId);
            await Settle();
        }

        // ASSUMED (K33.2): Vm.Statuses : IReadOnlyList<row> with ProviderId, StatusText, Detail, Hint, CanLogIn.
        public Row RowOf(string providerId)
        {
            var r = Vm.Statuses.Single(x => x.ProviderId == providerId);
            return new Row(r.ProviderId, r.StatusText, r.Detail, r.Hint, r.CanLogIn);
        }

        /// <summary>Property names raised by the row of <paramref name="providerId"/> (null/empty = all changed).</summary>
        public List<string?> Watch(string providerId)
        {
            var names = new List<string?>();
            Vm.Statuses.Single(x => x.ProviderId == providerId).PropertyChanged += (_, e) => names.Add(e.PropertyName);
            return names;
        }

        /// <summary>Lets a fire-and-forget poll loop drain (all fakes complete synchronously) and stop.</summary>
        public async Task Settle()
        {
            int last;
            do
            {
                last = Provider.Calls + Delay.Requested.Count;
                await Task.Delay(50);
            }
            while (last != Provider.Calls + Delay.Requested.Count);
        }
    }

    public static LoginStatus Status(string id, LoginState state, string detail = "d", LoginCommand? cmd = null)
        => new(id, state, detail, cmd);

    public static DisplayWindow Win(string title, string subtitle = "", double? pct = 10, DateTimeOffset? resetsAt = null,
        Severity sev = Severity.Normal)
        => new(title, subtitle, pct, sev, resetsAt, null, false);

    public static DisplayReading Reading(string id, string name, string status, IReadOnlyList<DisplayWindow>? windows = null, bool stale = false)
        => new(id, name, status, "", windows ?? [], stale);
}
