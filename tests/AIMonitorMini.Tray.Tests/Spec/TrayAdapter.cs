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

        public Task DelayAsync(TimeSpan delay, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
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

        public Task<IReadOnlyList<LoginStatus>> GetStatusesAsync(IReadOnlyDictionary<string, ProviderSnapshot>? latest, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(Statuses);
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

    public sealed record Row(string ProviderId, LoginState State, string Detail, bool CanLogIn)
    {
        public string StatusText { get { Xunit.Assert.Fail("SPEC K29/T6: LoginWindowViewModel must expose the status text; it exposes only Statuses (texts are built in WPF LoginWindow.cs)"); return ""; } }

        public string Hint { get { Xunit.Assert.Fail("SPEC K29/T6: LoginWindowViewModel must expose the fixed hint text; it is built in WPF LoginWindow.cs"); return ""; } }
    }

    /// <summary>Wraps LoginWindowViewModel; ASSUMED members are confined to this class.</summary>
    public sealed class LoginHarness
    {
        public FakeClock Clock { get; } = new();
        public FakeDelay Delay { get; }
        public FakeStatusProvider Provider { get; } = new();
        public FakeLauncher Launcher { get; } = new();
        public List<string> Refreshed { get; } = [];
        public LoginWindowViewModel Vm { get; }

        public LoginHarness()
        {
            Delay = new FakeDelay(Clock);
            // ASSUMED ctor order: (ILoginStatusProvider, ILoginLauncher, IClock, IDelay, Func<string, Task> refreshProvider)
            Vm = new LoginWindowViewModel(Provider, Launcher, Clock, Delay, id => { Refreshed.Add(id); return Task.CompletedTask; });
        }

        // ASSUMED: Task RefreshAsync() — used for open, Activated and the Refresh button (T6 "re-check" triggers).
        public Task RefreshAsync() => Vm.RefreshAsync();

        // ASSUMED: Task LogInAsync(string providerId) — the row's Log in button.
        public async Task LogInAsync(string providerId)
        {
            await Vm.LogInAsync(providerId);
            await Settle();
        }

        // The VM exposes Statuses (LoginStatus); CanLogIn is derived from LoginCommand. StatusText/Hint are NOT
        // exposed by WO2's VM (they live in the WPF LoginWindow.cs) -> reading them fails the test (K29/T6 defect).
        public Row RowOf(string providerId)
        {
            var r = Vm.Statuses.Single(x => x.ProviderId == providerId);
            return new Row(r.ProviderId, r.State, r.Detail, r.LoginCommand is not null);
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
