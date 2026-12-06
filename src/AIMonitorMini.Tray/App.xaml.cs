using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using System.Windows.Forms;
using AIMonitorMini.Application.Display;
using AIMonitorMini.Application.Flashing;
using AIMonitorMini.Application.Login;
using AIMonitorMini.Application.Providers;
using AIMonitorMini.Application.Settings;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Application.Windows;
using AIMonitorMini.Infrastructure.Display;
using AIMonitorMini.Infrastructure.Flashing;
using AIMonitorMini.Infrastructure.Login;
using AIMonitorMini.Infrastructure.Providers.Agy;
using AIMonitorMini.Infrastructure.Providers.Claude;
using AIMonitorMini.Infrastructure.Providers.OpenAi;
using AIMonitorMini.Infrastructure.Settings;
using AIMonitorMini.Infrastructure.Time;
using AIMonitorMini.Infrastructure.Windows;
using AIMonitorMini.Infrastructure.Logging;
using AIMonitorMini.Tray.Flash;
using AIMonitorMini.Tray.Presentation;
using Drawing = System.Drawing;

namespace AIMonitorMini.Tray;

public partial class App : System.Windows.Application
{
    private const string FlashEventName = @"Local\AIMonitorMini.OpenFlash";
    private readonly CancellationTokenSource _stop = new();
    private NotifyIcon? _icon;
    private DisplayFeed? _feed;
    private FileLog? _log;
    private ISingleInstanceCoordinator? _instance;
    private HttpClient? _http;
    private RefreshAllUseCase? _refresh;
    private LoginStatusProvider? _loginProvider;
    private ILoginLauncher? _loginLauncher;
    private ReadingsBuilder _builder = new();
    private MiniSettings _settings = new();
    private readonly ISettingsStore _store = new JsonSettingsStore();
    private IReadOnlyDictionary<string, AIMonitorMini.Domain.ProviderSnapshot> _snapshots = new Dictionary<string, AIMonitorMini.Domain.ProviderSnapshot>();
    private IReadOnlyList<DisplayReading> _readings = [];
    private System.Threading.Timer? _timer;
    private System.Threading.Timer? _tooltipTimer;
    private bool _refreshing;
    private Func<Task>? _queuedRefresh;
    private bool _queuedRefreshIsFull;
    private bool _trayStarted;
    private bool _flashOpen;
    private LoginWindow? _loginWindow;
    private EspDisplayWindow? _espWindow;
    private readonly Dictionary<string, TextWindow> _textWindows = new();
    private EventWaitHandle? _flashSignal;
    private IFlashWindowOpener? _flash;
    private BusyPortPrompter? _busyPortPrompter;
    private DisplayPortScanner? _portScanner;
    private string? _foundDisplayPort;
    private bool _scanningPorts;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) => { _log?.Error("Unhandled UI exception", args.Exception); args.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => _log?.Error("Unhandled process exception", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) => { _log?.Error("Unobserved task exception", args.Exception); args.SetObserved(); };
        var args = StartupArgs.Parse(e.Args);
        _log = new FileLog(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AIMonitorMini", "logs", "mini.log"));
        try
        {
            _instance = new NamedMutexSingleInstance();
            _instance.Activated += received => _ = Dispatcher.BeginInvoke(() => { if (StartupArgs.Parse(received).OpenFlash) OpenFlash(); });
            if (!await _instance.TryAcquireAsync())
            {
                if (args.OpenFlash)
                {
                    var until = DateTime.UtcNow.AddSeconds(5);
                    while (DateTime.UtcNow < until)
                    {
                        try { using var signal = EventWaitHandle.OpenExisting(FlashEventName); signal.Set(); break; }
                        catch (WaitHandleCannotBeOpenedException) { await Task.Delay(500); }
                        catch (UnauthorizedAccessException) { break; }
                    }
                }
                Shutdown(); return;
            }
            _flashSignal = new EventWaitHandle(false, EventResetMode.AutoReset, FlashEventName);
            _settings = _store.Load().Normalize();
            var clock = SystemClock.Instance;
            _feed = new DisplayFeed(new DisplayConnectionPort(), clock);
            var legacy = new LegacyMonitorProcesses();
            // R-MINI-010: the feed stays off until the startup port scan has had the ports to itself.
            _feed.Configure(false, _settings.FeedPort()); _feed.Start();
            _portScanner = new DisplayPortScanner(new SerialPortDisplayPort());
            var freePortSearch = new FreePortSearch(new SerialPortDisplayPort());
            _busyPortPrompter = new BusyPortPrompter(legacy, AskBusyPortsAsync, AskForceCloseAsync,
                message => { if (_icon is not null) _icon.BalloonTipText = message; if (_icon is not null) { _icon.BalloonTipTitle = "AIMonitor Mini"; _icon.ShowBalloonTip(5000); } },
                exclude => { var excluded = exclude.Concat(_feed?.ConnectedPort is { } connected ? [connected] : []).ToArray(); return freePortSearch.FindDisplay(excluded); },
                port => { Save(_settings with { DisplayPort = port, DisplayConnection = MiniSettings.DisplayConnectionCom }); _feed?.Configure(true, _settings.FeedPort()); },
                () => _feed?.RetryNow(),
                () => _feed?.State == DisplayFeedState.Connected,
                () => _flash?.IsSuspended == true);
            _feed.BusyPortsChanged += (_, args) => _ = Dispatcher.BeginInvoke(async () => await _busyPortPrompter.OnBusyPortsChangedAsync(args.Ports, _feed?.State == DisplayFeedState.Connected));
            _feed.ConnectAttemptCompleted += (_, _) => _ = Dispatcher.BeginInvoke(async () => await _busyPortPrompter.OnBusyPortsChangedAsync(_feed.BusyPorts, _feed.State == DisplayFeedState.Connected));
            _http = new HttpClient();
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var claude = new ClaudeLiveQuotaClient(_http, null, profile, clock);
            var codex = new OpenAiLiveQuotaClient(clock);
            var agy = new AgyQuotaClient(new AgyUsageRunner(), clock);
            _refresh = new RefreshAllUseCase([
                new ProviderRegistration("claude", "Claude", claude),
                new ProviderRegistration("openai", "Codex", codex),
                new ProviderRegistration("agy", "Antigravity", agy)], clock);
            _loginProvider = new LoginStatusProvider(profile, clock);
            _loginLauncher = new ConsoleLoginLauncher();
            var delay = new SystemDelay();
            var appVersion = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
            _flash = new FlashWindowOpener(new FlashDependencies(
                new WmiBoardPortFinder(),
                new FirmwareFlasher(_feed, new EsptoolProcessRunner(), new SerialPortDisplayPort(), clock, delay, _store),
                new FirmwareCatalog(_http),
                new FirmwareDownloader(_http, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AIMonitorMini", "firmware")),
                _store,
                AppContext.BaseDirectory,
                appVersion,
                new PortAvailabilityScanner(new WmiBoardPortFinder(), new SerialPortDisplayPort(), () => _feed?.ActivePort),
                legacy,
                AskBusyPortsAsync,
                AskForceCloseAsync,
                ChoosePortAsync));
            CreateTray();
            _trayStarted = true;
            _ = StartupPortScanAsync();
            _timer = new System.Threading.Timer(_ => _ = Dispatcher.BeginInvoke(async () => await RefreshAsync()), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _tooltipTimer = new System.Threading.Timer(_ => _ = Dispatcher.BeginInvoke(UpdateTooltip), null, TimeSpan.Zero, TimeSpan.FromSeconds(2));
            _ = Task.Run(() => { while (!_stop.IsCancellationRequested) { if (_flashSignal!.WaitOne(500)) _ = Dispatcher.BeginInvoke(OpenFlash); } });
            if (args.OpenFlash) OpenFlash();
            await RefreshAsync();
            _timer.Change(TimeSpan.FromSeconds(_settings.RefreshIntervalSeconds), TimeSpan.FromSeconds(_settings.RefreshIntervalSeconds));
            var statuses = await _loginProvider.GetStatusesAsync(_snapshots, _stop.Token);
            if (FirstRunLoginPrompt.ShouldOpen(_settings, statuses)) OpenLogin();
            if (!_settings.LoginPromptShown) Save(_settings with { LoginPromptShown = true });
        }
        catch (Exception ex) { _log?.Error(_trayStarted ? "Post-start initialization failed" : "Startup failed", ex); if (!_trayStarted) Shutdown(); }
    }

    private void CreateTray()
    {
        _icon = new NotifyIcon { Icon = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? Drawing.SystemIcons.Application, Visible = true, Text = TooltipText.Build(_feed?.State ?? DisplayFeedState.Off, ShownPort(), _feed?.IsSuspended ?? false) };
        var menu = BuildMenu();
        menu.Opening += (_, _) => RebuildMenu(menu);
        _icon.ContextMenuStrip = menu;
        _icon.DoubleClick += (_, _) => OpenLogin();
    }
    private void RebuildMenu(ContextMenuStrip previous)
    {
        if (_icon is null) return;
        var replacement = BuildMenu();
        foreach (ToolStripItem item in previous.Items.Cast<ToolStripItem>().ToArray()) item.Dispose();
        while (replacement.Items.Count > 0)
        {
            var item = replacement.Items[0];
            replacement.Items.RemoveAt(0);
            previous.Items.Add(item);
        }
        replacement.Dispose();
    }
    private void UpdateTooltip()
    {
        if (_icon is null) return;
        var text = TooltipText.Build(_feed?.State ?? DisplayFeedState.Off, ShownPort(), _feed?.IsSuspended ?? false);
        if (_icon.Text != text) _icon.Text = text;
    }
    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        foreach (var reading in _readings)
        {
            var heading = new ToolStripMenuItem(reading.ProviderName) { Enabled = false }; menu.Items.Add(heading);
            var lines = TrayMenuModel.Build([reading], _feed?.State ?? DisplayFeedState.Off, ShownPort(), _feed?.IsSuspended ?? false, SystemClock.Instance.UtcNow).Skip(1);
            foreach (var line in lines.Take(Math.Max(1, reading.Windows.Count))) menu.Items.Add(new ToolStripMenuItem(line) { Enabled = false });
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem(TrayMenuModel.Build([], _feed?.State ?? DisplayFeedState.Off, ShownPort(), _feed?.IsSuspended ?? false, SystemClock.Instance.UtcNow).Single()) { Enabled = false });
        var ports = new ToolStripMenuItem("Display port");
        var com = !_settings.UsesBridge();
        var auto = new ToolStripMenuItem("Auto") { Checked = com && _settings.DisplayPort == "auto" }; auto.Click += (_, _) => SetPort("auto"); ports.DropDownItems.Add(auto);
        var displayPort = _feed?.ConnectedPort ?? _foundDisplayPort;
        try { foreach (var port in System.IO.Ports.SerialPort.GetPortNames().OrderBy(x => x)) { var item = new ToolStripMenuItem(DisplayPortScanner.PortLabel(port, displayPort)) { Checked = com && _settings.DisplayPort == port }; item.Click += (_, _) => SetPort(port); ports.DropDownItems.Add(item); } } catch { }
        ports.DropDownItems.Add(new ToolStripSeparator());
        var rescan = new ToolStripMenuItem(_scanningPorts ? "Scanning ports..." : "Refresh port list") { Enabled = !_scanningPorts }; rescan.Click += async (_, _) => await RefreshPortListAsync(); ports.DropDownItems.Add(rescan);
        ports.DropDownItems.Add(new ToolStripSeparator());
        var bridge = new ToolStripMenuItem("CenterMonitor Bridge (TCP)") { Checked = !com }; bridge.Click += (_, _) => SetBridge(_settings.BridgePort); ports.DropDownItems.Add(bridge);
        ports.DropDownItems.Add($"Bridge port ({_settings.BridgePort})...", null, (_, _) => OpenBridgePort());
        menu.Items.Add(ports);
        var interval = new ToolStripMenuItem("Refresh every"); foreach (var option in RefreshIntervalMenu.Build(_settings.RefreshIntervalSeconds)) { var item = new ToolStripMenuItem(option.Label) { Checked = option.IsChecked }; item.Click += (_, _) => { Save(_settings with { RefreshIntervalSeconds = option.Seconds }); _timer?.Change(TimeSpan.Zero, TimeSpan.FromSeconds(option.Seconds)); }; interval.DropDownItems.Add(item); }
        menu.Items.Add(interval);
        menu.Items.Add("Refresh now", null, async (_, _) => await RefreshAsync()); menu.Items.Add("Login...", null, (_, _) => OpenLogin()); menu.Items.Add("Flash ESP32 board...", null, (_, _) => OpenFlash()); menu.Items.Add("ESP32 display...", null, (_, _) => OpenEspDisplay());
        var startup = new WindowsStartupRegistrar(); var start = new ToolStripMenuItem("Start with Windows") { Checked = startup.GetRegistrationState() ?? _settings.StartWithWindows, CheckOnClick = true };
        start.Click += (_, _) => { try { if (start.Checked) startup.Register(Environment.ProcessPath!, "--tray"); else startup.Unregister(); Save(_settings with { StartWithWindows = start.Checked }); } catch (Exception ex) { _log?.Error("Could not update startup registration", ex); } }; menu.Items.Add(start);
        var about = new ToolStripMenuItem("About");
        about.DropDownItems.Add("Version...", null, (_, _) => OpenText("Version", () => AboutText.Version(AboutText.AppVersion(Assembly.GetEntryAssembly() ?? typeof(App).Assembly), FirmwareCatalog.GetBundledFirmware(AppContext.BaseDirectory)?.Version.Tag)));
        about.DropDownItems.Add("License...", null, (_, _) => OpenText("License", () => AboutText.LoadDocument(AppContext.BaseDirectory, "LICENSE")));
        about.DropDownItems.Add("Third-party notices...", null, (_, _) => OpenText("Third-party notices", () => AboutText.LoadDocument(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.md")));
        about.DropDownItems.Add("Privacy policy...", null, (_, _) => OpenText("Privacy policy", () => AboutText.LoadDocument(AppContext.BaseDirectory, "PRIVACY.md")));
        menu.Items.Add(about);
        menu.Items.Add("Exit", null, (_, _) => Shutdown()); return menu;
    }
    private async Task RefreshAsync()
    {
        if (_refresh is null) return;
        await RunRefreshAsync(async () =>
        {
            _snapshots = await _refresh.RefreshAsync(new ProviderSnapshotRequest(), _stop.Token);
            BuildAndPublish();
        }, isFull: true);
    }
    private async Task RefreshProviderAsync(string providerId)
    {
        if (_refresh is null) return;
        await RunRefreshAsync(async () =>
        {
            var latest = await _refresh.RefreshAsync(new ProviderSnapshotRequest(onlyProviderId: providerId), _stop.Token);
            var merged = new Dictionary<string, AIMonitorMini.Domain.ProviderSnapshot>(_snapshots, StringComparer.OrdinalIgnoreCase);
            foreach (var pair in latest) merged[pair.Key] = pair.Value;
            _snapshots = merged;
            BuildAndPublish();
        }, isFull: false);
    }
    private async Task RunRefreshAsync(Func<Task> operation, bool isFull)
    {
        if (_refreshing)
        {
            if (isFull || !_queuedRefreshIsFull) { _queuedRefresh = operation; _queuedRefreshIsFull = isFull; }
            return;
        }
        _refreshing = true;
        try
        {
            do
            {
                _queuedRefresh = null;
                _queuedRefreshIsFull = false;
                try { await operation(); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { _log?.Error("Refresh failed", ex); }
                if (_queuedRefresh is not { } queued) break;
                operation = queued;
            } while (!_stop.IsCancellationRequested);
        }
        finally { _refreshing = false; }
    }
    private void BuildAndPublish()
    {
        _readings = _builder.Build([("claude", "Claude", _snapshots.GetValueOrDefault("claude")), ("openai", "Codex", _snapshots.GetValueOrDefault("openai")), ("agy", "Antigravity", _snapshots.GetValueOrDefault("agy"))]);
        _feed?.Publish(now => DisplayFrame.Build(_readings, now, TimeZoneInfo.Local.GetUtcOffset(now), _settings.EspDisplayView, _settings.EspDisplayStyle));
        UpdateTooltip();
    }
    private async Task StartupPortScanAsync()
    {
        try
        {
            if (_settings.UsesBridge()) return; // R-MINI-011: the bridge needs no COM scan.
            var result = await ScanPortsAsync();
            if (DisplayPortScanner.PortToSwitchTo(_settings.DisplayPort, result?.DisplayPort) is { } port)
            {
                Save(_settings with { DisplayPort = port });
                ShowBalloon($"Display found on {port}. Port set to {port}.");
            }
        }
        catch (Exception ex) { _log?.Error("Startup port scan failed", ex); }
        finally { _feed?.Configure(true, _settings.FeedPort()); UpdateTooltip(); }
    }
    private async Task RefreshPortListAsync()
    {
        try
        {
            if (_flash?.IsSuspended == true) { ShowBalloon("Ports cannot be scanned while flashing."); return; }
            var result = await ScanPortsAsync();
            if (result is null) return;
            ShowBalloon(result.DisplayPort is { } port ? $"Display found on {port}." : "No display found.");
        }
        catch (Exception ex) { _log?.Error("Port scan failed", ex); }
    }
    /// <summary>One probe pass off the UI thread; the ports the feed holds or is probing are left alone.</summary>
    private async Task<DisplayPortScanResult?> ScanPortsAsync()
    {
        if (_portScanner is not { } scanner || _scanningPorts || _flash?.IsSuspended == true) return null;
        _scanningPorts = true;
        try
        {
            var connected = _feed?.ConnectedPort;
            var exclude = new[] { connected, _feed?.ActivePort }.OfType<string>().ToArray();
            var result = await Task.Run(() => scanner.Scan(exclude));
            _foundDisplayPort = result.DisplayPort ?? connected;
            return result with { DisplayPort = _foundDisplayPort };
        }
        finally { _scanningPorts = false; }
    }
    private void ShowBalloon(string message)
    {
        if (_icon is null) return;
        _icon.BalloonTipTitle = "AIMonitor Mini"; _icon.BalloonTipText = message; _icon.ShowBalloonTip(5000);
    }
    private void SetPort(string port) { _busyPortPrompter?.ResetMute(); Save(_settings with { DisplayPort = port, DisplayConnection = MiniSettings.DisplayConnectionCom }); _feed?.Configure(true, _settings.FeedPort()); UpdateTooltip(); }
    private void SetBridge(int port) { Save(_settings with { DisplayConnection = MiniSettings.DisplayConnectionBridge, BridgePort = port }); _feed?.Configure(true, _settings.FeedPort()); UpdateTooltip(); }
    private void OpenBridgePort()
    {
        var window = new BridgePortWindow(_settings.BridgePort);
        if (window.ShowDialog() == true && window.Port is { } port) SetBridge(port);
    }
    /// <summary>The connected port as a person reads it: "CenterMonitor Bridge (127.0.0.1:7782)" or "COM7".</summary>
    private string? ShownPort() => _feed?.ConnectedPort is { } port ? BridgeEndpoint.DisplayName(port) : null;
    private void Save(MiniSettings settings) { _settings = settings.Normalize(); if (!_store.Save(_settings)) _log?.Error("Settings save failed"); }
    private void OpenLogin()
    {
        if (_loginWindow is { IsVisible: true }) { _loginWindow.Activate(); return; }
        var vm = new LoginWindowViewModel(_loginProvider!, _loginLauncher!, SystemClock.Instance, new SystemDelay(), () => _snapshots, RefreshProviderAsync);
        _loginWindow = new LoginWindow(vm); _loginWindow.Closed += (_, _) => _loginWindow = null; _loginWindow.Show();
    }
    private void OpenEspDisplay()
    {
        if (_espWindow is { IsVisible: true }) { _espWindow.Activate(); return; }
        var vm = new EspDisplayViewModel(_settings.EspDisplayView, _settings.EspDisplayStyle, (view, style) =>
        {
            Save(_settings with { EspDisplayView = view, EspDisplayStyle = style });
            BuildAndPublish();
        });
        _espWindow = new EspDisplayWindow(vm); _espWindow.Closed += (_, _) => _espWindow = null; _espWindow.Show();
    }
    private void OpenText(string title, Func<string> load)
    {
        if (_textWindows.TryGetValue(title, out var existing) && existing.IsVisible) { existing.Activate(); return; }
        var window = new TextWindow(title, load());
        _textWindows[title] = window; window.Closed += (_, _) => _textWindows.Remove(title); window.Show();
    }
    private void OpenFlash()
    {
        if (_flashOpen) return;
        _flashOpen = true;
        try { _flash?.ShowOrActivate(); }
        finally { _flashOpen = false; }
    }

    private async Task<BusyPortChoice> AskBusyPortsAsync(IReadOnlyList<string> ports)
    {
        BusyPortChoice Show() => ShowChoiceDialog($"AIMonitor may be using the display port ({string.Join(", ", ports)}). What would you like to do?", "Close AIMonitor", "Find another port", "Do nothing");
        return Dispatcher.CheckAccess() ? Show() : await Dispatcher.InvokeAsync(Show);
    }
    private Task<bool> AskForceCloseAsync() => Dispatcher.InvokeAsync(() => ShowForceCloseDialog()).Task;
    private Task<PortChoice?> ChoosePortAsync() => Task.FromResult<PortChoice?>(null);
    private static BusyPortChoice ShowChoiceDialog(string message, string first, string second, string third)
    {
        var window = new Window { Title = "AIMonitor Mini", Width = 430, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true };
        var root = new System.Windows.Controls.StackPanel { Margin = new Thickness(16) }; root.Children.Add(new System.Windows.Controls.TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) });
        var buttons = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var result = BusyPortChoice.DoNothing;
        void Add(string text, BusyPortChoice value) { var button = new System.Windows.Controls.Button { Content = text, Margin = new Thickness(4, 0, 0, 0), Padding = new Thickness(8, 4, 8, 4), MinWidth = 90 }; button.Click += (_, _) => { result = value; window.Close(); }; buttons.Children.Add(button); }
        Add(first, BusyPortChoice.CloseMonitor); Add(second, BusyPortChoice.FindAnotherPort); Add(third, BusyPortChoice.DoNothing);
        root.Children.Add(buttons); window.Content = root; window.Loaded += (_, _) => window.Activate(); window.ShowDialog(); return result;
    }
    private static bool ShowForceCloseDialog()
    {
        var window = new Window { Title = "AIMonitor Mini", Width = 430, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false };
        var root = new System.Windows.Controls.StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new System.Windows.Controls.TextBlock { Text = "AIMonitor did not close. Force it to close?", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) });
        var buttons = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var force = false;
        void Add(string text, bool value) { var button = new System.Windows.Controls.Button { Content = text, Margin = new Thickness(4, 0, 0, 0), Padding = new Thickness(8, 4, 8, 4), MinWidth = 90 }; button.Click += (_, _) => { force = value; window.Close(); }; buttons.Children.Add(button); }
        Add("Force close", true); Add("Cancel", false); root.Children.Add(buttons); window.Content = root; window.Topmost = true; window.Loaded += (_, _) => window.Activate(); window.ShowDialog(); return force;
    }
    protected override void OnExit(ExitEventArgs e)
    {
        _stop.Cancel(); _timer?.Dispose(); _tooltipTimer?.Dispose(); _feed?.Dispose(); if (_icon is not null) { _icon.Visible = false; _icon.ContextMenuStrip?.Dispose(); _icon.Dispose(); }
        _flashSignal?.Dispose(); _http?.Dispose(); _instance?.DisposeAsync().AsTask().GetAwaiter().GetResult(); _log?.Dispose(); _stop.Dispose(); base.OnExit(e);
    }
}

public interface IFlashWindowOpener { bool IsSuspended { get; } void ShowOrActivate(); }
