using System.Globalization;
using System.Text.Json;
using AIMonitorMini.Domain;
using AIMonitorMini.Infrastructure.Providers.OpenAi;

namespace AIMonitorMini.Infrastructure.Providers.OpenAI;

/// <summary>Maps Codex rate limit windows to Mini quota meters.</summary>
internal static class CodexQuotaMapper
{
    public static IReadOnlyList<Meter> Meters(JsonElement payload)
    {
        var groups = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
        if (payload.ValueKind != JsonValueKind.Object) return [];
        if (payload.TryGetProperty("rateLimitsByLimitId", out var byId) && byId.ValueKind == JsonValueKind.Object)
            foreach (var property in byId.EnumerateObject())
                if (property.Value.ValueKind == JsonValueKind.Object) groups[property.Name] = property.Value;
        if (payload.TryGetProperty("rateLimits", out var legacy) && legacy.ValueKind == JsonValueKind.Object)
        {
            var legacyId = ReadString(legacy, "limitId");
            groups.TryAdd(string.IsNullOrEmpty(legacyId) ? "codex" : legacyId, legacy);
        }
        var result = new List<Meter>();
        foreach (var pair in groups.OrderBy(x => x.Key == "codex" ? 0 : 1).ThenBy(x => x.Key, StringComparer.Ordinal))
            foreach (var which in new[] { "primary", "secondary" })
            {
                if (!pair.Value.TryGetProperty(which, out var window) || window.ValueKind != JsonValueKind.Object
                    || !window.TryGetProperty("usedPercent", out var used) || used.ValueKind != JsonValueKind.Number || !used.TryGetDouble(out var percent)
                    || !double.IsFinite(percent) || percent < 0) continue;
                percent = Math.Min(100, percent);
                var label = ReadString(pair.Value, "limitName") ?? pair.Key;
                var title = which == "primary" ? "Session" : "Secondary";
                var subtitle = "Codex quota";
                if (window.TryGetProperty("windowDurationMins", out var duration) && duration.ValueKind == JsonValueKind.Number && duration.TryGetDouble(out var mins) && mins > 0 && double.IsFinite(mins))
                {
                    if (mins == 10080) title = "Weekly";
                    subtitle = mins % 60 == 0 ? $"{(long)(mins / 60)}-hour window" : $"{(long)mins}-minute window";
                }
                if (pair.Key != "codex") title = $"{label} · {title}";
                var reason = ReadString(window, "rateLimitReachedType");
                if (string.IsNullOrEmpty(reason)) reason = ReadString(pair.Value, "rateLimitReachedType");
                if (string.IsNullOrEmpty(reason)) reason = null;
                var severity = !string.IsNullOrEmpty(reason) || percent >= 90 ? Severity.Critical : percent >= 75 ? Severity.High : Severity.Normal;
                DateTimeOffset? reset = window.TryGetProperty("resetsAt", out var at) ? OpenAiEpoch.Parse(at) : null;
                result.Add(new Meter($"codex_{pair.Key}_{which}", $"codex_{pair.Key}_{which}", title, subtitle, percent,
                    severity, reset, lockedReason: reason?.Replace('_', ' ')));
            }
        return result;
    }
    private static string? ReadString(JsonElement obj, string property) => obj.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
