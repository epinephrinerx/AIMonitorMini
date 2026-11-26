using AIMonitorMini.Application.Flashing;
using System.Net;

namespace AIMonitorMini.Application.Tests.Spec.Flashing;

/// <summary>SPEC F5, K15, K6 (R-MINI-002 criterion 8).</summary>
public sealed class FirmwareDownloaderTests : IDisposable
{
    // Oracle: printf 'AIMonitorMini-firmware-fixture-v1' | sha256sum
    private static readonly byte[] Good = "AIMonitorMini-firmware-fixture-v1"u8.ToArray();
    private const string GoodHash = "c4acd0599f1f820c3d7f9a1e3215d8b4cceba50030d57261e31878d1f6c03667";

    // Oracle: printf 'AIMonitorMini-firmware-fixture-TAMPERED' | sha256sum
    private static readonly byte[] Bad = "AIMonitorMini-firmware-fixture-TAMPERED"u8.ToArray();
    private const string BadHash = "987db584f4d43a6f84d41138463c9fb046962e77c30fe1cdfaecfa97e1e5faa9";

    private const string Asset = "aimonitor-cyd-v0.3.0.bin";
    private static readonly string Url = FlashApi.DownloadPrefix + "v0.3.0/" + Asset;

    private readonly string _cache = Path.Combine(Path.GetTempPath(), "aimm-dl-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_cache)) { Directory.Delete(_cache, true); }
    }

    private string Final => Path.Combine(_cache, Asset);

    private static OnlineFirmwareRelease Rel(string? digest, long size = 33, string url = "") =>
        FlashApi.Release("v0.3.0", Asset, url.Length == 0 ? Url : url, digest, size);

    private static (FakeHandler, HttpClient) Client(Func<HttpRequestMessage, HttpResponseMessage> f)
    {
        var h = new FakeHandler(f);
        return (h, new HttpClient(h));
    }

    private void AssertNoFilesLeft()
    {
        var files = Directory.Exists(_cache) ? Directory.GetFiles(_cache) : [];
        Assert.Empty(files); // neither the final file nor a .part
    }

