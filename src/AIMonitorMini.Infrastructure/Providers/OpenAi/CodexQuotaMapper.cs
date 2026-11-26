// Ported from AIMonitor 2.0 src/AIMonitor.Infrastructure/Providers/OpenAi/CodexQuotaMapper.cs
using System.Globalization;
using System.Text.Json;
using AIMonitorMini.Domain;

namespace AIMonitorMini.Infrastructure.Providers.OpenAi;

/// <summary>
/// Pure mapping from the Codex App Server's <c>account/rateLimits/read</c> results into the
/// provider-neutral <see cref="Meter"/> contract. No I/O of its own - the raw <see cref="JsonElement"/>
/// results come from <see cref="CodexAppServerLauncher"/>.
/// </summary>
internal static class CodexQuotaMapper
{
    private const double WeeklyDurationMinutes = 10080;

    /// <summary>
    /// Maps every rate-limit window across every limit group (<c>rateLimitsByLimitId</c>, plus the
    /// legacy top-level <c>rateLimits</c> block when it names a group not already present) into
    /// meters, in the App Server's own group/window order - never re-sorted by percentage, and never
    /// run through the cross-provider <see cref="MeterReadingOrder"/>, because that natural order
    /// (the whole-account "codex" group first, its primary window before its secondary) is already
    /// stable across refreshes, matching the Python baseline exactly. <see cref="Meter.Kind"/> mirrors
    /// <see cref="Meter.Key"/> here rather than carrying invented cross-window semantics.
    /// </summary>
    public static IReadOnlyList<Meter> Meters(JsonElement payload)
    {
        var groups = ExtractGroups(payload);
        var meters = new List<Meter>();
        foreach (var limitId in groups.Keys.OrderBy(id => id != "codex").ThenBy(id => id, StringComparer.Ordinal))
        {
            AppendGroupMeters(limitId, groups[limitId], meters);
        }

        return meters;
    }

    private static Dictionary<string, JsonElement> ExtractGroups(JsonElement payload)
    {
        var groups = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

        if (payload.ValueKind == JsonValueKind.Object
            && payload.TryGetProperty("rateLimitsByLimitId", out var byLimitId)
            && byLimitId.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in byLimitId.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Object)
                {
                    groups[property.Name] = property.Value;
                }
            }
        }

        if (payload.ValueKind == JsonValueKind.Object
            && payload.TryGetProperty("rateLimits", out var legacy)
            && legacy.ValueKind == JsonValueKind.Object)
        {
            var legacyLimitId = ReadOptionalString(legacy, "limitId");
            var key = string.IsNullOrEmpty(legacyLimitId) ? "codex" : legacyLimitId;
            groups.TryAdd(key, legacy); // first-writer-wins: rateLimitsByLimitId already covers `key`
        }

        return groups;
    }

    private static void AppendGroupMeters(string limitId, JsonElement group, List<Meter> meters)
    {
        var rawLabel = ReadOptionalString(group, "limitName");
        var label = string.IsNullOrEmpty(rawLabel) ? limitId : rawLabel;
        var groupReason = ReadOptionalString(group, "rateLimitReachedType");

        foreach (var windowKind in new[] { "primary", "secondary" })
        {
            if (!group.TryGetProperty(windowKind, out var window) || window.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var percent = ReadFinitePercent(window);
            if (percent is not double percentValue)
            {
                continue;
            }

            var title = windowKind == "primary" ? "Session" : "Secondary";
            var subtitle = "Codex quota";
            var duration = ReadPositiveFiniteNumber(window, "windowDurationMins");
            if (duration is double durationValue)
            {
                if (durationValue == WeeklyDurationMinutes)
                {
                    title = "Weekly";
                }

                subtitle = (long)durationValue % 60 == 0
                    ? $"{FormatTrimmedNumber(durationValue / 60)}-hour window"
                    : $"{FormatTrimmedNumber(durationValue)}-minute window";
            }

            if (limitId != "codex")
            {
                title = $"{label} · {title}";
            }

            var key = $"codex_{limitId}_{windowKind}";
            var clampedPercent = Math.Min(100.0, percentValue);
            var reason = ReadOptionalString(window, "rateLimitReachedType") ?? groupReason;
            var severity = !string.IsNullOrEmpty(reason) || clampedPercent >= 90
                ? Severity.Critical
                : clampedPercent >= 75
                    ? Severity.High
                    : Severity.Normal;

            var resetsAt = window.TryGetProperty("resetsAt", out var resetsAtElement)
                ? OpenAiEpoch.Parse(resetsAtElement)
                : null;

            meters.Add(new Meter(
                kind: key,
                key: key,
                title: title,
                subtitle: subtitle,
                percent: clampedPercent,
                serverSeverity: severity,
                resetsAt: resetsAt,
                lockedReason: string.IsNullOrEmpty(reason) ? null : reason.Replace('_', ' ')));
        }
    }

    private static double? ReadFinitePercent(JsonElement window)
    {
        if (!window.TryGetProperty("usedPercent", out var element)
            || element.ValueKind != JsonValueKind.Number
            || !element.TryGetDouble(out var value)
            || !double.IsFinite(value)
            || value < 0)
        {
            return null;
        }

        return value;
    }

    private static double? ReadPositiveFiniteNumber(JsonElement obj, string propertyName)
    {
        if (!obj.TryGetProperty(propertyName, out var element)
            || element.ValueKind != JsonValueKind.Number
            || !element.TryGetDouble(out var value)
            || !double.IsFinite(value)
            || value <= 0)
        {
            return null;
        }

        return value;
    }

    private static string? ReadOptionalString(JsonElement obj, string propertyName) =>
        obj.ValueKind == JsonValueKind.Object
        && obj.TryGetProperty(propertyName, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>A whole number prints without a decimal point ("5"); anything else prints with the
    /// minimum digits needed ("1.5"), mirroring Python's <c>:g</c> format used for window durations.</summary>
    private static string FormatTrimmedNumber(double value) =>
        value == Math.Floor(value)
            ? value.ToString("0", CultureInfo.InvariantCulture)
            : value.ToString("0.####", CultureInfo.InvariantCulture);
}
