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
    /// <summary>The classified list plus the selection result, usable as the plain port list.</summary>
    public sealed class Sel(BoardPortSelectionResult r) : IReadOnlyList<BoardPort>
    {
        public BoardPort? Selected => r.SelectedPort;
        public string? Warning => r.WarningMessage;
        public int Count => r.Ports.Count;
        public BoardPort this[int index] => r.Ports[index];
        public IEnumerator<BoardPort> GetEnumerator() => r.Ports.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public static IReadOnlyList<BoardPort> Classify(params (string Name, string DeviceId)[] entries) =>
        new Sel(BoardPortClassifier.Classify(entries.Select(e => new PnpPortRecord(e.Name, e.DeviceId)).ToList()));

    public static BoardPort? DefaultPort(IReadOnlyList<BoardPort> ports) => ((Sel)ports).Selected;
    public static string? Message(IReadOnlyList<BoardPort> ports) => ((Sel)ports).Warning;
    public static string Display(BoardPort p) => p.DisplayLabel;

    // ---- F2 ----
    public static IReadOnlyList<string> Args(string port, string bin) => EsptoolArguments.Build(port, bin);
    public static bool Progress(string line, out int percent) => EsptoolProgress.TryParse(line, out percent);

    // ---- F3 ----
    public sealed class Harness
    {
        private static readonly string ExistingEsptool = MakeEsptool();

        private static string MakeEsptool()
        {
            var dir = Path.Combine(Path.GetTempPath(), "aimm-esptool-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "esptool.exe");
            File.WriteAllBytes(path, [0]); // never executed: the runner is a fake
            return path;
        }

        public Timeline T { get; } = new();
        public FakeFeed Feed { get; }
        public FakeRunner Runner { get; }
        public FakeVerifyPort Port { get; }
        public FakeSettings Settings { get; } = new();
        public string EsptoolPath { get; set; } = ExistingEsptool;
        public const string MissingEsptoolPath = @"C:\definitely
ot\here\esptool.exe";

        public Harness()
        {
            Feed = new FakeFeed(T);
            Runner = new FakeRunner(T);
            Port = new FakeVerifyPort(T);
        }

        public async Task<(FlashResult Result, string Message)> FlashAsync(
            string port = "COM7", string bin = @"C:wimonitor-cyd-v0.2.0.bin", string version = "v0.2.0",
            CancellationToken ct = default)
        {
            var flasher = new FirmwareFlasher(Feed, Runner, Port, T, T, Settings);
            var outcome = await flasher.FlashAsync(EsptoolPath, port, bin, version, null, null, ct);
            return (outcome.Result, outcome.Message);
        }
    }

    // ---- F4 ----
    public static FirmwareCatalog Catalog(HttpClient http) => new(http);

    /// <summary>K38.4 ctor with optional timeout; reflection keeps the project compiling before the parameter exists.</summary>
    public static FirmwareCatalog CatalogWithTimeout(HttpClient http, TimeSpan timeout) =>
        (FirmwareCatalog)Activator.CreateInstance(typeof(FirmwareCatalog), http, (TimeSpan?)timeout)!;

    public static FirmwareDownloader DownloaderWithTimeout(HttpClient http, string dir, TimeSpan timeout) =>
        (FirmwareDownloader)Activator.CreateInstance(typeof(FirmwareDownloader), http, dir, (TimeSpan?)timeout)!;

    public static async Task<(OnlineFirmwareRelease? Firmware, string? Error)> Check(FirmwareCatalog c, string appVersion = "1.2.3")
    {
        var r = await c.CheckOnlineAsync(appVersion, CancellationToken.None);
        return (r.Release, r.ErrorMessage);
    }

    public static int Compare(string a, string b)
    {
        Assert.True(FirmwareVersion.TryParseTag(a, out var va));
        Assert.True(FirmwareVersion.TryParseTag(b, out var vb));
        return va!.CompareTo(vb);
    }

    /// <summary>Bundled lookup: the catalog reads firmware from &lt;installDir&gt;irmware.</summary>
    public static (string Tag, string Path)? Bundled(string installDir)
    {
        var b = FirmwareCatalog.GetBundledFirmware(installDir);
        return b is null ? null : (b.Version.Tag, b.FilePath);
    }

    public static OnlineFirmwareRelease Release(string tag, string asset, string url, string? digest, long size)
    {
        Assert.True(FirmwareVersion.TryParseTag(tag, out var v));
        return new OnlineFirmwareRelease(v!, asset, url, size, digest);
    }

    // ---- F5 ----
    public static async Task<(string? FilePath, string? Error)> Download(HttpClient http, string cacheDir, OnlineFirmwareRelease fw)
    {
        var d = new FirmwareDownloader(http, cacheDir);
        var r = await d.DownloadAsync(fw, "1.2.3", CancellationToken.None);
        return (r.FilePath, r.ErrorMessage);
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

/// <summary>Handler that answers only after a delay (honours cancellation).</summary>
internal sealed class DelayHandler(TimeSpan delay, Func<HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Delay(delay, cancellationToken);
        return respond();
    }
}

/// <summary>Body that never delivers data; ends only when the read is cancelled.</summary>
internal sealed class HangingStream : Stream
{
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("sync read would hang");

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return 0;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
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
