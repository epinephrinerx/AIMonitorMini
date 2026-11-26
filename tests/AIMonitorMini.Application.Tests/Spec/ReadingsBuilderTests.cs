using AIMonitorMini.Application.Display;
using AIMonitorMini.Domain;

namespace AIMonitorMini.Application.Tests.Spec;

/// <summary>SPEC_MINI D3 (ReadingsBuilder) + K1 (Detail text).</summary>
public sealed class ReadingsBuilderTests
{
    private static Meter M(string kind, string key, string title, string subtitle, double? percent = 10.0,
        Severity server = Severity.Normal, DateTimeOffset? resets = null, string? locked = null) =>
        new(kind, key, title, subtitle, percent, server, resets, "", locked);

    private static ProviderSnapshot Good(params Meter[] meters) =>
        new("p", configured: true, meters: meters);

    private static DisplayReading One(ReadingsBuilder builder, ProviderSnapshot? snapshot, string id = "p", string name = "Prov") =>
        Assert.Single(builder.Build([(id, name, snapshot)]));

    // ---- Status (D3) ----

    [Theory]
    [InlineData(DetectionState.Connected, "Connected")]
    [InlineData(DetectionState.Limited, "Limited")]
    [InlineData(DetectionState.Expired, "Expired")]
    [InlineData(DetectionState.NotConnected, "Not connected")]
    public void Status_FollowsDetectionState_WhenDetectionIsPresent(DetectionState state, string expected)
    {
        // SPEC D3 Status: Connected / Limited / Expired / other = "Not connected".
        var snapshot = new ProviderSnapshot("p", detection: new DetectionInfo("p", state));

        Assert.Equal(expected, One(new ReadingsBuilder(), snapshot).Status);
    }

    [Fact]
    public void Status_Detection_WinsOverOk()
    {
        // SPEC D3: Detection non-null decides Status even if snapshot.Ok is true.
        var snapshot = new ProviderSnapshot("p", configured: true, detection: new DetectionInfo("p", DetectionState.Expired));

        Assert.Equal("Expired", One(new ReadingsBuilder(), snapshot).Status);
    }

