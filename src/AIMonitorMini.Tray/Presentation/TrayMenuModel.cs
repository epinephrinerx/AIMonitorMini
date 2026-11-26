using AIMonitorMini.Application.Display;
using AIMonitorMini.Application.Settings;

namespace AIMonitorMini.Tray.Presentation;

public static class CountdownFormatter
{
    public static string? Format(DateTimeOffset? resetsAt, DateTimeOffset now)
    {
        if (resetsAt is null) return null;
        var remaining = resetsAt.Value - now;
        if (remaining <= TimeSpan.Zero) return "now";
        if (remaining < TimeSpan.FromMinutes(1)) return "<1m";
        if (remaining < TimeSpan.FromHours(1)) return $"{(int)remaining.TotalMinutes}m";
        if (remaining < TimeSpan.FromHours(24)) return $"{(int)remaining.TotalHours}h {remaining.Minutes:00}m";
        return $"{(int)remaining.TotalDays}d {remaining.Hours:00}h";
    }
}

public sealed record RefreshIntervalOption(string Label, int Seconds, bool IsChecked);

public static class RefreshIntervalMenu
{
    private static readonly int[] Values = [60, 180, 300, 900];
    public static IReadOnlyList<RefreshIntervalOption> Build(int seconds)
    {
        var options = Values.Select(value => new RefreshIntervalOption($"{value / 60} min", value, value == seconds)).ToList();
        if (!Values.Contains(seconds)) options.Add(new RefreshIntervalOption($"Custom ({seconds} s)", seconds, true));
        return options;
    }
}

public static class TrayMenuModel
{
    public static IReadOnlyList<string> Build(IReadOnlyList<DisplayReading> readings, DisplayFeedState state, string? connectedPort, bool suspended, DateTimeOffset now)
    {
        var lines = new List<string>();
        foreach (var reading in readings)
        {
            lines.Add(reading.ProviderName);
            if (reading.Windows.Count == 0) { lines.Add(reading.Status); continue; }
            foreach (var window in reading.Windows)
            {
                var label = DisplayFrame.Label(window.Title, window.Subtitle);
                var pct = window.Percent is double p ? Math.Round(p, 0, MidpointRounding.AwayFromZero).ToString("0") : "--";
                var countdown = CountdownFormatter.Format(window.ResetsAt, now);
                lines.Add($"{label}  {pct}%{(countdown is null ? "" : "  · resets " + countdown)}{(reading.IsStale ? " (stale)" : "")}");
            }
        }
        lines.Add(DisplayText(state, connectedPort, suspended));
        return lines;
    }

    internal static string DisplayText(DisplayFeedState state, string? port, bool suspended) => suspended ? "Display: Paused (flashing)" : state switch
    {
        DisplayFeedState.Off => "Display: Off",
        DisplayFeedState.Searching => "Display: Searching...",
        _ => $"Display: Connected ({port ?? "COM?"})"
    };
}

public static class TooltipText
{
    public static string Build(DisplayFeedState state, string? port, bool suspended)
    {
        var text = "AIMonitor Mini · " + TrayMenuModel.DisplayText(state, port, suspended)[9..];
        return text.Length <= 63 ? text : text[..63];
    }
}

public sealed record StartupArgs(bool OpenFlash)
{
    public static StartupArgs Parse(string[] args) => new(args.Any(a => string.Equals(a, "--flash", StringComparison.OrdinalIgnoreCase)));
}

public static class FirstRunLoginPrompt
{
    public static bool ShouldOpen(MiniSettings settings, IReadOnlyList<AIMonitorMini.Application.Login.LoginStatus> statuses) =>
        !settings.LoginPromptShown && !statuses.Any(s => s.State == AIMonitorMini.Application.Login.LoginState.SignedIn);
}
