// Ported from AIMonitor 2.0 tests/AIMonitor.Infrastructure.Tests/Providers/OpenAi/CodexQuotaMapperTests.cs
using System.Text.Json;
using AIMonitorMini.Domain;
using AIMonitorMini.Infrastructure.Providers.OpenAi;

namespace AIMonitorMini.Infrastructure.Tests.Ported;

/// <summary>
/// Pure mapping tests for <see cref="CodexQuotaMapper"/> against synthetic
/// <c>account/rateLimits/read</c> payloads - no process, no HTTP.
/// </summary>
public sealed class CodexQuotaMapperTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void Meters_DeduplicatesLegacyAndCurrentShapes_AndPreservesServerOrderNotPercentOrder()
    {
        const string payload = """
            {
              "rateLimits": {"limitId":"codex","primary":{"usedPercent":25,"windowDurationMins":300,"resetsAt":2000000000},
                              "secondary":{"usedPercent":80,"windowDurationMins":10080,"resetsAt":2000500000}},
              "rateLimitsByLimitId": {
                "codex": {"primary":{"usedPercent":25,"windowDurationMins":300,"resetsAt":2000000000},
                          "secondary":{"usedPercent":80,"windowDurationMins":10080,"resetsAt":2000500000}},
                "model": {"limitName":"Model","primary":{"usedPercent":95,"windowDurationMins":60}}
              }
            }
            """;

        var meters = CodexQuotaMapper.Meters(Parse(payload));

        Assert.Equal(3, meters.Count);
        Assert.Equal([25, 80, 95], meters.Select(m => m.Percent).ToArray());
        Assert.Equal("Weekly", meters[1].Title);
        Assert.Equal("Model · Session", meters[2].Title);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(2_000_000_000), meters[0].ResetsAt);
        Assert.Equal(Severity.Critical, meters[2].ServerSeverity);
        Assert.Equal(Severity.Normal, meters[0].ServerSeverity);
        Assert.Equal(Severity.High, meters[1].ServerSeverity);
    }

    [Theory]
    [InlineData("""{"rateLimits":{"primary":{}}}""")] // missing usedPercent
    [InlineData("""{"rateLimits":{"primary":{"usedPercent":"50"}}}""")] // string, not a number
    [InlineData("""{"rateLimits":{"primary":{"usedPercent":true}}}""")] // JSON bool, not a number
    [InlineData("""{"rateLimits":{"primary":{"usedPercent":-1}}}""")] // negative
    [InlineData("""{"rateLimits":{"primary":{"usedPercent":1e400}}}""")] // parses to +Infinity
    public void Meters_RejectsInvalidPercentValues(string payload)
    {
        var meters = CodexQuotaMapper.Meters(Parse(payload));

        Assert.Empty(meters);
    }

    [Fact]
    public void Meters_ZeroPercentIsIncludedNotTreatedAsMissing()
    {
        var meters = CodexQuotaMapper.Meters(Parse("""{"rateLimits":{"primary":{"usedPercent":0}}}"""));

        Assert.Equal(0, Assert.Single(meters).Percent);
    }

    [Fact]
    public void Meters_PercentAboveOneHundredIsClamped()
    {
        var meters = CodexQuotaMapper.Meters(Parse("""{"rateLimits":{"primary":{"usedPercent":140}}}"""));

        Assert.Equal(100, Assert.Single(meters).Percent);
    }

    [Fact]
    public void Meters_LockedReasonForcesCriticalRegardlessOfPercent()
    {
        var meters = CodexQuotaMapper.Meters(
            Parse("""{"rateLimits":{"primary":{"usedPercent":10,"rateLimitReachedType":"primary_window"}}}"""));

        var meter = Assert.Single(meters);
        Assert.Equal(Severity.Critical, meter.ServerSeverity);
        Assert.Equal("primary window", meter.LockedReason);
    }

    [Fact]
    public void Meters_MissingRateLimitData_ReturnsEmptyList()
    {
        Assert.Empty(CodexQuotaMapper.Meters(Parse("{}")));
    }

    [Fact]
    public void Meters_KeyIsUniquePerLimitGroupAndWindow()
    {
        const string payload = """
            {"rateLimitsByLimitId": {
                "codex": {"primary":{"usedPercent":1},"secondary":{"usedPercent":2}},
                "extra": {"primary":{"usedPercent":3}}
            }}
            """;

        var meters = CodexQuotaMapper.Meters(Parse(payload));

        Assert.Equal(["codex_codex_primary", "codex_codex_secondary", "codex_extra_primary"], meters.Select(m => m.Key).ToArray());
    }
}
