namespace AIMonitorMini.Application.Settings;

public interface ISettingsStore
{
    MiniSettings Load();

    bool Save(MiniSettings settings);
}
