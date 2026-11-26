using AIMonitorMini.Application.Flashing;

namespace AIMonitorMini.Application.Tests.Spec.Flashing;

/// <summary>
/// The observable part of the network timeouts. Their effect (request cancelled after 10 s, body read after 120 s)
/// cannot be tested without waiting in real time because both are applied through CancellationTokenSource.CancelAfter
/// with no injectable clock; that is reported as a testability gap.
/// </summary>
public sealed class TimeoutConstantsTests
{
    [Fact]
    public void Catalog_request_timeout_is_10_seconds() // SPEC F4
    {
        Assert.Equal(TimeSpan.FromSeconds(10), FirmwareCatalog.RequestTimeout);
    }

    [Fact]
    public void Downloader_body_timeout_is_120_seconds() // SPEC K35.5
    {
        Assert.Equal(TimeSpan.FromSeconds(120), FirmwareDownloader.BodyReadTimeout);
    }

    [Fact]
    public void Flasher_verify_budget_and_retry() // SPEC K5.3 (suspend wait is covered through the fake clock)
    {
        Assert.Equal(TimeSpan.FromSeconds(15), FirmwareFlasher.VerifyTimeout);
        Assert.Equal(TimeSpan.FromSeconds(1), FirmwareFlasher.VerifyRetryInterval);
    }
}
