namespace AIMonitorMini.Application.Tests.Spec.Flashing;

/// <summary>SPEC F2: argument order/quoting and progress parsing.</summary>
public sealed class EsptoolTests
{
    [Fact]
    public void Arguments_exact_order() // SPEC F2
    {
        Assert.Equal(
            "--chip esp32 --port COM7 --baud 460800 write-flash 0x0 \"C:\\fw\\aimonitor-cyd-v0.2.0.bin\"",
            FlashApi.Args("COM7", @"C:\fw\aimonitor-cyd-v0.2.0.bin"));
    }

    [Fact]
    public void Arguments_quote_path_with_spaces() // SPEC F2: bin path in double quotes
    {
        Assert.Equal(
            "--chip esp32 --port COM12 --baud 460800 write-flash 0x0 \"C:\\Users\\A B\\AppData\\Local\\AIMonitorMini\\firmware\\aimonitor-cyd-v0.3.0.bin\"",
            FlashApi.Args("COM12", @"C:\Users\A B\AppData\Local\AIMonitorMini\firmware\aimonitor-cyd-v0.3.0.bin"));
    }

    [Theory]
    [InlineData("Writing at 0x00010000... (7 %)", 7)] // real esptool v5 style
    [InlineData("Writing at 0x00010000... (100 %)", 100)] // SPEC F2 incl. "(100 %)"
    [InlineData("Writing at 0x0001... (7%)", 7)] // no space
    [InlineData("Writing at 0x0001... (0 %)", 0)]
    [InlineData("(42 %) trailing text", 42)]
    public void Progress_parses(string line, int expected)
    {
        Assert.True(FlashApi.Progress(line, out var pct));
        Assert.Equal(expected, pct);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Connecting....")]
    [InlineData("Hash of data verified.")]
    [InlineData("progress 50%")] // no parentheses
    [InlineData("( 7 %)")] // space after "(" not allowed
    [InlineData("(7  %)")] // two spaces not allowed
    [InlineData("(1000 %)")] // more than 3 digits
    [InlineData("(abc %)")]
    [InlineData("(7 percent)")]
    public void Progress_ignores_non_matching(string line)
    {
        Assert.False(FlashApi.Progress(line, out _));
    }
}
