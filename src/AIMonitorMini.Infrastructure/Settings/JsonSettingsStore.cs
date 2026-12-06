using System.Security;
using System.Text;
using System.Text.Json;
using AIMonitorMini.Application.Settings;
using AIMonitorMini.Infrastructure.Storage;

namespace AIMonitorMini.Infrastructure.Settings;

public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly string _filePath;
    private readonly AtomicFileWriter _writer = new();

    public JsonSettingsStore()
        : this(DefaultFilePath)
    {
    }

    public JsonSettingsStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = Path.GetFullPath(filePath);
    }

    public static string DefaultFilePath => GetDefaultFilePath();

    public static string GetDefaultFilePath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AIMonitorMini",
            "settings.json");

    public MiniSettings Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new MiniSettings();
            }

            var json = File.ReadAllText(_filePath, Encoding.UTF8);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return new MiniSettings();
            }

            var root = doc.RootElement;
            var defaults = new MiniSettings();

            var refreshInterval = ReadInt32(root, "refreshIntervalSeconds") ?? defaults.RefreshIntervalSeconds;
            var displayPort = ReadString(root, "displayPort") ?? defaults.DisplayPort;
            var startWithWindows = ReadBool(root, "startWithWindows") ?? defaults.StartWithWindows;
            var lastFlashedFirmware = ReadNullableString(root, "lastFlashedFirmware", defaults.LastFlashedFirmware);
            var loginPromptShown = ReadBool(root, "loginPromptShown") ?? defaults.LoginPromptShown;
            var espDisplayView = ReadString(root, "espDisplayView") ?? defaults.EspDisplayView;
            var espDisplayStyle = ReadString(root, "espDisplayStyle") ?? defaults.EspDisplayStyle;
            var displayConnection = ReadString(root, "displayConnection") ?? defaults.DisplayConnection;
            var bridgePort = ReadPort(root, "bridgePort") ?? defaults.BridgePort;

            return new MiniSettings
            {
                RefreshIntervalSeconds = refreshInterval,
                DisplayPort = displayPort,
                StartWithWindows = startWithWindows,
                LastFlashedFirmware = lastFlashedFirmware,
                LoginPromptShown = loginPromptShown,
                EspDisplayView = espDisplayView,
                EspDisplayStyle = espDisplayStyle,
                DisplayConnection = displayConnection,
                BridgePort = bridgePort,
            }.Normalize();
        }
        catch (Exception)
        {
            return new MiniSettings();
        }
    }

    public bool Save(MiniSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalized = settings.Normalize();
        var json = JsonSerializer.Serialize(normalized, SerializerOptions);
        var bytes = Encoding.UTF8.GetBytes(json);
        try
        {
            _writer.WriteAsync(_filePath, bytes, CancellationToken.None).GetAwaiter().GetResult();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return false;
        }
    }

    private static int? ReadInt32(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var prop) || prop.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        if (prop.TryGetInt64(out var i64))
        {
            return (int)Math.Clamp(i64, MiniSettings.MinRefreshIntervalSeconds, MiniSettings.MaxRefreshIntervalSeconds);
        }

        if (prop.TryGetDouble(out var d) && !double.IsNaN(d))
        {
            var truncated = Math.Truncate(d);
            if (truncated <= MiniSettings.MinRefreshIntervalSeconds)
            {
                return MiniSettings.MinRefreshIntervalSeconds;
            }

            if (truncated >= MiniSettings.MaxRefreshIntervalSeconds)
            {
                return MiniSettings.MaxRefreshIntervalSeconds;
            }

            return (int)truncated;
        }

        return null;
    }

    /// <summary>A whole JSON number 1-65535, otherwise null (R-MINI-011 bridgePort).</summary>
    private static int? ReadPort(JsonElement root, string name) =>
        root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var port)
            && AIMonitorMini.Application.Display.BridgeEndpoint.IsValidPort(port)
            ? port
            : null;

    private static bool? ReadBool(JsonElement root, string name)
    {
        if (root.TryGetProperty(name, out var prop)
            && prop.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return prop.GetBoolean();
        }

        return null;
    }

    private static string? ReadString(JsonElement root, string name)
    {
        if (root.TryGetProperty(name, out var prop)
            && prop.ValueKind == JsonValueKind.String)
        {
            return prop.GetString();
        }

        return null;
    }

    private static string? ReadNullableString(JsonElement root, string name, string? fallback)
    {
        if (!root.TryGetProperty(name, out var prop))
        {
            return fallback;
        }

        return prop.ValueKind switch
        {
            JsonValueKind.String => prop.GetString(),
            JsonValueKind.Null => null,
            _ => fallback,
        };
    }
}
