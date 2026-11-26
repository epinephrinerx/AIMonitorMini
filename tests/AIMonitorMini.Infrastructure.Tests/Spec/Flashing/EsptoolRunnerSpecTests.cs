using AIMonitorMini.Application.Flashing;
using AIMonitorMini.Infrastructure.Flashing;

namespace AIMonitorMini.Infrastructure.Tests.Spec.Flashing;

/// <summary>SPEC F2, K14, K35.11. No process is ever started: only construction and the missing-file path.</summary>
public sealed class EsptoolRunnerSpecTests
{
    [Fact]
    public void Default_timeout_is_180_seconds() // SPEC F2 / K35.11
    {
        Assert.Equal(TimeSpan.FromSeconds(180), EsptoolProcessRunner.ProcessTimeout);
    }

    [Fact]
    public void Timeout_is_a_constructor_parameter() // SPEC K35.11
    {
        _ = new EsptoolProcessRunner(); // default
        _ = new EsptoolProcessRunner(TimeSpan.FromMilliseconds(200));
        _ = new EsptoolProcessRunner(timeout: TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Missing_executable_is_reported_without_starting_anything() // SPEC K14
    {
        var runner = new EsptoolProcessRunner(TimeSpan.FromSeconds(1));
        var r = await runner.RunAsync(@"C:\definitely\not\here\esptool.exe", "COM7", @"C:\fw\x.bin");
        Assert.True(r.ExecutableMissing);
        Assert.False(r.TimedOut);
        Assert.NotEqual(0, r.ExitCode);
    }
}
