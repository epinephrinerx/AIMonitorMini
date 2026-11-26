namespace AIMonitorMini.Tray.Flash;

public static class FlashWindowHost
{
    private static FlashWindow? _current;
    public static bool IsSuspended => _current?.IsFeedSuspended == true;

    public static void ShowOrActivate(FlashDependencies deps)
    {
        ArgumentNullException.ThrowIfNull(deps);

        if (_current is not null)
        {
            if (_current.WindowState == System.Windows.WindowState.Minimized)
            {
                _current.WindowState = System.Windows.WindowState.Normal;
            }

            _current.Activate();
            return;
        }

        var window = new FlashWindow(deps);
        window.Closed += (_, _) => _current = null;
        _current = window;
        window.Show();
        window.Activate();
    }
}
