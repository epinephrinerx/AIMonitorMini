using System.Net;

namespace AIMonitorMini.Application.Tests.Spec.Flashing;

/// <summary>SPEC F4, K15, K6 (R-MINI-002 criteria 7 and 9).</summary>
public sealed class FirmwareCatalogTests : IDisposable
{
    private const string Digest = "sha256:c4acd0599f1f820c3d7f9a1e3215d8b4cceba50030d57261e31878d1f6c03667";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aimm-cat-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) { Directory.Delete(_dir, true); }
    }

    private static string Url(string tag) => FlashApi.DownloadPrefix + tag + "/aimonitor-cyd-" + tag + ".bin";

    private static string ReleaseJson(string tag, string assetName, bool prerelease = false, string? digestJson = null, long size = 1234, string? urlOverride = null) =>
        "{\"tag_name\":\"" + tag + "\",\"prerelease\":" + (prerelease ? "true" : "false") + ",\"draft\":false,\"assets\":["
        + "{\"name\":\"notes.txt\",\"size\":5,\"digest\":null,\"browser_download_url\":\"" + FlashApi.DownloadPrefix + tag + "/notes.txt\"},"
        + "{\"name\":\"" + assetName + "\",\"size\":" + size + ",\"digest\":" + (digestJson ?? "\"" + Digest + "\"")
        + ",\"browser_download_url\":\"" + (urlOverride ?? FlashApi.DownloadPrefix + tag + "/" + assetName) + "\"}]}";

    private static (FakeHandler Handler, HttpClient Http) Client(Func<HttpRequestMessage, HttpResponseMessage> f)
    {
        var handler = new FakeHandler(f);
        return (handler, new HttpClient(handler));
    }

    [Fact]
    public async Task Matching_release_is_returned() // SPEC F4/K15
    {
        var (_, http) = Client(_ => FakeHandler.Json(ReleaseJson("v0.3.0", "aimonitor-cyd-v0.3.0.bin")));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(error);
        Assert.NotNull(fw);
        Assert.Equal("v0.3.0", fw!.Version.Tag);
        Assert.Equal("aimonitor-cyd-v0.3.0.bin", fw.AssetName);
        Assert.Equal(Url("v0.3.0"), fw.DownloadUrl);
        Assert.Equal(Digest, fw.Digest);
        Assert.Equal(1234, fw.Size);
    }

    [Fact]
    public async Task Null_digest_is_carried_through() // SPEC F5: rejection happens at download, not at check
    {
        var (_, http) = Client(_ => FakeHandler.Json(ReleaseJson("v0.3.0", "aimonitor-cyd-v0.3.0.bin", digestJson: "null")));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(error);
        Assert.Null(fw!.Digest);
    }

    [Theory]
    [InlineData("v0.3.0", "aimonitor-cyd-v0.2.0.bin")] // asset of another tag
    [InlineData("v0.3.0", "aimonitor-cyd-v0.3.0.bin.zip")]
    [InlineData("v0.3.0", "AIMonitor-CYD-v0.3.0.bin")] // exact (case-sensitive) name
    [InlineData("v0.3.0", "aimonitor-cyd-0.3.0.bin")]
    [InlineData("v0.3.0", "firmware.bin")]
    [InlineData("v0.3", "aimonitor-cyd-v0.3.bin")] // tag not vN.N.N
    [InlineData("0.3.0", "aimonitor-cyd-0.3.0.bin")] // tag without v
    [InlineData("v0.3.0-rc1", "aimonitor-cyd-v0.3.0-rc1.bin")] // tag with suffix
    public async Task No_exact_firmware_asset_is_an_error(string tag, string asset) // SPEC K15
    {
        var (_, http) = Client(_ => FakeHandler.Json(ReleaseJson(tag, asset)));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(fw);
        Assert.Contains(FlashApi.NoFirmwareFileText, error);
    }

    [Theory]
    [InlineData("https://evil.example/aimonitor-cyd-v0.3.0.bin")]
    [InlineData("http://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/v0.3.0/aimonitor-cyd-v0.3.0.bin")]
    [InlineData("https://github.com/other/AIMonitor-ESP32/releases/download/v0.3.0/aimonitor-cyd-v0.3.0.bin")]
    [InlineData("https://github.com.evil.example/epinephrinerx/AIMonitor-ESP32/releases/download/v0.3.0/aimonitor-cyd-v0.3.0.bin")]
    public async Task Download_url_outside_k6_prefix_is_no_firmware_file(string url) // SPEC K24.3 / K6
    {
        var (_, http) = Client(_ => FakeHandler.Json(ReleaseJson("v0.3.0", "aimonitor-cyd-v0.3.0.bin", urlOverride: url)));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(fw);
        Assert.Contains(FlashApi.NoFirmwareFileText, error);
    }

    [Fact]
    public async Task Release_without_assets_is_no_firmware_file() // SPEC F4
    {
        var (_, http) = Client(_ => FakeHandler.Json("{\"tag_name\":\"v0.3.0\",\"prerelease\":false,\"assets\":[]}"));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(fw);
        Assert.Contains(FlashApi.NoFirmwareFileText, error);
    }

    [Fact]
    public async Task Prerelease_is_ignored() // SPEC F4 + K24.3: prerelease=true does not count
    {
        var (_, http) = Client(_ => FakeHandler.Json(ReleaseJson("v0.9.0", "aimonitor-cyd-v0.9.0.bin", prerelease: true)));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(fw);
        Assert.Contains(FlashApi.NoFirmwareFileText, error); // K24.3
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData((HttpStatusCode)429)]
    public async Task Rate_limit_statuses(HttpStatusCode code) // SPEC F4 / R-MINI-002 criterion 9
    {
        var (_, http) = Client(_ => FakeHandler.Json("{\"message\":\"API rate limit exceeded\"}", code));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(fw);
        Assert.Equal(FlashApi.RateLimitText, error);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task Other_http_errors_are_could_not_check(HttpStatusCode code) // SPEC F4
    {
        var (_, http) = Client(_ => FakeHandler.Json("{}", code));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(fw);
        Assert.StartsWith(FlashApi.CouldNotCheckPrefix, error);
        Assert.True(error!.Length > FlashApi.CouldNotCheckPrefix.Length + 1);
    }

    [Fact]
    public async Task Network_error_is_could_not_check() // SPEC F4 "ไม่มีเน็ต"
    {
        var (_, http) = Client(_ => throw new HttpRequestException("No such host is known."));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(fw);
        Assert.StartsWith(FlashApi.CouldNotCheckPrefix, error);
        Assert.Contains("No such host", error);
    }

    [Fact]
    public async Task Timeout_is_could_not_check() // SPEC F4 timeout 10 s surfaces as TaskCanceledException from HttpClient
    {
        var (_, http) = Client(_ => throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 10 seconds elapsing."));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(fw);
        Assert.StartsWith(FlashApi.CouldNotCheckPrefix, error);
    }

    [Fact]
    public async Task Malformed_json_is_could_not_check_not_a_crash() // SPEC F4 "อื่น ๆ"
    {
        var (_, http) = Client(_ => FakeHandler.Json("<html>nope</html>"));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(fw);
        Assert.StartsWith(FlashApi.CouldNotCheckPrefix, error);
    }

    [Fact]
    public async Task Request_shape_k6() // SPEC F4 / K6
    {
        var (handler, http) = Client(_ => FakeHandler.Json(ReleaseJson("v0.3.0", "aimonitor-cyd-v0.3.0.bin")));
        await FlashApi.Check(FlashApi.Catalog(http), "1.2.3");

        var req = Assert.Single(handler.Requests); // only one URL requested
        Assert.Equal(HttpMethod.Get, req.Method);
        Assert.Equal(FlashApi.ReleaseUrl, req.Uri);
        Assert.Equal("AIMonitorMini/1.2.3", req.Headers["User-Agent"]);
        Assert.Equal("application/vnd.github+json", req.Headers["Accept"]);
        Assert.DoesNotContain("Authorization", req.Headers.Keys, StringComparer.OrdinalIgnoreCase);
        // K6: only User-Agent and Accept are sent
        Assert.All(req.Headers.Keys, k => Assert.Contains(k, new[] { "User-Agent", "Accept" }, StringComparer.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("v0.10.0", "v0.9.9", 1)] // SPEC F4: numeric, not lexical
    [InlineData("v0.9.9", "v0.10.0", -1)]
    [InlineData("v1.0.0", "v0.99.99", 1)]
    [InlineData("v0.2.1", "v0.2.0", 1)]
    [InlineData("v0.2.0", "v0.2.0", 0)]
    [InlineData("v0.2.0", "v0.2.10", -1)]
    public void Semver_compare(string a, string b, int sign)
    {
        Assert.Equal(sign, Math.Sign(FlashApi.Compare(a, b)));
    }

    [Fact]
    public void Bundled_version_comes_from_file_name() // SPEC F4 bundled
    {
        var fwDir = Path.Combine(_dir, "firmware"); // <install>irmwareimonitor-cyd-v<semver>.bin
        Directory.CreateDirectory(fwDir);
        File.WriteAllBytes(Path.Combine(fwDir, "aimonitor-cyd-v0.2.0.bin"), [1, 2, 3]);
        var b = FlashApi.Bundled(_dir);
        Assert.NotNull(b);
        Assert.Equal("v0.2.0", b!.Value.Tag);
        Assert.Equal(Path.Combine(fwDir, "aimonitor-cyd-v0.2.0.bin"), b.Value.Path);
    }

    [Fact]
    public void Bundled_ignores_non_matching_files_and_missing_dir() // SPEC F4 regex ^aimonitor-cyd-v(\d+)\.(\d+)\.(\d+)\.bin$
    {
        Assert.Null(FlashApi.Bundled(_dir)); // directory does not exist
        var fwDir = Path.Combine(_dir, "firmware");
        Directory.CreateDirectory(fwDir);
        File.WriteAllBytes(Path.Combine(fwDir, "aimonitor-cyd-v0.2.bin"), [1]);
        File.WriteAllBytes(Path.Combine(fwDir, "other.bin"), [1]);
        File.WriteAllBytes(Path.Combine(fwDir, "aimonitor-cyd-v0.2.0.bin.part"), [1]);
        Assert.Null(FlashApi.Bundled(_dir));
    }

    [Theory]
    [InlineData("https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/../../../evil/x.bin")]
    [InlineData("https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/%2e%2e/%2e%2e/%2e%2e/evil/x.bin")]
    [InlineData("https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/%2E%2E/evil/x.bin")]
    [InlineData("https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/v0.3.0/../../../../evil/x.bin")]
    public async Task Dot_segment_urls_are_no_firmware_file(string url) // SPEC K35.4: prefix checked on normalized AbsoluteUri
    {
        var (_, http) = Client(_ => FakeHandler.Json(ReleaseJson("v0.3.0", "aimonitor-cyd-v0.3.0.bin", urlOverride: url)));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(fw);
        Assert.Contains(FlashApi.NoFirmwareFileText, error);
    }

    [Fact]
    public async Task Leading_zero_tag_requires_literal_asset_name() // SPEC K35.9
    {
        var (_, ok) = Client(_ => FakeHandler.Json(ReleaseJson("v0.02.0", "aimonitor-cyd-v0.02.0.bin")));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(ok));
        Assert.Null(error);
        Assert.Equal("aimonitor-cyd-v0.02.0.bin", fw!.AssetName);

        // normalised name does not equal the literal tag
        var (_, bad) = Client(_ => FakeHandler.Json(ReleaseJson("v0.02.0", "aimonitor-cyd-v0.2.0.bin")));
        var (fw2, error2) = await FlashApi.Check(FlashApi.Catalog(bad));
        Assert.Null(fw2);
        Assert.Contains(FlashApi.NoFirmwareFileText, error2);

        var (_, bad2) = Client(_ => FakeHandler.Json(ReleaseJson("v0.2.0", "aimonitor-cyd-v0.02.0.bin")));
        var (fw3, error3) = await FlashApi.Check(FlashApi.Catalog(bad2));
        Assert.Null(fw3);
        Assert.Contains(FlashApi.NoFirmwareFileText, error3);
    }

    [Theory]
    [InlineData(" v0.3.0")]
    [InlineData("v0.3.0 ")]
    [InlineData("v0.3.0\n")]
    [InlineData("v0. 3.0")]
    public async Task Tag_with_whitespace_is_no_firmware_file(string tag) // SPEC K35.9: even when the asset name equals the literal tag
    {
        var tagJson = System.Text.Json.JsonSerializer.Serialize(tag);
        var nameJson = System.Text.Json.JsonSerializer.Serialize("aimonitor-cyd-" + tag + ".bin");
        var json = "{\"tag_name\":" + tagJson + ",\"prerelease\":false,\"assets\":[{\"name\":" + nameJson + ",\"size\":1,\"digest\":null,\"browser_download_url\":\""
            + FlashApi.DownloadPrefix + "v0.3.0/aimonitor-cyd-v0.3.0.bin\"}]}";
        var (_, http) = Client(_ => FakeHandler.Json(json));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(fw);
        Assert.Contains(FlashApi.NoFirmwareFileText, error);
    }

    [Theory]
    [InlineData("5")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("{\"a\":1}")]
    [InlineData("[\"v0.3.0\"]")]
    public async Task Non_string_tag_name_is_no_firmware_file(string tagJson) // SPEC K35.9
    {
        var json = "{\"tag_name\":" + tagJson + ",\"prerelease\":false,\"assets\":[{\"name\":\"aimonitor-cyd-v0.3.0.bin\",\"size\":1,\"digest\":null,\"browser_download_url\":\""
            + FlashApi.DownloadPrefix + "v0.3.0/aimonitor-cyd-v0.3.0.bin\"}]}";
        var (_, http) = Client(_ => FakeHandler.Json(json));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(fw);
        Assert.Contains(FlashApi.NoFirmwareFileText, error);
    }

    [Fact]
    public async Task Missing_tag_name_is_no_firmware_file() // SPEC K35.9
    {
        var (_, http) = Client(_ => FakeHandler.Json("{\"prerelease\":false,\"assets\":[]}"));
        var (fw, error) = await FlashApi.Check(FlashApi.Catalog(http));
        Assert.Null(fw);
        Assert.Contains(FlashApi.NoFirmwareFileText, error);
    }

    [Fact(Timeout = 30000)]
    public async Task Constructor_timeout_ends_a_slow_request_with_could_not_check() // SPEC K38.4 (default 10 s)
    {
        var http = new HttpClient(new DelayHandler(TimeSpan.FromSeconds(20), () => FakeHandler.Json(ReleaseJson("v0.3.0", "aimonitor-cyd-v0.3.0.bin"))));
        var catalog = FlashApi.CatalogWithTimeout(http, TimeSpan.FromMilliseconds(50));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var (fw, error) = await FlashApi.Check(catalog); // caller token is never cancelled
        Assert.Null(fw);
        Assert.StartsWith(FlashApi.CouldNotCheckPrefix, error);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10));
    }
}
