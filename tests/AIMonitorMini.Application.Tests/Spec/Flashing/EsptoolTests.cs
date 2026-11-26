namespace AIMonitorMini.Application.Tests.Spec.Flashing;

/// <summary>SPEC F2: argument order/quoting and progress parsing.</summary>
public sealed class EsptoolTests
{
    [Fact]
    public void Arguments_exact_order() // SPEC F2 (argument list; ProcessStartInfo.ArgumentList does the quoting)
    {
        Assert.Equal(
            ["--chip", "esp32", "--port", "COM7", "--baud", "460800", "write-flash", "0x0", @"C:\fw\aimonitor-cyd-v0.2.0.bin"],
            FlashApi.Args("COM7", @"C:\fw\aimonitor-cyd-v0.2.0.bin"));
    }

    [Fact]
    public void Arguments_keep_path_with_spaces_as_one_element() // SPEC F2: bin path is a single argument
    {
        var args = FlashApi.Args("COM12", @"C:\Users\A B\fw.bin");
        Assert.Equal(9, args.Count);
        Assert.Equal(@"C:\Users\A B\fw.bin", args[8]);
        Assert.Equal("COM12", args[3]);
    }

    [Theory]
    [InlineData("Writing... (101%)", 100)] // K24.7: >100 => 100
    [InlineData("Writing... (999 %)", 100)]
    public void Progress_over_100_is_clamped(string line, int expected)
    {
        Assert.True(FlashApi.Progress(line, out var pct));
        Assert.Equal(expected, pct);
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
