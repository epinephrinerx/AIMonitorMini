using AIMonitorMini.Infrastructure.Windows;

namespace AIMonitorMini.Infrastructure.Tests.Spec;

/// <summary>
/// SPEC_MINI 2.3 / D6: names owned by Mini. Only reads names; never acquires the real mutex or writes the registry
/// (a running Mini on the dev machine would make that flaky and the Run key is the user's real one).
/// </summary>
public sealed class WindowsNamesSpecTests
{
    [Fact]
    public void StartupRegistrar_DefaultValueName_IsAIMonitorMini()
    {
        // SPEC D6/2.3: Run value name "AIMonitorMini" (2.0 used "AIUsageMonitor").
        Assert.Equal("AIMonitorMini", WindowsStartupRegistrar.DefaultValueName);
        Assert.Equal("AIMonitorMini", new WindowsStartupRegistrar().ValueName);
    }

    [Fact]
    public void SingleInstance_DefaultMutexName_IsLocalAIMonitorMini_Plus12LowerHex()
    {
        // SPEC K20: 2.0 scheme with appId AIMonitorMini: Local\AIMonitorMini_<12 hex of SHA-256(appId_SID)>.
        using var instance = new NamedMutexSingleInstance();

        Assert.StartsWith(@"Local\AIMonitorMini_", instance.MutexName, StringComparison.Ordinal);
        Assert.Matches("^[0-9a-f]{12}$", instance.MutexName[@"Local\AIMonitorMini_".Length..]);
        Assert.DoesNotContain("AIUsageMonitor", instance.MutexName); // 2.0's name must not leak
    }
}
