using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AIMonitorMini.Application.Flashing;

public sealed partial record FirmwareVersion(int Major, int Minor, int Patch) : IComparable<FirmwareVersion>
{
    public string Tag => $"v{Major}.{Minor}.{Patch}";

    public int CompareTo(FirmwareVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var cmp = Major.CompareTo(other.Major);
        if (cmp != 0)
        {
            return cmp;
        }

        cmp = Minor.CompareTo(other.Minor);
        return cmp != 0 ? cmp : Patch.CompareTo(other.Patch);
    }

    public static bool TryParseTag(string? tag, out FirmwareVersion? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        var match = TagRegex().Match(tag.Trim());
        if (!match.Success)
        {
            return false;
        }

        if (!int.TryParse(match.Groups[1].Value, out var major) ||
            !int.TryParse(match.Groups[2].Value, out var minor) ||
            !int.TryParse(match.Groups[3].Value, out var patch))
        {
            return false;
        }

        version = new FirmwareVersion(major, minor, patch);
        return true;
    }

    [GeneratedRegex(@"^v(\d+)\.(\d+)\.(\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex TagRegex();
}

public sealed record BundledFirmware(FirmwareVersion Version, string FilePath);

public sealed record OnlineFirmwareRelease(
    FirmwareVersion Version,
    string AssetName,
    string DownloadUrl,
    long Size,
    string? Digest);

public sealed record FirmwareCatalogResult(
    OnlineFirmwareRelease? Release,
    string? ErrorMessage);

public sealed partial class FirmwareCatalog
{
    private const string ReleaseDownloadPrefix =
        "https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/";
    public const string LatestReleaseUrl =
        "https://api.github.com/repos/epinephrinerx/AIMonitor-ESP32/releases/latest";

    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient _httpClient;
    private readonly TimeSpan _timeout;

    public FirmwareCatalog(HttpClient httpClient, TimeSpan? timeout = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _timeout = timeout ?? RequestTimeout;
    }

    public static BundledFirmware? GetBundledFirmware(string installDirectory)
    {
        if (string.IsNullOrWhiteSpace(installDirectory))
        {
            return null;
        }

        var firmwareDir = Path.Combine(installDirectory, "firmware");
        if (!Directory.Exists(firmwareDir))
        {
            return null;
        }

        foreach (var file in Directory.EnumerateFiles(firmwareDir, "aimonitor-cyd-v*.bin"))
        {
            var fileName = Path.GetFileName(file);
            var match = BundledFileRegex().Match(fileName);
            if (!match.Success)
            {
                continue;
            }

            if (int.TryParse(match.Groups[1].Value, out var major) &&
                int.TryParse(match.Groups[2].Value, out var minor) &&
                int.TryParse(match.Groups[3].Value, out var patch))
            {
                return new BundledFirmware(new FirmwareVersion(major, minor, patch), file);
            }
        }

        return null;
    }

    public async Task<FirmwareCatalogResult> CheckOnlineAsync(
        string appVersion,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(_timeout);

            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl);
            request.Headers.UserAgent.ParseAdd($"AIMonitorMini/{appVersion}");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using var response = await _httpClient.SendAsync(request, cts.Token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                return new FirmwareCatalogResult(null, "GitHub rate limit reached. Try again later.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return new FirmwareCatalogResult(
                    null,
                    $"Could not check online: HTTP {(int)response.StatusCode}");
            }

            var json = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            return ParseReleaseJson(json);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new FirmwareCatalogResult(null, "Could not check online: Request timed out");
        }
        catch (Exception ex)
        {
            return new FirmwareCatalogResult(null, $"Could not check online: {ex.Message}");
        }
    }

    internal static FirmwareCatalogResult ParseReleaseJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("prerelease", out var prereleaseProp) &&
                prereleaseProp.ValueKind == JsonValueKind.True)
            {
                return new FirmwareCatalogResult(null, "Latest release has no firmware file");
            }

            if (!root.TryGetProperty("tag_name", out var tagProp) ||
                tagProp.ValueKind != JsonValueKind.String)
            {
                return new FirmwareCatalogResult(null, "Latest release has no firmware file");
            }

            var tagName = tagProp.GetString();
            if (string.IsNullOrEmpty(tagName) ||
                tagName.Any(char.IsWhiteSpace) ||
                !FirmwareVersion.TryParseTag(tagName, out var version) ||
                version is null)
            {
                return new FirmwareCatalogResult(null, "Latest release has no firmware file");
            }

            var expectedAssetName = $"aimonitor-cyd-{tagName}.bin";
            if (!root.TryGetProperty("assets", out var assetsProp) ||
                assetsProp.ValueKind != JsonValueKind.Array)
            {
                return new FirmwareCatalogResult(null, "Latest release has no firmware file");
            }

            foreach (var asset in assetsProp.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nameProp) && nameProp.ValueKind == JsonValueKind.String
                    ? nameProp.GetString()
                    : null;
                if (!string.Equals(name, expectedAssetName, StringComparison.Ordinal))
                {
                    continue;
                }

                var downloadUrl = asset.TryGetProperty("browser_download_url", out var urlProp) &&
                                  urlProp.ValueKind == JsonValueKind.String
                    ? urlProp.GetString()
                    : null;
                if (!FirmwareDownloader.IsAllowedDownloadUrl(downloadUrl))
                {
                    continue;
                }

                var size = asset.TryGetProperty("size", out var sizeProp) && sizeProp.TryGetInt64(out var s)
                    ? s
                    : 0L;
                var digest = asset.TryGetProperty("digest", out var digestProp) &&
                             digestProp.ValueKind == JsonValueKind.String
                    ? digestProp.GetString()
                    : null;

                return new FirmwareCatalogResult(
                    new OnlineFirmwareRelease(version, name!, downloadUrl!, size, digest),
                    null);
            }

            return new FirmwareCatalogResult(null, "Latest release has no firmware file");
        }
        catch (JsonException)
        {
            return new FirmwareCatalogResult(null, "Could not check online: Invalid response");
        }
    }

    [GeneratedRegex(@"^aimonitor-cyd-v(\d+)\.(\d+)\.(\d+)\.bin$", RegexOptions.CultureInvariant)]
    private static partial Regex BundledFileRegex();
}
