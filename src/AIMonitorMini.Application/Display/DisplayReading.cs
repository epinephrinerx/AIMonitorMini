using AIMonitorMini.Domain;

namespace AIMonitorMini.Application.Display;

public sealed record DisplayWindow(
    string Title,
    string Subtitle,
    double? Percent,
    Severity Severity,
    DateTimeOffset? ResetsAt,
    string? LockedReason,
    bool IsFiveHour);

public sealed record DisplayReading(
    string ProviderId,
    string ProviderName,
    string Status,
    string Detail,
    IReadOnlyList<DisplayWindow> Windows,
    bool IsStale);
