// Ported from AIMonitor 2.0 tests/AIMonitor.TestSupport/FakeClock.cs
using AIMonitorMini.Application.Time;

namespace AIMonitorMini.Infrastructure.Tests.Ported;

/// <summary>Hand-written <see cref="IClock"/> fake: a settable instant, never the wall clock.</summary>
public sealed class FakeClock : IClock
{
    public FakeClock(DateTimeOffset utcNow) => UtcNow = utcNow;

    public DateTimeOffset UtcNow { get; set; }
}
