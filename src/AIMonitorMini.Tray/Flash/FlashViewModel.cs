using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using AIMonitorMini.Application.Flashing;
using AIMonitorMini.Application.Display;
using AIMonitorMini.Tray.Presentation;

namespace AIMonitorMini.Tray.Flash;

public sealed class FlashViewModel : INotifyPropertyChanged
{
    private readonly FlashDependencies _deps;
    private readonly StringBuilder _logBuilder = new();
    private readonly object _logGate = new();

    private BundledFirmware? _bundled;
    private OnlineFirmwareRelease? _onlineRelease;
    private BoardPort? _selectedPort;
    private string _bundledText = "Bundled firmware: None";
    private string _onlineText = "Latest online: checking...";
    private string _lastFlashedText = "Last flashed by Mini: Unknown";
    private string? _portWarning;
    private bool _showDriverLinks;
    private bool _isFlashing;
    private bool _isCheckingOnline;
    private int _progressPercent;
    private string _statusMessage = string.Empty;
    private string _logText = string.Empty;

    public FlashViewModel(FlashDependencies deps)
    {
        _deps = deps ?? throw new ArgumentNullException(nameof(deps));
        Ports = new ObservableCollection<BoardPort>();
        LoadInitialState();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Func<IReadOnlyList<string>, Task<BusyPortChoice>>? AskBusyPort { get; set; }
    public Func<Task<bool>>? AskForceClose { get; set; }
    public bool IsFeedSuspended => IsFlashing;

    public ObservableCollection<BoardPort> Ports { get; }
    public ObservableCollection<PortChoice> PortChoices { get; } = [];
    public bool IsScanning { get; private set; }
    public PortChoice? SelectedPortChoice
    {
        get => PortChoices.FirstOrDefault(choice => ReferenceEquals(choice.Port, SelectedPort) || choice.Port == SelectedPort);
        set { if (value is not null) SelectedPort = value.Port; }
    }

    public BoardPort? SelectedPort
    {
        get => _selectedPort;
        set
        {
            if (SetField(ref _selectedPort, value))
            {
                OnPropertyChanged(nameof(CanFlashBundled));
                OnPropertyChanged(nameof(CanFlashOnline));
                OnPropertyChanged(nameof(SelectedPortChoice));
            }
        }
    }

    public string BundledText
    {
        get => _bundledText;
        private set => SetField(ref _bundledText, value);
    }

    public string OnlineText
    {
        get => _onlineText;
        private set => SetField(ref _onlineText, value);
    }

    public string LastFlashedText
    {
        get => _lastFlashedText;
        private set => SetField(ref _lastFlashedText, value);
    }

    public string? PortWarning
    {
        get => _portWarning;
        private set => SetField(ref _portWarning, value);
    }

    public bool ShowDriverLinks
    {
        get => _showDriverLinks;
        private set => SetField(ref _showDriverLinks, value);
    }

    public bool IsFlashing
    {
        get => _isFlashing;
        private set
        {
            if (SetField(ref _isFlashing, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                OnPropertyChanged(nameof(CanFlashBundled));
                OnPropertyChanged(nameof(CanFlashOnline));
                OnPropertyChanged(nameof(CanCheckOnline));
                OnPropertyChanged(nameof(CanFindFreePorts));
                OnPropertyChanged(nameof(CanRefreshPorts));
            }
        }
    }

    public bool IsIdle => !IsFlashing;

    public bool IsCheckingOnline
    {
        get => _isCheckingOnline;
        private set
        {
            if (SetField(ref _isCheckingOnline, value))
            {
                OnPropertyChanged(nameof(CanCheckOnline));
                OnPropertyChanged(nameof(CanFindFreePorts));
                OnPropertyChanged(nameof(CanRefreshPorts));
                OnPropertyChanged(nameof(CanFlashOnline));
            }
        }
    }

    public bool CanCheckOnline => !IsFlashing && !IsCheckingOnline && !IsScanning;
    public bool CanFindFreePorts => !IsFlashing && !IsScanning && !IsCheckingOnline;
    public bool CanRefreshPorts => !IsFlashing && !IsScanning;

    public bool CanFlashBundled => !IsFlashing && !IsScanning && SelectedPort is not null && _bundled is not null;

    public bool CanFlashOnline =>
        !IsFlashing && !IsScanning &&
        !IsCheckingOnline &&
        SelectedPort is not null &&
        _onlineRelease is not null &&
        (_bundled is null || _onlineRelease.Version.CompareTo(_bundled.Version) > 0);

    public string FlashBundledButtonText =>
        _bundled is not null ? $"Flash bundled {_bundled.Version.Tag}" : "Flash bundled";

    public string FlashOnlineButtonText =>
        _onlineRelease is not null ? $"Download & flash {_onlineRelease.Version.Tag}" : "Download & flash";

    public bool ShowFlashOnlineButton =>
        _onlineRelease is not null &&
        (_bundled is null || _onlineRelease.Version.CompareTo(_bundled.Version) > 0);

    public int ProgressPercent
    {
        get => _progressPercent;
        private set => SetField(ref _progressPercent, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetField(ref _statusMessage, value);
    }

    public string LogText
    {
        get => _logText;
        private set => SetField(ref _logText, value);
    }

    public void ReportError(string message)
    {
        StatusMessage = message;
        AppendLog(message);
    }

    public void RefreshPorts()
    {
        if (IsScanning) return;
        IReadOnlyList<BoardPort> found;
        var wmiFailed = false;
        try
        {
            found = _deps.PortFinder.FindPorts();
        }
        catch (Exception ex)
        {
            wmiFailed = true;
            AppendLog("Port discovery failed (" + ex.GetType().Name + ").");
            try
            {
                found = System.IO.Ports.SerialPort.GetPortNames()
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .Select(p => new BoardPort(p, p, false))
                    .ToList();
            }
            catch
            {
                found = Array.Empty<BoardPort>();
            }
        }

        Ports.Clear();
        PortChoices.Clear();
        foreach (var port in found)
        {
            Ports.Add(port);
            PortChoices.Add(new PortChoice(port, null));
        }

        if (wmiFailed)
        {
            SelectedPort = null;
            ShowDriverLinks = true;
            PortWarning = "Could not list serial ports.";
            return;
        }

        var likely = found.Where(p => p.IsLikelyBoard).ToList();
        SelectedPort = likely.Count > 0 ? likely[0] : null;
        ShowDriverLinks = likely.Count == 0;
        PortWarning = likely.Count switch
        {
            0 => BoardPortClassifier.NoBoardFoundMessage,
            > 1 => BoardPortClassifier.MultipleBoardsWarningMessage,
            _ => null,
        };
    }

    public async Task FindFreePortsAsync()
    {
        if (!CanFindFreePorts) return;
        IsScanning = true; OnPropertyChanged(nameof(IsScanning));
        OnPropertyChanged(nameof(CanCheckOnline)); OnPropertyChanged(nameof(CanFindFreePorts));
        OnPropertyChanged(nameof(CanRefreshPorts)); OnPropertyChanged(nameof(CanFlashBundled)); OnPropertyChanged(nameof(CanFlashOnline));
        try
        {
            var entries = await Task.Run(_deps.Scanner.Scan);
            ApplyPortScanResult(entries);
        }
        finally { IsScanning = false; OnPropertyChanged(nameof(IsScanning)); OnPropertyChanged(nameof(CanCheckOnline)); OnPropertyChanged(nameof(CanFindFreePorts)); OnPropertyChanged(nameof(CanRefreshPorts)); OnPropertyChanged(nameof(CanFlashBundled)); OnPropertyChanged(nameof(CanFlashOnline)); }
    }

    public async Task CheckOnlineAsync(CancellationToken cancellationToken = default)
    {
        if (IsScanning) return;
        if (IsCheckingOnline)
        {
            return;
        }

        IsCheckingOnline = true;
        OnlineText = "Latest online: checking...";
        try
        {
            var result = await _deps.Catalog.CheckOnlineAsync(_deps.AppVersion, cancellationToken);
            if (result.Release is not null)
            {
                _onlineRelease = result.Release;
                OnlineText = $"Latest online: {result.Release.Version.Tag}";
            }
            else
            {
                _onlineRelease = null;
                OnlineText = $"Latest online: {result.ErrorMessage ?? "Unknown error"}";
            }

            OnPropertyChanged(nameof(ShowFlashOnlineButton));
            OnPropertyChanged(nameof(FlashOnlineButtonText));
            OnPropertyChanged(nameof(CanFlashOnline));
        }
        finally
        {
            IsCheckingOnline = false;
        }
    }

    public async Task FlashBundledAsync(string? confirmedPort = null, CancellationToken cancellationToken = default)
    {
        var portName = confirmedPort ?? SelectedPort?.PortName;
        if (_bundled is null || string.IsNullOrWhiteSpace(portName))
        {
            return;
        }

        await RunFlashAsync(
            portName,
            _bundled.FilePath,
            _bundled.Version.Tag,
            cancellationToken);
    }

    public async Task DownloadAndFlashOnlineAsync(string? confirmedPort = null, CancellationToken cancellationToken = default)
    {
        var release = _onlineRelease;
        var portName = confirmedPort ?? SelectedPort?.PortName;
        if (release is null || string.IsNullOrWhiteSpace(portName))
        {
            return;
        }

        IsFlashing = true;
        ProgressPercent = 0;
        StatusMessage = $"Downloading {release.Version.Tag}...";
        AppendLog($"Downloading {release.AssetName}...");

        try
        {
            var download = await _deps.Downloader.DownloadAsync(release, _deps.AppVersion, cancellationToken);
            if (!download.Success || string.IsNullOrEmpty(download.FilePath))
            {
                StatusMessage = download.ErrorMessage ?? "Download failed.";
                AppendLog(StatusMessage);
                return;
            }

            if (!await ConfirmPortAvailabilityAsync(portName, cancellationToken)) return;
            await RunFlashCoreAsync(
                portName,
                download.FilePath,
                release.Version.Tag,
                cancellationToken);
        }
        finally
        {
            IsFlashing = false;
        }
    }

    private async Task RunFlashAsync(
        string portName,
        string binPath,
        string firmwareVersion,
        CancellationToken cancellationToken)
    {
        IsFlashing = true;
        ProgressPercent = 0;
        try
        {
            if (!await ConfirmPortAvailabilityAsync(portName, cancellationToken)) return;
            await RunFlashCoreAsync(portName, binPath, firmwareVersion, cancellationToken);
        }
        finally
        {
            IsFlashing = false;
        }
    }

    private async Task<bool> ConfirmPortAvailabilityAsync(string portName, CancellationToken cancellationToken)
    {
        var availability = await Task.Run(() => _deps.Scanner.Check(portName), cancellationToken);
        if (availability != PortAvailability.Busy) return true;
        var targets = _deps.LegacyMonitor.Find();
        if (targets.Count == 0) return true;
        var choice = AskBusyPort is null ? BusyPortChoice.DoNothing : await AskBusyPort([portName]);
        if (choice == BusyPortChoice.DoNothing) { StatusMessage = "Flash cancelled."; return false; }
        if (choice == BusyPortChoice.FindAnotherPort)
        {
            var entries = await Task.Run(_deps.Scanner.Scan, cancellationToken);
            if (!ApplyPortScanResult(entries))
            {
                StatusMessage = _deps.Scanner.LastListingFailed
                    ? "Could not list serial ports."
                    : BoardPortClassifier.NoBoardFoundMessage;
                return false;
            }
            StatusMessage = $"Selected {SelectedPort!.PortName}. Press Flash to continue.";
            return false;
        }
        try
        {
            if (await _deps.LegacyMonitor.RequestCloseAsync(targets, TimeSpan.FromSeconds(10), cancellationToken)) return true;
            if (AskForceClose is null || !await AskForceClose()) { StatusMessage = "Flash cancelled."; return false; }
            if (await Task.Run(() => _deps.LegacyMonitor.ForceClose(targets), cancellationToken)) return true;
        }
        catch (OperationCanceledException) { throw; }
        StatusMessage = "Could not close AIMonitor.";
        return false;
    }

    private bool ApplyPortScanResult(IReadOnlyList<PortScanEntry> entries)
    {
        if (_deps.Scanner.LastListingFailed)
        {
            PortWarning = "Could not list serial ports.";
            return false;
        }

        PortChoices.Clear();
        foreach (var entry in entries) PortChoices.Add(new PortChoice(entry.Port, entry.Availability));
        var picked = PortAvailabilityScanner.PickBoard(entries);
        if (picked is null)
        {
            SelectedPort = null;
            PortWarning = BoardPortClassifier.NoBoardFoundMessage;
            return false;
        }

        SelectedPort = picked;
        OnPropertyChanged(nameof(SelectedPortChoice));
        return true;
    }

    private async Task RunFlashCoreAsync(
        string portName,
        string binPath,
        string firmwareVersion,
        CancellationToken cancellationToken)
    {
        StatusMessage = $"Flashing {firmwareVersion} to {portName}...";
        var esptoolPath = Path.Combine(_deps.InstallDirectory, "tools", "esptool", "esptool.exe");

        var outcome = await _deps.Flasher.FlashAsync(
            esptoolPath,
            portName,
            binPath,
            firmwareVersion,
            pct => ProgressPercent = pct,
            AppendLog,
            cancellationToken);

        StatusMessage = outcome.Message;
        AppendLog(outcome.Message);
        if (outcome.Result == FlashResult.Succeeded)
        {
            ProgressPercent = 100;
            LastFlashedText = $"Last flashed by Mini: {firmwareVersion}";
        }
    }

    private void LoadInitialState()
    {
        _bundled = FirmwareCatalog.GetBundledFirmware(_deps.InstallDirectory);
        BundledText = _bundled is not null
            ? $"Bundled firmware: {_bundled.Version.Tag}"
            : "Bundled firmware: None";
        OnPropertyChanged(nameof(FlashBundledButtonText));
        OnPropertyChanged(nameof(CanFlashBundled));

        var settings = _deps.SettingsStore.Load();
        LastFlashedText = string.IsNullOrWhiteSpace(settings.LastFlashedFirmware)
            ? "Last flashed by Mini: Unknown"
            : $"Last flashed by Mini: {settings.LastFlashedFirmware}";

        RefreshPorts();
    }

    private void AppendLog(string line)
    {
        lock (_logGate)
        {
            _logBuilder.AppendLine(line);
            LogText = _logBuilder.ToString();
        }
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
