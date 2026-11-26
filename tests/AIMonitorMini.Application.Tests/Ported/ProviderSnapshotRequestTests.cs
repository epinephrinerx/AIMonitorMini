// Ported from AIMonitor 2.0 tests/AIMonitor.Application.Tests/Providers/ProviderSnapshotRequestTests.cs
using AIMonitorMini.Application.Providers;

namespace AIMonitorMini.Application.Tests.Providers;

public class ProviderSnapshotRequestTests
{
    [Fact]
    public void Default_IsEquivalentToParameterlessConstruction()
    {
        Assert.Equal(new ProviderSnapshotRequest(), ProviderSnapshotRequest.Default);
    }

    [Fact]
    public void Constructor_ExplicitValues_AreCarriedThroughUnchanged()
    {
        var request = new ProviderSnapshotRequest(disabledProviders: ["claude"], onlyProviderId: "openai");

        Assert.Contains("claude", request.DisabledProviders);
        Assert.Equal("openai", request.OnlyProviderId);
    }
}