    [Fact]
    public void Status_WithoutDetection_Ok_IsConnected()
    {
        Assert.Equal("Connected", One(new ReadingsBuilder(), new ProviderSnapshot("p", configured: true)).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Status_WithoutDetection_AnError_IsError(bool configured)
    {
        // SPEC D3: Detection null -> "Error" when there is an Error (and not Ok).
        var snapshot = new ProviderSnapshot("p", configured: configured, error: "boom");

        Assert.Equal("Error", One(new ReadingsBuilder(), snapshot).Status);
    }

    [Fact]
    public void Status_WithoutDetection_NotConfiguredNoError_IsNotConnected()
    {
        Assert.Equal("Not connected", One(new ReadingsBuilder(), new ProviderSnapshot("p")).Status);
    }

    [Fact]
    public void NullSnapshot_IsChecking_WithNoWindows_NotStale()
    {
        // SPEC D3: null snapshot -> Status "Checking..."; SPEC K1 (1): Detail "Checking...".
        var reading = One(new ReadingsBuilder(), null);

        Assert.Equal("Checking...", reading.Status);
        Assert.Equal("Checking...", reading.Detail);
        Assert.Empty(reading.Windows);
        Assert.False(reading.IsStale);
    }

    [Fact]
    public void IdAndName_ArePassedThrough_AndOrderOfProvidersIsPreserved()
    {
        var builder = new ReadingsBuilder();

        var result = builder.Build([("claude", "Claude", null), ("openai", "Codex", null), ("agy", "Antigravity", null)]);

        Assert.Equal(["claude", "openai", "agy"], result.Select(r => r.ProviderId));
        Assert.Equal(["Claude", "Codex", "Antigravity"], result.Select(r => r.ProviderName));
    }

    // ---- Windows (D3) ----

    [Fact]
    public void Windows_OnePerMeter_InSnapshotOrder_NotReordered()
    {
        // SPEC D3: "one DisplayWindow per Meter in snapshot order (not re-sorted)". Weekly deliberately before session.
        var snapshot = Good(
            M("weekly", "w", "Weekly", "All models", 30.0),
            M("session", "s", "Session", "5-hour window", 5.0),
            M("weekly", "w2", "Weekly", "Fable only", 50.0));

        var windows = One(new ReadingsBuilder(), snapshot).Windows;

        Assert.Equal(["Weekly|All models", "Session|5-hour window", "Weekly|Fable only"], windows.Select(w => w.Title + "|" + w.Subtitle));
        Assert.Equal([30.0, 5.0, 50.0], windows.Select(w => w.Percent));
    }

    [Fact]
    public void Window_MapsAllFields()
    {
        // SPEC D3: Percent = Meter.Percent, Severity = EffectiveSeverity, ResetsAt/LockedReason from the meter.
        var reset = new DateTimeOffset(2026, 11, 26, 10, 30, 0, TimeSpan.Zero);
        var snapshot = Good(M("weekly", "w", "Weekly", "Fable only", 80.0, Severity.Normal, reset, "Plan limit"));

        var window = Assert.Single(One(new ReadingsBuilder(), snapshot).Windows);

        Assert.Equal("Weekly", window.Title);
        Assert.Equal("Fable only", window.Subtitle);
        Assert.Equal(80.0, window.Percent);
        Assert.Equal(Severity.High, window.Severity); // 80 >= 75 local High threshold (SeverityRules)
        Assert.Equal(reset, window.ResetsAt);
        Assert.Equal("Plan limit", window.LockedReason);
        Assert.False(window.IsFiveHour);
    }

    [Fact]
    public void Window_NullPercent_StaysNull_AndSeverityComesFromTheServer()
    {
        // SPEC D3: "Percent (null stays null)"; EffectiveSeverity = worse of local(null -> Normal) and server.
        var snapshot = Good(M("weekly", "w", "Weekly", "", null, Severity.VeryHigh));

        var window = Assert.Single(One(new ReadingsBuilder(), snapshot).Windows);

        Assert.Null(window.Percent);
        Assert.Equal(Severity.VeryHigh, window.Severity);
    }

    [Fact]
    public void Window_SeverityIsTheWorseOfLocalAndServer()
    {
        var snapshot = Good(
            M("a", "a", "A", "", 95.0, Severity.Normal), // local Critical (>= 90)
            M("b", "b", "B", "", 10.0, Severity.High)); // server High

        var windows = One(new ReadingsBuilder(), snapshot).Windows;

        Assert.Equal([Severity.Critical, Severity.High], windows.Select(w => w.Severity));
    }

    [Theory]
    [InlineData("session", "", 10.0, true)] // Kind == "session" with Percent
    [InlineData("session", "", null, false)] // requires Percent
    [InlineData("weekly", "5-hour window", 10.0, true)] // subtitle rule
    [InlineData("weekly", "  5-HOUR Window  ", 10.0, true)] // trimmed, case-insensitive
    [InlineData("weekly", "5-hour window", null, false)] // requires Percent
    [InlineData("weekly", "All models", 10.0, false)]
    [InlineData("weekly", "5-hour window extra", 10.0, false)] // equality, not contains
    [InlineData("Session", "", 10.0, false)] // Kind compared exactly "session" (spec: only Subtitle is case-insensitive)
    public void IsFiveHour_Rule(string kind, string subtitle, double? percent, bool expected)
    {
        // SPEC D3: IsFiveHour = has Percent AND (Kind == "session" OR Subtitle.Trim() equals "5-hour window" ignoring case).
        var window = Assert.Single(One(new ReadingsBuilder(), Good(M(kind, "k", "T", subtitle, percent))).Windows);

        Assert.Equal(expected, window.IsFiveHour);
    }

    // ---- Configured / last-good / stale (D3) ----

    [Fact]
    public void ConfiguredWithMeters_IsNotStale_AndUsesTheseWindows()
    {
        var reading = One(new ReadingsBuilder(), Good(M("session", "s", "Session", "5-hour window", 12.0)));

        Assert.False(reading.IsStale);
        Assert.Equal(12.0, Assert.Single(reading.Windows).Percent);
    }

    [Fact]
    public void FailedRefresh_AfterAGoodOne_KeepsLastGoodWindows_MarkedStale()
    {
        // SPEC D3: not configured (or no meters) -> last-good with IsStale = true.
        var builder = new ReadingsBuilder();
        builder.Build([("p", "Prov", Good(M("session", "s", "Session", "5-hour window", 12.0)))]);

        var failed = One(builder, new ProviderSnapshot("p", configured: true, error: "HTTP 500"));

        Assert.True(failed.IsStale);
        Assert.Equal(12.0, Assert.Single(failed.Windows).Percent);
        Assert.Equal("Error", failed.Status);
        Assert.Equal("HTTP 500", failed.Detail);
    }

    [Fact]
    public void NotConnectedDetection_AfterAGoodOne_IsStale()
    {
        var builder = new ReadingsBuilder();
        builder.Build([("p", "Prov", Good(M("session", "s", "Session", "", 12.0)))]);

        var result = One(builder, new ProviderSnapshot("p", detection: new DetectionInfo("p", DetectionState.NotConnected)));

        Assert.True(result.IsStale);
        Assert.Single(result.Windows);
        Assert.Equal("Not connected", result.Status);
    }

    [Fact]
    public void ConfiguredButZeroMeters_AfterAGoodOne_FallsBackToLastGood_Stale()
    {
        // SPEC D3: "configured and >= 1 meter" is required to replace last-good.
        var builder = new ReadingsBuilder();
        builder.Build([("p", "Prov", Good(M("session", "s", "Session", "", 12.0)))]);

        var result = One(builder, new ProviderSnapshot("p", configured: true));

        Assert.True(result.IsStale);
        Assert.Equal(12.0, Assert.Single(result.Windows).Percent);
    }

    [Fact]
    public void NullSnapshot_AfterAGoodOne_KeepsLastGood_Stale()
    {
        var builder = new ReadingsBuilder();
        builder.Build([("p", "Prov", Good(M("session", "s", "Session", "", 12.0)))]);

        var result = One(builder, null);

        Assert.True(result.IsStale);
        Assert.Single(result.Windows);
        Assert.Equal("Checking...", result.Status);
    }

    [Fact]
    public void NewGoodSnapshot_ReplacesLastGood_AndStaleResets()
    {
        var builder = new ReadingsBuilder();
        builder.Build([("p", "Prov", Good(M("session", "s", "Session", "", 12.0)))]);
        builder.Build([("p", "Prov", Good(M("session", "s", "Session", "", 77.0)))]);

        var failed = One(builder, new ProviderSnapshot("p", error: "x"));

        Assert.True(failed.IsStale);
        Assert.Equal(77.0, Assert.Single(failed.Windows).Percent); // the newest good one, not the first
    }

    [Fact]
    public void NoLastGood_FailedRefresh_HasNoWindows_NotStale()
    {
        // SPEC D3: no last-good -> empty windows, IsStale = false.
        var result = One(new ReadingsBuilder(), new ProviderSnapshot("p", error: "x"));

        Assert.Empty(result.Windows);
        Assert.False(result.IsStale);
    }

    [Fact]
    public void LastGood_IsPerProvider()
    {
        var builder = new ReadingsBuilder();
        builder.Build([("claude", "Claude", Good(M("session", "s", "Session", "", 12.0)))]);

        var result = builder.Build([("claude", "Claude", null), ("agy", "Antigravity", null)]);

        Assert.True(result[0].IsStale);
        Assert.Single(result[0].Windows);
        Assert.False(result[1].IsStale);
        Assert.Empty(result[1].Windows);
    }

    [Fact]
    public void LastGood_IsNotSharedBetweenBuilderInstances()
    {
        // SPEC D3: "instance that remembers last-good internally".
        new ReadingsBuilder().Build([("p", "Prov", Good(M("session", "s", "Session", "", 12.0)))]);

        var result = One(new ReadingsBuilder(), null);

        Assert.Empty(result.Windows);
        Assert.False(result.IsStale);
    }

    // ---- Detail (K1) ----

    [Fact]
    public void Detail_Error_WinsOverHintSetupHintAndStatus()
    {
        // SPEC K1 order: snapshot null, Error, Detection.Hint, SetupHint, Status.
        var snapshot = new ProviderSnapshot("p", error: "the error", setupHint: "the setup",
            detection: new DetectionInfo("p", DetectionState.Limited, hint: "the hint"));

        Assert.Equal("the error", One(new ReadingsBuilder(), snapshot).Detail);
    }

    [Fact]
    public void Detail_DetectionHint_WinsOverSetupHint()
    {
        var snapshot = new ProviderSnapshot("p", setupHint: "the setup",
            detection: new DetectionInfo("p", DetectionState.Expired, hint: "the hint"));

        Assert.Equal("the hint", One(new ReadingsBuilder(), snapshot).Detail);
    }

    [Fact]
    public void Detail_SetupHint_WhenNoErrorAndNoHint()
    {
        var snapshot = new ProviderSnapshot("p", setupHint: "the setup",
            detection: new DetectionInfo("p", DetectionState.NotConnected));

        Assert.Equal("the setup", One(new ReadingsBuilder(), snapshot).Detail);
    }

    [Fact]
    public void Detail_SetupHint_WorksWithoutDetectionToo()
    {
        Assert.Equal("the setup", One(new ReadingsBuilder(), new ProviderSnapshot("p", setupHint: "the setup")).Detail);
    }

    [Fact]
    public void Detail_FallsBackToStatus_WhenNothingElseIsSet()
    {
        Assert.Equal("Not connected", One(new ReadingsBuilder(), new ProviderSnapshot("p")).Detail);
        Assert.Equal("Connected", One(new ReadingsBuilder(), Good(M("session", "s", "S", "", 1.0))).Detail);
    }

    [Fact]
    public void Detail_EmptyError_IsSkipped_NextNonEmptyWins()
    {
        // SPEC K1: "the first NON-EMPTY of ...".
        var snapshot = new ProviderSnapshot("p", error: "", setupHint: "the setup");

        Assert.Equal("the setup", One(new ReadingsBuilder(), snapshot).Detail);
    }

    [Theory]
    [InlineData("a\rb", "a b")]
    [InlineData("a\nb", "a b")]
    [InlineData("a\tb", "a b")]
    [InlineData("a\r\nb", "a  b")] // each control char -> one space (Q: spec does not say "collapse")
    [InlineData("l1\nl2\tl3\rl4", "l1 l2 l3 l4")]
    public void Detail_ControlCharacters_AreReplacedBySpaces(string raw, string expected)
    {
        // SPEC K1: "replace control characters (\r, \n, \t) with spaces".
        var snapshot = new ProviderSnapshot("p", error: raw);

        Assert.Equal(expected, One(new ReadingsBuilder(), snapshot).Detail);
    }

    [Fact]
    public void Detail_ControlCharacters_AreReplacedInHintsToo()
    {
        var snapshot = new ProviderSnapshot("p", detection: new DetectionInfo("p", DetectionState.Expired, hint: "run\nclaude\tlogin"));

        Assert.Equal("run claude login", One(new ReadingsBuilder(), snapshot).Detail);
    }

    // ---- K22.3 ----

    [Fact]
    public void Status_EmptyErrorString_IsStillError()
    {
        // SPEC K22.3: 2.0 rule exactly - "Error is not null" -> "Error", even for "".
        Assert.Equal("Error", One(new ReadingsBuilder(), new ProviderSnapshot("p", error: "")).Status);
    }

    [Fact]
    public void Detail_WhitespaceOnlyError_FallsThroughToDetectionHint()
    {
        // SPEC K22.3: K1 order skips null / empty / whitespace-only values.
        var snapshot = new ProviderSnapshot("p", error: "  ", setupHint: "the setup",
            detection: new DetectionInfo("p", DetectionState.Limited, hint: "the hint"));

        Assert.Equal("the hint", One(new ReadingsBuilder(), snapshot).Detail);
    }

    [Fact]
    public void Detail_WhitespaceOnlyError_AndWhitespaceHint_FallThroughToSetupHint()
    {
        var snapshot = new ProviderSnapshot("p", error: "  ", setupHint: "the setup",
            detection: new DetectionInfo("p", DetectionState.Limited, hint: " 	 "));

        Assert.Equal("the setup", One(new ReadingsBuilder(), snapshot).Detail);
    }

    [Fact]
    public void Detail_WhitespaceOnlyError_NothingElse_FallsThroughToStatus()
    {
        // Detection null, Error "  " -> Status "Error" (K22.3) -> Detail "Error".
        var reading = One(new ReadingsBuilder(), new ProviderSnapshot("p", error: "  "));

        Assert.Equal("Error", reading.Status);
        Assert.Equal("Error", reading.Detail);
    }

    // ---- K26.2 ----

    [Fact]
    public void ExpiredDetection_WithMeters_UsesCurrentWindows_AndRemembersThemAsLastGood()
    {
        // SPEC K26.2 / D3: configured = Detection.State in {Connected, Limited, Expired}; configured + >= 1 meter
        // -> current windows, not stale, and remembered as last-good.
        var builder = new ReadingsBuilder();
        var expired = new ProviderSnapshot("p", meters: [M("session", "s", "Session", "", 33.0)],
            detection: new DetectionInfo("p", DetectionState.Expired));

        var first = One(builder, expired);

        Assert.Equal("Expired", first.Status);
        Assert.False(first.IsStale);
        Assert.Equal(33.0, Assert.Single(first.Windows).Percent);

        var later = One(builder, new ProviderSnapshot("p", detection: new DetectionInfo("p", DetectionState.NotConnected)));
        Assert.True(later.IsStale);
        Assert.Equal(33.0, Assert.Single(later.Windows).Percent);
    }

    [Fact]
    public void LimitedAndConnectedDetection_WithMeters_AreAlsoConfigured()
    {
        foreach (var state in new[] { DetectionState.Limited, DetectionState.Connected })
        {
            var snapshot = new ProviderSnapshot("p", meters: [M("session", "s", "Session", "", 8.0)],
                detection: new DetectionInfo("p", state));

            var reading = One(new ReadingsBuilder(), snapshot);

            Assert.False(reading.IsStale);
            Assert.Equal(8.0, Assert.Single(reading.Windows).Percent);
        }
    }

    [Fact]
    public void NotConnectedDetection_WithMeters_IsNotConfigured_SoItsMetersAreNotUsed()
    {
        // SPEC D3: NotConnected is not "configured"; no last-good -> empty windows, not stale.
        var snapshot = new ProviderSnapshot("p", meters: [M("session", "s", "Session", "", 8.0)],
            detection: new DetectionInfo("p", DetectionState.NotConnected));

        var reading = One(new ReadingsBuilder(), snapshot);

        Assert.Empty(reading.Windows);
        Assert.False(reading.IsStale);
    }
}
