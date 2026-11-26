using System.Net;
using System.Text;
using AIMonitorMini.Application.Flashing;

namespace AIMonitorMini.Application.Tests.Spec.Flashing;

/// <summary>
/// Single adapter over the ASSUMED production API of phase P4. Names below are the most natural reading of
/// SPEC_MINI.md section 5.4 and K21; when WO1 picks different names only this file (and the fake interface
/// implementations in FlashingFakes.cs) should need to change.
/// </summary>
internal static class FlashApi
{
    // ---- Spec literals (copied from the spec, never from production constants) ----
    public const string NoBoardText = "No ESP32 board found. Check the USB cable and the CH340/CP210x driver."; // SPEC F1
    public const string MultipleBoardsText = "More than one possible board found. Check the port."; // SPEC K13
    public const string SuspendFailedText = "Could not pause the display feed."; // SPEC K5.1
    public const string MissingText = "esptool.exe is missing. Reinstall AIMonitor Mini."; // SPEC K14
    public const string StartFailedText = "Could not start esptool."; // SPEC K14
    public const string TimedOutText = "Flashing timed out after 180 s."; // SPEC K14
    public const string PortBusyText = "The port is in use by another program. Close it and try again."; // SPEC K14
    public const string NoReplyText = "Flashed, but the board did not answer. Unplug and replug it."; // SPEC K14
    public const string NoFirmwareFileText = "Latest release has no firmware file"; // SPEC F4/K15
    public const string RateLimitText = "GitHub rate limit reached. Try again later."; // SPEC F4
    public const string CouldNotCheckPrefix = "Could not check online:"; // SPEC F4
    public const string IntegrityText = "Downloaded firmware failed the integrity check"; // SPEC F5
    public const string NoChecksumText = "Release has no checksum; not flashing"; // SPEC F5
    public const string TooLargeText = "Firmware file is too large; not flashing."; // SPEC K15
    public const string DownloadFailedPrefix = "Download failed:"; // SPEC K15
    public const string ReleaseUrl = "https://api.github.com/repos/epinephrinerx/AIMonitor-ESP32/releases/latest"; // SPEC F4/K6
    public const string DownloadPrefix = "https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/"; // SPEC K6

    // ---- F1 ----
    public static IReadOnlyList<BoardPort> Classify(params (string Name, string DeviceId)[] entries) =>
        BoardPortClassifier.Classify(entries.Select(e => new PnpPortEntry(e.Name, e.DeviceId)).ToList());

    public static BoardPort? DefaultPort(IReadOnlyList<BoardPort> ports) => BoardPortClassifier.GetDefault(ports);
    public static string? Message(IReadOnlyList<BoardPort> ports) => BoardPortClassifier.GetMessage(ports);
    public static string Display(BoardPort p) => BoardPortClassifier.FormatDisplay(p);

    // ---- F2 ----
    public static string Args(string port, string bin) => EsptoolArguments.Build(port, bin);
    public static bool Progress(string line, out int percent) => EsptoolProgress.TryParse(line, out percent);

    // ---- F3 ----
    public sealed class Harness
    {
        public Timeline T { get; } = new();
        public FakeFeed Feed { get; }
        public FakeRunner Runner { get; }
        public FakeVerifyPort Port { get; }
        public FakeSettings Settings { get; } = new();

        public Harness()
        {
            Feed = new FakeFeed(T);
            Runner = new FakeRunner(T);
            Port = new FakeVerifyPort(T);
        }

        public async Task<(FlashResult Result, string Message)> FlashAsync(
            string port = "COM7", string bin = @"C:\fw\aimonitor-cyd-v0.2.0.bin", string version = "v0.2.0")
        {
            var flasher = new FirmwareFlasher(Feed, Runner, Port, Settings, T, T);
            var outcome = await flasher.FlashAsync(port, bin, version, progress: null, CancellationToken.None);
            return (outcome.Result, outcome.Message);
        }
    }

    // ---- F4 ----
    public static FirmwareCatalog Catalog(HttpClient http, string appVersion = "1.2.3") => new(http, appVersion);

    public static async Task<(OnlineFirmware? Firmware, string? Error)> Check(FirmwareCatalog c)
    {
        var r = await c.CheckOnlineAsync(CancellationToken.None);
        return (r.Firmware, r.Error);
    }

    public static int Compare(string a, string b) => FirmwareCatalog.CompareVersions(a, b);

    public static (string Tag, string Path)? Bundled(string dir)
    {
        var b = FirmwareCatalog.FindBundled(dir);
        return b is null ? null : (b.Tag, b.Path);
    }

    public static OnlineFirmware Release(string tag, string asset, string url, string? digest, long size) =>
        new(tag, asset, url, digest, size);

    // ---- F5 ----
    public static async Task<(string? FilePath, string? Error)> Download(HttpClient http, string cacheDir, OnlineFirmware fw)
    {
        var d = new FirmwareDownloader(http, cacheDir);
        var r = await d.DownloadAsync(fw, CancellationToken.None);
        return (r.FilePath, r.Error);
    }
}

// ---------------- HTTP fakes ----------------

internal sealed record SeenRequest(HttpMethod Method, string Uri, Dictionary<string, string> Headers);

internal sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<SeenRequest> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(" ", h.Value), StringComparer.OrdinalIgnoreCase);
        Requests.Add(new SeenRequest(request.Method, request.RequestUri!.ToString(), headers));
        return Task.FromResult(respond(request));
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Bytes(byte[] bytes, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new ByteArrayContent(bytes) };

    public static HttpResponseMessage Broken(byte[] prefix) =>
        new(HttpStatusCode.OK) { Content = new StreamContent(new BrokenStream(prefix)) };
}

/// <summary>Readable stream that yields a prefix and then throws, simulating a dropped connection.</summary>
internal sealed class BrokenStream(byte[] prefix) : Stream
{
    private int _pos;
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (_pos >= prefix.Length) { throw new IOException("connection reset"); }
        var n = Math.Min(count, prefix.Length - _pos);
        Array.Copy(prefix, _pos, buffer, offset, n);
        _pos += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
