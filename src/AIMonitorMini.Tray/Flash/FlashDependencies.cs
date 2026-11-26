using AIMonitorMini.Application.Flashing;
using AIMonitorMini.Application.Settings;
using AIMonitorMini.Application.Display;
using AIMonitorMini.Tray.Presentation;

namespace AIMonitorMini.Tray.Flash;

public sealed record FlashDependencies(
    IBoardPortFinder PortFinder,
    FirmwareFlasher Flasher,
    FirmwareCatalog Catalog,
    FirmwareDownloader Downloader,
    ISettingsStore SettingsStore,
    string InstallDirectory,
    string AppVersion,
    PortAvailabilityScanner Scanner = null!,
    ILegacyMonitorProcesses LegacyMonitor = null!,
    Func<IReadOnlyList<string>, Task<BusyPortChoice>> AskBusy = null!,
    Func<Task<bool>> AskForceClose = null!,
    Func<Task<PortChoice?>> ChoosePort = null!);