    [Fact]
    public async Task Matching_digest_downloads_to_cache_without_part_file() // SPEC F5
    {
        var (h, http) = Client(_ => FakeHandler.Bytes(Good));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash));
        Assert.Null(error);
        Assert.Equal(Final, path);
        Assert.Equal(Good, File.ReadAllBytes(Final));
        Assert.Equal([Final], Directory.GetFiles(_cache)); // .part renamed away
        var req = Assert.Single(h.Requests);
        Assert.Equal(Url, req.Uri);
        Assert.DoesNotContain("Authorization", req.Headers.Keys, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Digest_hex_compared_case_insensitively() // SPEC F5
    {
        var (_, http) = Client(_ => FakeHandler.Bytes(Good));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash.ToUpperInvariant()));
        Assert.Null(error);
        Assert.Equal(Final, path);
    }

    [Fact]
    public async Task Mismatch_deletes_file_and_rejects() // SPEC F5
    {
        var (_, http) = Client(_ => FakeHandler.Bytes(Bad));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash));
        Assert.Null(path);
        Assert.Contains(FlashApi.IntegrityText, error);
        AssertNoFilesLeft();
    }

    [Fact]
    public async Task Missing_digest_is_rejected() // SPEC F5
    {
        var (_, http) = Client(_ => FakeHandler.Bytes(Good));
        var (path, error) = await FlashApi.Download(http, _cache, Rel(null));
        Assert.Null(path);
        Assert.Contains(FlashApi.NoChecksumText, error);
        AssertNoFilesLeft();
    }

    [Fact]
    public async Task Missing_digest_rejects_even_when_cached_file_exists() // SPEC F5/K15: no digest => never flash
    {
        Directory.CreateDirectory(_cache);
        File.WriteAllBytes(Final, Good);
        var (h, http) = Client(_ => FakeHandler.Bytes(Good));
        var (path, error) = await FlashApi.Download(http, _cache, Rel(null));
        Assert.Null(path);
        Assert.Contains(FlashApi.NoChecksumText, error);
    }

    [Theory]
    [InlineData("md5:d41d8cd98f00b204e9800998ecf8427e")]
    [InlineData("sha256:c4acd0599f1f820c3d7f9a1e3215d8b4cceba50030d57261e31878d1f6c0366")] // 63 hex
    [InlineData("sha256:zzzzd0599f1f820c3d7f9a1e3215d8b4cceba50030d57261e31878d1f6c03667")] // non-hex
    [InlineData("c4acd0599f1f820c3d7f9a1e3215d8b4cceba50030d57261e31878d1f6c03667")] // no prefix
    [InlineData("")]
    [InlineData("SHA256:c4acd0599f1f820c3d7f9a1e3215d8b4cceba50030d57261e31878d1f6c03667")] // K35.10 prefix is lowercase
    [InlineData("Sha256:c4acd0599f1f820c3d7f9a1e3215d8b4cceba50030d57261e31878d1f6c03667")]
    [InlineData(" sha256:c4acd0599f1f820c3d7f9a1e3215d8b4cceba50030d57261e31878d1f6c03667")] // K35.10 no trim
    [InlineData("sha256:c4acd0599f1f820c3d7f9a1e3215d8b4cceba50030d57261e31878d1f6c03667 ")]
    [InlineData("sha256:c4acd0599f1f820c3d7f9a1e3215d8b4cceba50030d57261e31878d1f6c03667\n")]
    [InlineData("sha256:c4acd0599f1f820c3d7f9a1e3215d8b4cceba50030d57261e31878d1f6c036670")] // 65 hex
    public async Task Malformed_digest_is_rejected_and_nothing_kept(string digest) // SPEC F5 + K24.4: must be sha256:<64 hex>
    {
        var (_, http) = Client(_ => FakeHandler.Bytes(Good));
        var (path, error) = await FlashApi.Download(http, _cache, Rel(digest));
        Assert.Null(path);
        Assert.Contains(FlashApi.NoChecksumText, error); // K24.4
        AssertNoFilesLeft();
    }

    [Fact]
    public async Task Declared_size_over_8MB_is_refused_before_flashing() // SPEC K15
    {
        var (_, http) = Client(_ => FakeHandler.Bytes(Good));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash, size: 9_000_000));
        Assert.Null(path);
        Assert.Equal(FlashApi.TooLargeText, error);
        AssertNoFilesLeft();
    }

    [Fact]
    public async Task Streamed_over_8MB_stops_and_removes_part() // SPEC K15 "หรือสตรีมเกิน 8 MB"
    {
        var big = new byte[9_000_000];
        // Declared size lies (small); the stream is larger than 8 MB.
        var (_, http) = Client(_ => FakeHandler.Bytes(big));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash, size: 33));
        Assert.Null(path);
        Assert.Equal(FlashApi.TooLargeText, error);
        AssertNoFilesLeft();
    }

    // Oracle: head -c 8388608 /dev/zero | sha256sum
    private const string ZeroMbHash = "2daeb1f36095b44b318410b3f4e8b5d989dcc7bb023d1426c492dab0a3053e74";

    [Fact]
    public async Task Exactly_8MB_is_accepted() // SPEC K24.2: 8,388,608 bytes equal is OK
    {
        var exact = new byte[8_388_608];
        var (_, http) = Client(_ => FakeHandler.Bytes(exact));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + ZeroMbHash, size: 8_388_608));
        Assert.Null(error);
        Assert.Equal(Final, path);
        Assert.Equal(8_388_608, new FileInfo(Final).Length);
    }

    [Fact]
    public async Task Declared_8MB_plus_one_is_refused() // SPEC K24.2
    {
        var (_, http) = Client(_ => FakeHandler.Bytes(Good));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash, size: 8_388_609));
        Assert.Null(path);
        Assert.Equal(FlashApi.TooLargeText, error);
        AssertNoFilesLeft();
    }

    [Fact]
    public async Task Streamed_8MB_plus_one_is_refused() // SPEC K24.2
    {
        var (_, http) = Client(_ => FakeHandler.Bytes(new byte[8_388_609]));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + ZeroMbHash, size: 33));
        Assert.Null(path);
        Assert.Equal(FlashApi.TooLargeText, error);
        AssertNoFilesLeft();
    }

    [Fact]
    public async Task Interrupted_download_removes_part() // SPEC K15
    {
        var (_, http) = Client(_ => FakeHandler.Broken(Good[..10]));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash));
        Assert.Null(path);
        Assert.StartsWith(FlashApi.DownloadFailedPrefix, error);
        AssertNoFilesLeft();
    }

    [Fact]
    public async Task Http_error_is_download_failed() // SPEC K15
    {
        var (_, http) = Client(_ => FakeHandler.Bytes([], HttpStatusCode.NotFound));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash));
        Assert.Null(path);
        Assert.StartsWith(FlashApi.DownloadFailedPrefix, error);
        AssertNoFilesLeft();
    }

    [Fact]
    public async Task Network_exception_is_download_failed() // SPEC K15
    {
        var (_, http) = Client(_ => throw new HttpRequestException("No such host is known."));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash));
        Assert.Null(path);
        Assert.StartsWith(FlashApi.DownloadFailedPrefix, error);
        AssertNoFilesLeft();
    }

    [Fact]
    public async Task Valid_cached_file_is_reverified_and_not_redownloaded() // SPEC K15
    {
        Directory.CreateDirectory(_cache);
        File.WriteAllBytes(Final, Good);
        var (h, http) = Client(_ => FakeHandler.Bytes(Good));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash));
        Assert.Null(error);
        Assert.Equal(Final, path);
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Corrupt_cached_file_is_redownloaded() // SPEC K15: mismatch => delete + download again
    {
        Directory.CreateDirectory(_cache);
        File.WriteAllBytes(Final, Bad);
        var (h, http) = Client(_ => FakeHandler.Bytes(Good));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash));
        Assert.Null(error);
        Assert.Equal(Good, File.ReadAllBytes(path!));
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task Cache_checked_against_current_digest_every_time() // SPEC K15 "ทุกครั้ง"
    {
        var (h, http) = Client(_ => FakeHandler.Bytes(Good));
        var first = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash));
        Assert.Null(first.Error);
        Assert.Single(h.Requests);

        File.WriteAllBytes(Final, Bad); // tamper between runs
        var second = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash));
        Assert.Null(second.Error);
        Assert.Equal(Good, File.ReadAllBytes(Final));
        Assert.Equal(2, h.Requests.Count);

        // GitHub now publishes a different digest for the same name: cached bytes no longer match, and the
        // fresh download does not match either => rejected and removed.
        var third = await FlashApi.Download(http, _cache, Rel("sha256:" + BadHash));
        Assert.Null(third.FilePath);
        Assert.Contains(FlashApi.IntegrityText, third.Error);
        AssertNoFilesLeft();
    }

    [Theory]
    [InlineData("https://evil.example/aimonitor-cyd-v0.3.0.bin")]
    [InlineData("http://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/v0.3.0/aimonitor-cyd-v0.3.0.bin")]
    [InlineData("https://github.com/other/AIMonitor-ESP32/releases/download/v0.3.0/aimonitor-cyd-v0.3.0.bin")]
    [InlineData("https://github.com/epinephrinerx/AIMonitor-ESP32/releases/latest/aimonitor-cyd-v0.3.0.bin")]
    [InlineData("https://github.com.evil.example/epinephrinerx/AIMonitor-ESP32/releases/download/v0.3.0/aimonitor-cyd-v0.3.0.bin")]
    public async Task Url_outside_k6_prefix_is_refused_without_a_request(string url) // SPEC K6
    {
        var (h, http) = Client(_ => FakeHandler.Bytes(Good));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash, url: url));
        Assert.Null(path);
        Assert.False(string.IsNullOrWhiteSpace(error));
        Assert.Empty(h.Requests);
        AssertNoFilesLeft();
    }

    [Theory]
    [InlineData("https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/../../../evil/x.bin")]
    [InlineData("https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/%2e%2e/%2e%2e/%2e%2e/evil/x.bin")]
    [InlineData("https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/v0.3.0/../../../../evil/x.bin")]
    public async Task Dot_segment_urls_are_refused_without_a_request(string url) // SPEC K35.4
    {
        var (h, http) = Client(_ => FakeHandler.Bytes(Good));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash, url: url));
        Assert.Null(path);
        Assert.False(string.IsNullOrWhiteSpace(error));
        Assert.Empty(h.Requests);
        AssertNoFilesLeft();
    }

    [Fact]
    public async Task Http_client_timeout_without_caller_cancel_is_a_failure_result() // SPEC K35.5
    {
        var (_, http) = Client(_ => throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash));
        Assert.Null(path);
        Assert.StartsWith(FlashApi.DownloadFailedPrefix, error);
        AssertNoFilesLeft();
    }

    [Fact]
    public async Task Caller_cancel_still_throws() // SPEC K35.5: only the caller's cancel may throw
    {
        using var cts = new CancellationTokenSource();
        var (_, http) = Client(_ =>
        {
            cts.Cancel();
            throw new TaskCanceledException("canceled", null, cts.Token);
        });
        var fw = Rel("sha256:" + GoodHash);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await new FirmwareDownloader(http, _cache).DownloadAsync(fw, "1.2.3", cts.Token));
    }

    [Fact]
    public async Task Cache_directory_that_is_a_file_is_a_failure_result() // SPEC K35.5 IO of cache folder
    {
        var blocker = _cache + "-blocker";
        File.WriteAllBytes(blocker, [1]);
        try
        {
            var (_, http) = Client(_ => FakeHandler.Bytes(Good));
            var (path, error) = await FlashApi.Download(http, blocker, Rel("sha256:" + GoodHash));
            Assert.Null(path);
            Assert.StartsWith(FlashApi.DownloadFailedPrefix, error);
        }
        finally
        {
            File.Delete(blocker);
        }
    }

    [Fact]
    public async Task Locked_cached_file_is_a_failure_result_not_an_exception() // SPEC K35.5 IO of cache file
    {
        Directory.CreateDirectory(_cache);
        File.WriteAllBytes(Final, Good);
        using var hold = new FileStream(Final, FileMode.Open, FileAccess.Read, FileShare.None);
        var (_, http) = Client(_ => FakeHandler.Bytes(Good));
        var (path, error) = await FlashApi.Download(http, _cache, Rel("sha256:" + GoodHash));
        Assert.Null(path);
        Assert.StartsWith(FlashApi.DownloadFailedPrefix, error);
    }

    [Fact(Timeout = 30000)]
    public async Task Constructor_timeout_ends_a_stalled_body_with_download_failed() // SPEC K38.4 / K35.5 (default 120 s)
    {
        var http = new HttpClient(new DelayHandler(TimeSpan.Zero,
            () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new HangingStream()) }));
        var d = FlashApi.DownloaderWithTimeout(http, _cache, TimeSpan.FromMilliseconds(50));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = await d.DownloadAsync(Rel("sha256:" + GoodHash), "1.2.3", CancellationToken.None); // caller not cancelled
        Assert.Null(r.FilePath);
        Assert.StartsWith(FlashApi.DownloadFailedPrefix, r.ErrorMessage);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10));
        AssertNoFilesLeft();
    }

    [Fact(Timeout = 30000)]
    public async Task Constructor_timeout_ends_a_slow_response_with_download_failed() // SPEC K38.4
    {
        var http = new HttpClient(new DelayHandler(TimeSpan.FromSeconds(20), () => FakeHandler.Bytes(Good)));
        var d = FlashApi.DownloaderWithTimeout(http, _cache, TimeSpan.FromMilliseconds(50));
        var r = await d.DownloadAsync(Rel("sha256:" + GoodHash), "1.2.3", CancellationToken.None);
        Assert.Null(r.FilePath);
        Assert.StartsWith(FlashApi.DownloadFailedPrefix, r.ErrorMessage);
        AssertNoFilesLeft();
    }
}
