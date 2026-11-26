using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Forms;
using AIMonitorMini.Application.Display;
using AIMonitorMini.Application.Login;
using AIMonitorMini.Application.Providers;
using AIMonitorMini.Application.Settings;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Application.Windows;
using AIMonitorMini.Infrastructure.Display;
using AIMonitorMini.Infrastructure.Login;
using AIMonitorMini.Infrastructure.Providers.Agy;
using AIMonitorMini.Infrastructure.Providers.Claude;
using AIMonitorMini.Infrastructure.Providers.OpenAI;
using AIMonitorMini.Infrastructure.Settings;
using AIMonitorMini.Infrastructure.Time;
using AIMonitorMini.Infrastructure.Windows;
using AIMonitorMini.Infrastructure.Logging;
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
    private LoginWindow? _loginWindow;
    private EventWaitHandle? _flashSignal;
    private readonly IFlashWindowOpener _flash = new NoOpFlashWindowOpener();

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
            _instance.Activated += received => Dispatcher.Invoke(() => { if (StartupArgs.Parse(received).OpenFlash) _flash.ShowOrActivate(); });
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
                    await _instance.NotifyExistingInstanceAsync(["--flash"]);
                }
                Shutdown(); return;
            }
            _flashSignal = new EventWaitHandle(false, EventResetMode.AutoReset, FlashEventName);
            _settings = _store.Load().Normalize();
            var clock = SystemClock.Instance;
            _feed = new DisplayFeed(new SerialPortDisplayPort(), clock);
            _feed.Configure(true, _settings.DisplayPort); _feed.Start();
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
            CreateTray();
            _timer = new System.Threading.Timer(_ => Dispatcher.BeginInvoke(async () => await RefreshAsync()), null, TimeSpan.Zero, TimeSpan.FromSeconds(_settings.RefreshIntervalSeconds));
            _ = Task.Run(() => { while (!_stop.IsCancellationRequested) { if (_flashSignal!.WaitOne(500)) _ = Dispatcher.BeginInvoke(() => _flash.ShowOrActivate()); } });
            if (args.OpenFlash) _flash.ShowOrActivate();
            var statuses = await _loginProvider.GetStatusesAsync(_snapshots, _stop.Token);
            if (FirstRunLoginPrompt.ShouldOpen(_settings, statuses)) OpenLogin();
            if (!_settings.LoginPromptShown) Save(_settings with { LoginPromptShown = true });
        }
        catch (Exception ex) { _log?.Error("Startup failed", ex); Shutdown(); }
    }

    private void CreateTray()
    {
        _icon = new NotifyIcon { Icon = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? Drawing.SystemIcons.Application, Visible = true, Text = "AIMonitor Mini · Display: Searching..." };
        _icon.ContextMenuStrip = BuildMenu(); _icon.DoubleClick += (_, _) => OpenLogin();
    }
    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        foreach (var reading in _readings)
        {
            var heading = new ToolStripMenuItem(reading.ProviderName) { Enabled = false }; menu.Items.Add(heading);
            var lines = TrayMenuModel.Build([reading], _feed?.State ?? DisplayFeedState.Off, _feed?.ConnectedPort, _feed?.IsSuspended ?? false, SystemClock.Instance.UtcNow).Skip(1);
            foreach (var line in lines.Take(Math.Max(1, reading.Windows.Count))) menu.Items.Add(new ToolStripMenuItem(line) { Enabled = false });
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem(TrayMenuModel.Build([], _feed?.State ?? DisplayFeedState.Off, _feed?.ConnectedPort, _feed?.IsSuspended ?? false, SystemClock.Instance.UtcNow).Single()) { Enabled = false });
        var ports = new ToolStripMenuItem("Display port");
        var auto = new ToolStripMenuItem("Auto") { Checked = _settings.DisplayPort == "auto" }; auto.Click += (_, _) => SetPort("auto"); ports.DropDownItems.Add(auto);
        try { foreach (var port in System.IO.Ports.SerialPort.GetPortNames().OrderBy(x => x)) { var item = new ToolStripMenuItem(port) { Checked = _settings.DisplayPort == port }; item.Click += (_, _) => SetPort(port); ports.DropDownItems.Add(item); } } catch { }
        menu.Items.Add(ports);
        var interval = new ToolStripMenuItem("Refresh every"); foreach (var option in RefreshIntervalMenu.Build(_settings.RefreshIntervalSeconds)) { var item = new ToolStripMenuItem(option.Label) { Checked = option.IsChecked }; item.Click += (_, _) => { Save(_settings with { RefreshIntervalSeconds = option.Seconds }); _timer?.Change(TimeSpan.Zero, TimeSpan.FromSeconds(option.Seconds)); }; interval.DropDownItems.Add(item); }
        menu.Items.Add(interval);
        menu.Items.Add("Refresh now", null, async (_, _) => await RefreshAsync()); menu.Items.Add("Login...", null, (_, _) => OpenLogin()); menu.Items.Add("Flash ESP32 board...", null, (_, _) => _flash.ShowOrActivate());
        var startup = new WindowsStartupRegistrar(); var start = new ToolStripMenuItem("Start with Windows") { Checked = startup.GetRegistrationState() ?? _settings.StartWithWindows, CheckOnClick = true };
        start.Click += (_, _) => { try { if (start.Checked) startup.Register(Environment.ProcessPath!, "--tray"); else startup.Unregister(); Save(_settings with { StartWithWindows = start.Checked }); } catch (Exception ex) { _log?.Error("Could not update startup registration", ex); } }; menu.Items.Add(start);
        menu.Items.Add("Exit", null, (_, _) => Shutdown()); return menu;
    }
    private async Task RefreshAsync()
    {
        if (_refresh is null) return;
        try
        {
            _snapshots = await _refresh.RefreshAsync(new ProviderSnapshotRequest(), _stop.Token);
            _readings = _builder.Build([("claude", "Claude", _snapshots.GetValueOrDefault("claude")), ("openai", "Codex", _snapshots.GetValueOrDefault("openai")), ("agy", "Antigravity", _snapshots.GetValueOrDefault("agy"))]);
            _feed?.Publish(now => DisplayFrame.Build(_readings, now, TimeZoneInfo.Local.GetUtcOffset(now)));
            if (_icon is not null) { _icon.Text = TooltipText.Build(_feed?.State ?? DisplayFeedState.Off, _feed?.ConnectedPort, _feed?.IsSuspended ?? false); _icon.ContextMenuStrip?.Dispose(); _icon.ContextMenuStrip = BuildMenu(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _log?.Error("Refresh failed", ex); }
    }
    private void SetPort(string port) { Save(_settings with { DisplayPort = port }); _feed?.Configure(true, port); if (_icon is not null) _icon.ContextMenuStrip = BuildMenu(); }
    private void Save(MiniSettings settings) { _settings = settings.Normalize(); if (!_store.Save(_settings)) _log?.Error("Settings save failed"); }
    private void OpenLogin()
    {
        if (_loginWindow is { IsVisible: true }) { _loginWindow.Activate(); return; }
        var vm = new LoginWindowViewModel(_loginProvider!, _loginLauncher!, SystemClock.Instance, new SystemDelay(), async id => { if (_refresh is not null) _snapshots = await _refresh.RefreshAsync(new ProviderSnapshotRequest(onlyProviderId: id), _stop.Token); });
        _loginWindow = new LoginWindow(vm); _loginWindow.Closed += (_, _) => _loginWindow = null; _loginWindow.Show();
    }
    protected override void OnExit(ExitEventArgs e)
    {
        _stop.Cancel(); _timer?.Dispose(); _feed?.Dispose(); if (_icon is not null) { _icon.Visible = false; _icon.Dispose(); }
        _flashSignal?.Dispose(); _http?.Dispose(); _instance?.DisposeAsync().AsTask().GetAwaiter().GetResult(); _log?.Dispose(); _stop.Dispose(); base.OnExit(e);
    }
}

public interface IFlashWindowOpener { void ShowOrActivate(); }
internal sealed class NoOpFlashWindowOpener : IFlashWindowOpener { public void ShowOrActivate() { } }
