using AIMonitorMini.Application.Time;
using AIMonitorMini.Infrastructure.Providers.Agy;

namespace AIMonitorMini.Infrastructure.Tests.Ported;

public sealed class AgyUsagePortTests
{
    [Fact]
    public async Task Mapper_maps_synthetic_quota_and_client_returns_connected_snapshot()
    {
        const string fixture = """{"status":"SUCCESS","command":{"name":"usage","data":{"groups":[{"name":"Gemini Models","buckets":[{"id":"pro-5h","window":"5h","remaining_fraction":0.77,"reset_time":"2030-01-01T00:00:00Z"}]}]}}}""";
        var meters = AgyUsageMapper.MapUsage(fixture);
        Assert.NotEmpty(meters);
        Assert.Equal(23, meters[0].Percent);

        var client = new AgyQuotaClient(new FixtureRunner(fixture), new FixedClock());
        var snapshot = await client.GetSnapshotAsync(new AIMonitorMini.Application.Providers.ProviderSnapshotRequest(), CancellationToken.None);
        Assert.Equal("agy", snapshot.ProviderId);
        Assert.Single(snapshot.Meters);
        Assert.Equal(AIMonitorMini.Domain.DetectionState.Connected, snapshot.Detection?.State);
    }

    private sealed class FixtureRunner(string fixture) : IAgyUsageRunner
    {
        public Task<string> ReadUsageAsync(CancellationToken cancellationToken) => Task.FromResult(fixture);
    }
    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UnixEpoch;
    }
}
