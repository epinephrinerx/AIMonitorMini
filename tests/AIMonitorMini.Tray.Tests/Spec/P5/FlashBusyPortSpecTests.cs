using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using AIMonitorMini.Application.Display;
using AIMonitorMini.Application.Flashing;
using AIMonitorMini.Application.Settings;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Tray.Flash;
using AIMonitorMini.Tray.Presentation;

namespace AIMonitorMini.Tray.Tests.Spec.P5;

/// <summary>
/// SPEC_MINI 31.3 F10 + K44.14 + K45 (31.7) + K46: the busy-port check right before flashing, driven through
/// FlashViewModel with fakes only (no real port, no real process, no network). Each scenario runs for both
/// "Flash bundled" and "Download &amp; flash" (the check applies after the download too).
/// </summary>
public sealed class FlashBusyPortSpecTests : IDisposable
{
    private const string Bin = "https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/v0.3.0/aimonitor-cyd-v0.3.0.bin";
    private static readonly LegacyMonitorProcess Legacy = new(4321, new DateTime(2026, 11, 26, 8, 0, 0, DateTimeKind.Utc));

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aimm-p5-flash-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _requested = [];

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    // ---------- fakes ----------

    private sealed class ScanPort : ISerialDisplayPort
    {
        public Dictionary<string, Exception?> Behaviour { get; } = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<string> GetPortNames() => [.. Behaviour.Keys];

        public ISerialDisplayConnection Open(string portName)
        {
            if (Behaviour.TryGetValue(portName, out var ex) && ex is not null)
            {
                throw ex;
            }

            return new Conn(portName);
        }

        private sealed class Conn(string name) : ISerialDisplayConnection
        {
            public string PortName => name;
            public void WriteLine(string line) { }
            public string? ReadLine(TimeSpan timeout) => null;
            public void Dispose() { }
        }
    }

    private sealed class Finder(params BoardPort[] ports) : IBoardPortFinder
    {
        public IReadOnlyList<BoardPort> FindPorts() => ports;
    }

    private sealed class Procs : ILegacyMonitorProcesses
    {
        public List<LegacyMonitorProcess> Running { get; set; } = [Legacy];
        public bool CloseResult { get; set; } = true;
        public bool ForceResult { get; set; } = true;
        public List<(IReadOnlyList<LegacyMonitorProcess> Targets, TimeSpan Wait)> CloseCalls { get; } = [];
        public List<IReadOnlyList<LegacyMonitorProcess>> ForceCalls { get; } = [];

        public IReadOnlyList<LegacyMonitorProcess> Find() => [.. Running];

        public Task<bool> RequestCloseAsync(IReadOnlyList<LegacyMonitorProcess> targets, TimeSpan wait, CancellationToken cancellationToken)
        {
            CloseCalls.Add((targets, wait));
            return Task.FromResult(CloseResult);
        }

        public bool ForceClose(IReadOnlyList<LegacyMonitorProcess> targets)
        {
            ForceCalls.Add(targets);
            return ForceResult;
        }
    }

    private sealed class Feed : IDisplayFeedControl
    {
        public Task SuspendAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Resume() { }
    }

    private sealed class Runner : IEsptoolRunner
    {
        public List<string> Ports { get; } = [];

        public Task<EsptoolRunResult> RunAsync(string esptoolPath, string portName, string binPath, Action<int>? onProgress = null,
            Action<string>? onLogLine = null, CancellationToken cancellationToken = default)
        {
            Ports.Add(portName);
            return Task.FromResult(new EsptoolRunResult(1, "failed")); // outcome is irrelevant here: only "did it run" matters
        }
    }

