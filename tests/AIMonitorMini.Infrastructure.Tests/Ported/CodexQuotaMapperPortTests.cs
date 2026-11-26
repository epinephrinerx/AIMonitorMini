using System.Text.Json;
using AIMonitorMini.Domain;
using AIMonitorMini.Infrastructure.Providers.OpenAI;

namespace AIMonitorMini.Infrastructure.Tests.Ported;

public sealed class CodexQuotaMapperPortTests
{
    [Fact]
    public void Maps_session_and_weekly_meters_in_stable_order_and_clamps_percent()
    {
        using var document = JsonDocument.Parse("""{"rateLimitsByLimitId":{"codex":{"primary":{"usedPercent":110,"windowDurationMins":300,"resetsAt":2000000000},"secondary":{"usedPercent":45,"windowDurationMins":10080}}}}""");
        var meters = CodexQuotaMapper.Meters(document.RootElement);
        Assert.Equal(2, meters.Count);
        Assert.Equal("Session", meters[0].Title);
        Assert.Equal(100, meters[0].Percent);
        Assert.Equal("Weekly", meters[1].Title);
        Assert.Equal(Severity.Critical, meters[0].ServerSeverity);
    }
}
