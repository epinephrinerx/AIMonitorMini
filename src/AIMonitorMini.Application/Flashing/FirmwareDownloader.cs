using System.Security.Cryptography;

namespace AIMonitorMini.Application.Flashing;

public sealed record FirmwareDownloadResult(
    bool Success,
    string? FilePath,
    string? ErrorMessage);

public sealed class FirmwareDownloader
{
    public const string AllowedDownloadUrlPrefix =
        "https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/";

    public const long MaxFirmwareBytes = 8 * 1024 * 1024;

    private readonly HttpClient _httpClient;
    private readonly string _targetDirectory;

    public FirmwareDownloader(HttpClient httpClient, string targetDirectory)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _targetDirectory = string.IsNullOrWhiteSpace(targetDirectory)
            ? throw new ArgumentException("Target directory is required.", nameof(targetDirectory))
            : targetDirectory;
    }

    public static string DefaultTargetDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AIMonitorMini",
            "firmware");

    public async Task<FirmwareDownloadResult> DownloadAsync(
        OnlineFirmwareRelease release,
        string appVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(release);

        if (!TryExtractSha256(release.Digest, out var expectedHash))
        {
            return new FirmwareDownloadResult(false, null, "Release has no checksum; not flashing");
        }

        if (!release.DownloadUrl.StartsWith(AllowedDownloadUrlPrefix, StringComparison.Ordinal))
        {
            return new FirmwareDownloadResult(false, null, "Download failed: Untrusted download URL");
        }

        if (release.Size > MaxFirmwareBytes)
        {
            return new FirmwareDownloadResult(false, null, "Firmware file is too large; not flashing.");
        }

        Directory.CreateDirectory(_targetDirectory);
        var finalPath = Path.Combine(_targetDirectory, release.AssetName);
        var partPath = finalPath + ".part";

        if (File.Exists(finalPath))
        {
            var existingHash = await ComputeSha256HexAsync(finalPath, cancellationToken).ConfigureAwait(false);
            if (string.Equals(existingHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                return new FirmwareDownloadResult(true, finalPath, null);
            }

            TryDeleteFile(finalPath);
        }

        TryDeleteFile(partPath);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, release.DownloadUrl);
            request.Headers.UserAgent.ParseAdd($"AIMonitorMini/{appVersion}");

            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                return new FirmwareDownloadResult(
                    false,
                    null,
                    $"Download failed: HTTP {(int)response.StatusCode}");
            }

            if (response.Content.Headers.ContentLength is > MaxFirmwareBytes)
            {
                return new FirmwareDownloadResult(false, null, "Firmware file is too large; not flashing.");
            }

            await using (var remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var fileStream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                long totalRead = 0;
                int bytesRead;
                while ((bytesRead = await remoteStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    totalRead += bytesRead;
                    if (totalRead > MaxFirmwareBytes)
                    {
                        await fileStream.DisposeAsync().ConfigureAwait(false);
                        TryDeleteFile(partPath);
                        return new FirmwareDownloadResult(false, null, "Firmware file is too large; not flashing.");
                    }

                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken).ConfigureAwait(false);
                }
            }

            var actualHash = await ComputeSha256HexAsync(partPath, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                TryDeleteFile(partPath);
                return new FirmwareDownloadResult(false, null, "Downloaded firmware failed the integrity check");
            }

            File.Move(partPath, finalPath, overwrite: true);
            return new FirmwareDownloadResult(true, finalPath, null);
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(partPath);
            throw;
        }
        catch (Exception ex)
        {
            TryDeleteFile(partPath);
            return new FirmwareDownloadResult(false, null, $"Download failed: {ex.Message}");
        }
    }

    private static bool TryExtractSha256(string? digest, out string hex)
    {
        hex = string.Empty;
        if (string.IsNullOrWhiteSpace(digest) ||
            !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var candidate = digest["sha256:".Length..].Trim();
        if (candidate.Length != 64)
        {
            return false;
        }

        foreach (var c in candidate)
        {
            if (!Uri.IsHexDigit(c))
            {
                return false;
            }
        }

        hex = candidate;
        return true;
    }

    private static async Task<string> ComputeSha256HexAsync(string filePath, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}
