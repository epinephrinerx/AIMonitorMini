using AIMonitorMini.Domain;

namespace AIMonitorMini.Application.Display;

public sealed class ReadingsBuilder
{
    private readonly Dictionary<string, IReadOnlyList<DisplayWindow>> _lastGood = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<DisplayReading> Build(
        IEnumerable<(string Id, string Name, ProviderSnapshot? Snapshot)> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);

        var readings = new List<DisplayReading>();
        foreach (var (id, name, snapshot) in providers)
        {
            readings.Add(BuildOne(id, name, snapshot));
        }

        return readings;
    }

    private DisplayReading BuildOne(string id, string name, ProviderSnapshot? snapshot)
    {
        if (snapshot is null)
        {
            const string checking = "Checking...";
            if (_lastGood.TryGetValue(id, out var cached) && cached.Count > 0)
            {
                return new DisplayReading(id, name, checking, checking, cached, IsStale: true);
            }

            return new DisplayReading(id, name, checking, checking, Array.Empty<DisplayWindow>(), IsStale: false);
        }

        var status = ResolveStatus(snapshot);
        var detail = ResolveDetail(snapshot, status);
        var configured = IsConfigured(snapshot);

        IReadOnlyList<DisplayWindow> windows;
        bool isStale;

        if (configured && snapshot.Meters.Count > 0)
        {
            windows = snapshot.Meters.Select(ToDisplayWindow).ToArray();
            _lastGood[id] = windows;
            isStale = false;
        }
        else if (_lastGood.TryGetValue(id, out var cached) && cached.Count > 0)
        {
            windows = cached;
            isStale = true;
        }
        else
        {
            windows = Array.Empty<DisplayWindow>();
            isStale = false;
        }

        return new DisplayReading(id, name, status, detail, windows, isStale);
    }

    private static string ResolveStatus(ProviderSnapshot snapshot)
    {
        if (snapshot.Detection is not null)
        {
            return snapshot.Detection.State switch
            {
                DetectionState.Connected => "Connected",
                DetectionState.Limited => "Limited",
                DetectionState.Expired => "Expired",
                _ => "Not connected",
            };
        }

        if (snapshot.Ok)
        {
            return "Connected";
        }

        return !string.IsNullOrWhiteSpace(snapshot.Error) ? "Error" : "Not connected";
    }

    private static bool IsConfigured(ProviderSnapshot snapshot)
    {
        if (snapshot.Detection is null)
        {
            return snapshot.Ok;
        }

        return snapshot.Detection.State is DetectionState.Connected
            or DetectionState.Limited
            or DetectionState.Expired;
    }

    private static string ResolveDetail(ProviderSnapshot snapshot, string status)
    {
        string raw =
            !string.IsNullOrEmpty(snapshot.Error) ? snapshot.Error :
            !string.IsNullOrEmpty(snapshot.Detection?.Hint) ? snapshot.Detection.Hint :
            !string.IsNullOrEmpty(snapshot.SetupHint) ? snapshot.SetupHint :
            status;

        return raw
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Replace('\t', ' ');
    }

    private static DisplayWindow ToDisplayWindow(Meter meter)
    {
        var isFiveHour = meter.Percent.HasValue
            && (string.Equals(meter.Kind, "session", StringComparison.Ordinal)
                || string.Equals(meter.Subtitle.Trim(), "5-hour window", StringComparison.OrdinalIgnoreCase));

        return new DisplayWindow(
            meter.Title,
            meter.Subtitle,
            meter.Percent,
            meter.EffectiveSeverity,
            meter.ResetsAt,
            meter.LockedReason,
            isFiveHour);
    }
}
