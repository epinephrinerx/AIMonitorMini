using System.Reflection;
using AIMonitorMini.Domain;

namespace AIMonitorMini.Domain.Tests.Spec;

/// <summary>SPEC_MINI 2.1: Domain is copied but ProviderSnapshot is trimmed; Domain has no dependencies.</summary>
public sealed class TrimmedDomainTests
{
    [Theory]
    [InlineData("Stats")]
    [InlineData("History")]
    [InlineData("HistoryError")]
    [InlineData("AdminApiConnected")]
    [InlineData("AdminOnly")]
    public void ProviderSnapshot_DoesNotHaveTheCutMembers(string name)
    {
        Assert.Null(typeof(ProviderSnapshot).GetProperty(name, BindingFlags.Public | BindingFlags.Instance));
    }

    [Theory]
    [InlineData("Stat")]
    [InlineData("UsageHistory")]
    public void CutTypes_AreNotCopied(string typeName)
    {
        Assert.Null(typeof(ProviderSnapshot).Assembly.GetType("AIMonitorMini.Domain." + typeName));
    }

    [Fact]
    public void ProviderSnapshot_KeepsTheMembersMiniUses()
    {
        // SPEC 2.1 keeps everything else; D3 reads Meters, Detection, Error, SetupHint, Ok.
        foreach (var name in new[] { "ProviderId", "Configured", "Meters", "Error", "SetupHint", "Detection", "Ok", "FetchedAt" })
        {
            Assert.NotNull(typeof(ProviderSnapshot).GetProperty(name));
        }
    }

    [Fact]
    public void DomainAssembly_HasNoAIMonitorMiniDependencies()
    {
        // SPEC section 1: Domain "no dependency".
        var refs = typeof(ProviderSnapshot).Assembly.GetReferencedAssemblies().Select(a => a.Name!);

        Assert.DoesNotContain(refs, n => n.StartsWith("AIMonitorMini", StringComparison.Ordinal));
    }
}
