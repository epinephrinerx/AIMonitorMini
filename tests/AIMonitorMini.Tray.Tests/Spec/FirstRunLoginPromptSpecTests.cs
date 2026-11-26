using AIMonitorMini.Application.Login;
using AIMonitorMini.Application.Settings;
using AIMonitorMini.Tray.Presentation;
using static AIMonitorMini.Tray.Tests.Spec.TrayAdapter;

namespace AIMonitorMini.Tray.Tests.Spec;

/// <summary>SPEC K4 (§7) + T7 + K29: open the Login window on the first launch only when nothing is SignedIn.</summary>
public sealed class FirstRunLoginPromptSpecTests
{
    private static readonly MiniSettings Fresh = new() { LoginPromptShown = false };
    private static readonly MiniSettings Shown = new() { LoginPromptShown = true };

    private static LoginStatus[] All(LoginState a, LoginState b, LoginState c) =>
        [Status("claude", a), Status("openai", b), Status("agy", c)];

    [Theory]
    [InlineData(LoginState.NotSignedIn, LoginState.NotSignedIn, LoginState.NotSignedIn)]
    [InlineData(LoginState.Expired, LoginState.ToolMissing, LoginState.NotSignedIn)]
    [InlineData(LoginState.Unknown, LoginState.Unknown, LoginState.Unknown)]
    public void FirstRun_NoneSignedIn_Opens(LoginState a, LoginState b, LoginState c)
        => Assert.True(FirstRunLoginPrompt.ShouldOpen(Fresh, All(a, b, c))); // SPEC K4

    [Theory]
    [InlineData(LoginState.SignedIn, LoginState.NotSignedIn, LoginState.NotSignedIn)]
    [InlineData(LoginState.NotSignedIn, LoginState.SignedIn, LoginState.NotSignedIn)]
    [InlineData(LoginState.NotSignedIn, LoginState.NotSignedIn, LoginState.SignedIn)]
    [InlineData(LoginState.SignedIn, LoginState.SignedIn, LoginState.SignedIn)]
    public void FirstRun_AnySignedIn_DoesNotOpen(LoginState a, LoginState b, LoginState c)
        => Assert.False(FirstRunLoginPrompt.ShouldOpen(Fresh, All(a, b, c))); // SPEC K4

    [Theory]
    [InlineData(LoginState.NotSignedIn)]
    [InlineData(LoginState.SignedIn)]
    public void PromptAlreadyShown_NeverOpens(LoginState s)
        => Assert.False(FirstRunLoginPrompt.ShouldOpen(Shown, All(s, s, s))); // SPEC K4: next launches do not auto-open

    [Fact]
    public void FirstRun_EmptyStatusList_Opens()
        => Assert.True(FirstRunLoginPrompt.ShouldOpen(Fresh, [])); // SPEC K31.6: no SignedIn -> true

    [Fact]
    public void PromptAlreadyShown_EmptyList_DoesNotOpen()
        => Assert.False(FirstRunLoginPrompt.ShouldOpen(Shown, [])); // SPEC K4

    [Fact]
    public void CheckingOnly_IsNotSignedIn_SoOpens()
        => Assert.True(FirstRunLoginPrompt.ShouldOpen(Fresh, All(LoginState.Checking, LoginState.Checking, LoginState.Checking))); // SPEC K4/T7: only SignedIn counts

    [Fact]
    public void CheckingPlusSignedIn_DoesNotOpen()
        => Assert.False(FirstRunLoginPrompt.ShouldOpen(Fresh, All(LoginState.Checking, LoginState.SignedIn, LoginState.Checking)));
}
