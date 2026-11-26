using AIMonitorMini.Application.Flashing;
using AIMonitorMini.Application.Settings;

namespace AIMonitorMini.Tray.Flash;

public sealed record FlashDependencies(
    IBoardPortFinder PortFinder,
    FirmwareFlasher Flasher,
    FirmwareCatalog Catalog,
    FirmwareDownloader Downloader,
    ISettingsStore SettingsStore,
    string InstallDirectory,
    string AppVersion);