    private sealed class Clock : IClock, IDelay
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);
        public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class Settings : ISettingsStore
    {
        public MiniSettings Load() => new() { RefreshIntervalSeconds = 300, DisplayPort = "COM3", LoginPromptShown = true };
        public bool Save(MiniSettings settings) => true;
    }

    private sealed class Http(Func<string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request.RequestUri!.ToString()));
    }

    // ---------- fixture ----------

    private readonly ScanPort _scan = new();
    private readonly Procs _procs = new();
    private readonly Runner _runner = new();
    private readonly List<IReadOnlyList<string>> _asked = [];
    private int _forceAsked;

    private async Task<FlashViewModel> CreateAsync(bool online, params BoardPort[] boards)
    {
        Directory.CreateDirectory(Path.Combine(_dir, "firmware"));
        File.WriteAllBytes(Path.Combine(_dir, "firmware", "aimonitor-cyd-v0.2.0.bin"), [1, 2, 3]);
        var esptoolDir = Path.Combine(_dir, "tools", "esptool");
        Directory.CreateDirectory(esptoolDir);
        File.WriteAllBytes(Path.Combine(esptoolDir, "esptool.exe"), [0]); // never executed: the runner is a fake; FirmwareFlasher only checks it exists
        var firmware = Encoding.ASCII.GetBytes("firmware-bytes");
        var digest = "sha256:" + Convert.ToHexString(SHA256.HashData(firmware)).ToLowerInvariant();
        var release = $$"""{"tag_name":"v0.3.0","assets":[{"name":"aimonitor-cyd-v0.3.0.bin","browser_download_url":"{{Bin}}","size":{{firmware.Length}},"digest":"{{digest}}"}]}""";
        var http = new HttpClient(new Http(uri =>
        {
            _requested.Add(uri);
            return uri == Bin
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(firmware) }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(release, Encoding.UTF8, "application/json") };
        }));
        var finder = new Finder(boards);
        var clock = new Clock();
        var deps = new FlashDependencies(
            finder,
            new FirmwareFlasher(new Feed(), _runner, new ScanPort(), clock, clock, new Settings()),
            new FirmwareCatalog(http),
            new FirmwareDownloader(http, Path.Combine(_dir, "cache")),
            new Settings(),
            _dir,
            "1.2.3",
            Scanner: new PortAvailabilityScanner(finder, _scan, () => null),
            LegacyMonitor: _procs);
        var vm = new FlashViewModel(deps);
        if (online)
        {
            await vm.CheckOnlineAsync();
        }

        return vm;
    }

    private void AssertFlashedOn(string port, FlashViewModel vm) =>
        Assert.True(_runner.Ports.SequenceEqual([port]), $"expected the runner to be called once on {port}; calls: [{string.Join(", ", _runner.Ports)}]; StatusMessage: '{vm.StatusMessage}'");

    private void AssertNotFlashed(FlashViewModel vm) =>
        Assert.True(_runner.Ports.Count == 0, $"expected no flash; runner calls: [{string.Join(", ", _runner.Ports)}]; StatusMessage: '{vm.StatusMessage}'");

    private static Task Run(FlashViewModel vm, bool online) => online ? vm.DownloadAndFlashOnlineAsync() : vm.FlashBundledAsync();

    private static readonly BoardPort Com3 = new("COM3", "USB Serial", true);
    private static readonly BoardPort Com5 = new("COM5", "USB Serial", true);

    private void Busy(string port) => _scan.Behaviour[port] = new UnauthorizedAccessException();

    private void Free(string port) => _scan.Behaviour[port] = null;

    // ---------- tests ----------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Busy_with_AIMonitor_asks_with_the_selected_port(bool online)
    {
        Busy("COM3");
        var vm = await CreateAsync(online, Com3);
        vm.AskBusyPort = ports => { _asked.Add(ports); return Task.FromResult(BusyPortChoice.DoNothing); };

        await Run(vm, online);

        Assert.Equal([["COM3"]], _asked.Select(a => a.ToList()).ToList());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Close_succeeds_then_flash_runs_on_the_same_port(bool online)
    {
        Busy("COM3");
        _procs.CloseResult = true;
        var vm = await CreateAsync(online, Com3);
        vm.AskBusyPort = _ => Task.FromResult(BusyPortChoice.CloseMonitor);
        vm.AskForceClose = () => { _forceAsked++; return Task.FromResult(true); };

        await Run(vm, online);

        var close = Assert.Single(_procs.CloseCalls);
        Assert.Equal(TimeSpan.FromSeconds(10), close.Wait);
        Assert.Equal([Legacy], close.Targets.ToList());
        Assert.Equal(0, _forceAsked);
        AssertFlashedOn("COM3", vm);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Close_fails_then_force_accepted_force_closes_the_same_targets_and_flashes(bool online)
    {
        Busy("COM3");
        _procs.CloseResult = false;
        _procs.ForceResult = true;
        var vm = await CreateAsync(online, Com3);
        vm.AskBusyPort = _ => Task.FromResult(BusyPortChoice.CloseMonitor);
        vm.AskForceClose = () => { _forceAsked++; return Task.FromResult(true); };

        await Run(vm, online);

        Assert.Equal(1, _forceAsked);
        Assert.Equal([Legacy], Assert.Single(_procs.ForceCalls).ToList());
        AssertFlashedOn("COM3", vm);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Force_declined_does_not_flash_and_says_Flash_cancelled(bool online)
    {
        Busy("COM3");
        _procs.CloseResult = false;
        var vm = await CreateAsync(online, Com3);
        vm.AskBusyPort = _ => Task.FromResult(BusyPortChoice.CloseMonitor);
        vm.AskForceClose = () => Task.FromResult(false);

        await Run(vm, online);

        Assert.Empty(_procs.ForceCalls);
        AssertNotFlashed(vm);
        Assert.Equal("Flash cancelled.", vm.StatusMessage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Force_failing_does_not_flash_and_says_Could_not_close(bool online)
    {
        Busy("COM3");
        _procs.CloseResult = false;
        _procs.ForceResult = false;
        var vm = await CreateAsync(online, Com3);
        vm.AskBusyPort = _ => Task.FromResult(BusyPortChoice.CloseMonitor);
        vm.AskForceClose = () => Task.FromResult(true);

        await Run(vm, online);

        Assert.Single(_procs.ForceCalls);
        AssertNotFlashed(vm);
        Assert.Equal("Could not close AIMonitor.", vm.StatusMessage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Null_AskForceClose_counts_as_declined(bool online)
    {
        Busy("COM3");
        _procs.CloseResult = false;
        var vm = await CreateAsync(online, Com3);
        vm.AskBusyPort = _ => Task.FromResult(BusyPortChoice.CloseMonitor);
        vm.AskForceClose = null;

        await Run(vm, online);

        Assert.Empty(_procs.ForceCalls);
        AssertNotFlashed(vm);
        Assert.Equal("Flash cancelled.", vm.StatusMessage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FindAnotherPort_selects_the_picked_board_and_does_not_flash(bool online)
    {
        Busy("COM3");
        Free("COM5");
        var vm = await CreateAsync(online, Com3, Com5);
        vm.SelectedPort = Com3;
        vm.AskBusyPort = _ => Task.FromResult(BusyPortChoice.FindAnotherPort);

        await Run(vm, online);

        Assert.Equal("COM5", vm.SelectedPort?.PortName);
        AssertNotFlashed(vm);
        Assert.Empty(_procs.CloseCalls);
        Assert.Equal("Selected COM5. Press Flash to continue.", vm.StatusMessage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FindAnotherPort_with_no_board_shows_the_no_board_message_and_does_not_flash(bool online)
    {
        Busy("COM3");
        var vm = await CreateAsync(online, Com3);
        vm.AskBusyPort = _ => Task.FromResult(BusyPortChoice.FindAnotherPort);

        await Run(vm, online);

        AssertNotFlashed(vm);
        Assert.Equal(BoardPortClassifier.NoBoardFoundMessage, vm.StatusMessage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DoNothing_does_not_flash_and_says_Flash_cancelled(bool online)
    {
        Busy("COM3");
        var vm = await CreateAsync(online, Com3);
        vm.AskBusyPort = _ => Task.FromResult(BusyPortChoice.DoNothing);

        await Run(vm, online);

        AssertNotFlashed(vm);
        Assert.Empty(_procs.CloseCalls);
        Assert.Equal("Flash cancelled.", vm.StatusMessage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Null_AskBusyPort_counts_as_DoNothing(bool online)
    {
        Busy("COM3");
        var vm = await CreateAsync(online, Com3);
        vm.AskBusyPort = null;

        await Run(vm, online);

        AssertNotFlashed(vm);
        Assert.Empty(_procs.CloseCalls);
        Assert.Equal("Flash cancelled.", vm.StatusMessage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Busy_without_AIMonitor_flashes_as_before_without_asking(bool online)
    {
        Busy("COM3");
        _procs.Running = [];
        var vm = await CreateAsync(online, Com3);
        vm.AskBusyPort = ports => { _asked.Add(ports); return Task.FromResult(BusyPortChoice.DoNothing); };

        await Run(vm, online);

        Assert.Empty(_asked);
        AssertFlashedOn("COM3", vm);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Free_port_flashes_without_asking(bool online)
    {
        Free("COM3");
        var vm = await CreateAsync(online, Com3);
        vm.AskBusyPort = ports => { _asked.Add(ports); return Task.FromResult(BusyPortChoice.DoNothing); };

        await Run(vm, online);

        Assert.Empty(_asked);
        AssertFlashedOn("COM3", vm);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Unavailable_port_does_not_ask_to_close_AIMonitor(bool online) // K44.5
    {
        _scan.Behaviour["COM3"] = new IOException("gone");
        var vm = await CreateAsync(online, Com3);
        vm.AskBusyPort = ports => { _asked.Add(ports); return Task.FromResult(BusyPortChoice.DoNothing); };

        await Run(vm, online);

        Assert.Empty(_asked);
    }

    [Fact]
    public async Task For_Download_and_flash_the_check_happens_after_the_download() // K44.14
    {
        Busy("COM3");
        var vm = await CreateAsync(online: true, Com3);
        var downloadedBeforeAsk = false;
        vm.AskBusyPort = _ =>
        {
            downloadedBeforeAsk = _requested.Contains(Bin);
            return Task.FromResult(BusyPortChoice.DoNothing);
        };

        await vm.DownloadAndFlashOnlineAsync();

        Assert.True(downloadedBeforeAsk);
    }

    [Fact]
    public async Task Port_is_the_one_captured_at_confirm_even_if_the_selection_changes_during_the_dialog() // K44.14
    {
        Busy("COM3");
        Free("COM5");
        _procs.CloseResult = true;
        var vm = await CreateAsync(online: false, Com3, Com5);
        vm.SelectedPort = Com3;
        vm.AskBusyPort = _ =>
        {
            vm.SelectedPort = Com5;
            return Task.FromResult(BusyPortChoice.CloseMonitor);
        };

        await vm.FlashBundledAsync();

        AssertFlashedOn("COM3", vm);
    }
}
