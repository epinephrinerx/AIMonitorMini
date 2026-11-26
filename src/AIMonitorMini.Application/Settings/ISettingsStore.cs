namespace AIMonitorMini.Application.Settings;

public interface ISettingsStore
{
    MiniSettings Load();

    void Save(MiniSettings settings);
}
