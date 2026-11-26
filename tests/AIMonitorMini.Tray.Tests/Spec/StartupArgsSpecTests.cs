using AIMonitorMini.Tray.Presentation;

namespace AIMonitorMini.Tray.Tests.Spec;

/// <summary>SPEC T9 (§4) + K29: none / --tray = normal; --flash = normal + open Flash window; others ignored.</summary>
public sealed class StartupArgsSpecTests
{
    [Fact] public void NoArgs_DoesNotOpenFlash() => Assert.False(StartupArgs.Parse([]).OpenFlash);

    [Fact] public void Tray_DoesNotOpenFlash() => Assert.False(StartupArgs.Parse(["--tray"]).OpenFlash);

    [Fact] public void Flash_OpensFlash() => Assert.True(StartupArgs.Parse(["--flash"]).OpenFlash);

    [Fact] public void TrayAndFlash_OpensFlash() => Assert.True(StartupArgs.Parse(["--tray", "--flash"]).OpenFlash);

    [Fact] public void FlashAndTray_AnyOrder_OpensFlash() => Assert.True(StartupArgs.Parse(["--flash", "--tray"]).OpenFlash);

    [Fact] public void UnknownArgsOnly_AreIgnored() => Assert.False(StartupArgs.Parse(["--bogus", "foo", "-x"]).OpenFlash);

    [Fact] public void UnknownArgs_DoNotHideFlash() => Assert.True(StartupArgs.Parse(["--bogus", "--flash", "foo"]).OpenFlash);

    [Fact] public void FlashLookalike_IsNotFlash() => Assert.False(StartupArgs.Parse(["--flashing", "flash", "--flash=1"]).OpenFlash); // exact token only
}
