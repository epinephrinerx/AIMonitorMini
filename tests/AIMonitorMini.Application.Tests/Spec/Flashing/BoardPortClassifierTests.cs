namespace AIMonitorMini.Application.Tests.Spec.Flashing;

/// <summary>SPEC F1 + K13 (board port classification and selection).</summary>
public sealed class BoardPortClassifierTests
{
    private const string Ch340 = @"USB\VID_1A86&PID_7523\5&2B8C1A3&0&1";
    private const string Ch9102 = @"USB\VID_1A86&PID_55D4\5&2B8C1A3&0&2";
    private const string Cp210x = @"USB\VID_10C4&PID_EA60\0001";
    private const string Bth = @"BTHENUM\{00001101-0000-1000-8000-00805F9B34FB}_LOCALMFG&0000\7&1ABC&0&000000000000_00000000";

    [Theory]
    [InlineData(Ch340)] // SPEC F1: 1A86:7523
    [InlineData(Ch9102)] // SPEC F1: 1A86:55D4
    [InlineData(Cp210x)] // SPEC F1: 10C4:EA60
    [InlineData(@"USB\vid_1a86&pid_7523\abc")] // device ids are case-insensitive in practice
    public void Known_vid_pid_is_likely_board(string deviceId)
    {
        var ports = FlashApi.Classify(("USB-SERIAL (COM5)", deviceId));
        Assert.Single(ports);
        Assert.Equal("COM5", ports[0].PortName);
        Assert.True(ports[0].IsLikelyBoard);
    }

    [Theory]
    [InlineData(@"USB\VID_1A86&PID_7524\x")] // near miss PID
    [InlineData(@"USB\VID_1A86&PID_55D3\x")]
    [InlineData(@"USB\VID_10C4&PID_EA61\x")]
    [InlineData(@"USB\VID_0403&PID_6001\A1")] // FTDI, not in the list
    [InlineData(@"USB\VID_10C4&PID_7523\x")] // vid/pid must pair: 10C4 with 7523 is not listed
    [InlineData(@"USB\VID_1A86&PID_EA60\x")]
    [InlineData(@"ACPI\PNP0501\0")]
    public void Other_ids_are_listed_but_not_likely(string deviceId)
    {
        var ports = FlashApi.Classify(("Some Serial Device (COM8)", deviceId));
        Assert.Single(ports);
        Assert.False(ports[0].IsLikelyBoard);
    }

    [Fact]
    public void Bluetooth_ports_are_hidden_and_never_boards() // SPEC F1 "BTHENUM never board"; K13 dropdown excludes Bluetooth
    {
        var ports = FlashApi.Classify(
            ("Standard Serial over Bluetooth link (COM4)", Bth),
            ("USB-SERIAL CH340 (COM6)", Ch340));
        Assert.DoesNotContain(ports, p => p.PortName == "COM4");
        Assert.Single(ports);
    }

    [Fact]
    public void Bluetooth_never_default_even_with_board_vidpid_text_in_id() // SPEC F1
    {
        var ports = FlashApi.Classify(("Standard Serial over Bluetooth link (COM3)", Bth + @"&VID_1A86&PID_7523"));
        Assert.DoesNotContain(ports, p => p.IsLikelyBoard);
        Assert.Null(FlashApi.DefaultPort(ports));
    }

    [Fact]
    public void Entries_without_com_number_are_skipped() // SPEC F1: only names containing (COMn)
    {
        var ports = FlashApi.Classify(
            ("USB Serial Device", Ch340),
            ("Printer Port (LPT1)", @"ACPI\PNP0400\0"),
            ("USB-SERIAL CH340 (COM5)", Ch340));
        Assert.Equal(["COM5"], ports.Select(p => p.PortName).ToArray());
    }

    [Fact]
    public void Sorted_by_numeric_port_number() // SPEC F1: COM10 after COM9
    {
        var ports = FlashApi.Classify(
            ("A (COM10)", Ch340), ("B (COM2)", Cp210x), ("C (COM9)", Ch9102), ("D (COM1)", @"ACPI\PNP0501\0"));
        Assert.Equal(["COM1", "COM2", "COM9", "COM10"], ports.Select(p => p.PortName).ToArray());
    }

    [Fact]
    public void Default_is_lowest_numeric_likely_board() // SPEC F1/K13
    {
        var ports = FlashApi.Classify(
            ("A (COM1)", @"ACPI\PNP0501\0"), ("B (COM12)", Ch340), ("C (COM10)", Cp210x), ("D (COM9)", @"USB\VID_0403&PID_6001\x"));
        Assert.Equal("COM10", FlashApi.DefaultPort(ports)!.PortName); // COM10 < COM12 numerically; COM1/COM9 not likely
    }

    [Fact]
    public void Default_numeric_not_lexical() // SPEC F1: "เรียงตามตัวเลข"
    {
        var ports = FlashApi.Classify(("A (COM10)", Ch340), ("B (COM9)", Cp210x));
        Assert.Equal("COM9", FlashApi.DefaultPort(ports)!.PortName);
    }

    [Fact]
    public void No_board_gives_no_default_and_exact_text() // SPEC F1
    {
        var ports = FlashApi.Classify(("Communications Port (COM1)", @"ACPI\PNP0501\0"));
        Assert.Null(FlashApi.DefaultPort(ports));
        Assert.Equal(FlashApi.NoBoardText, FlashApi.Message(ports));
    }

    [Fact]
    public void Empty_list_gives_no_board_text() // SPEC F1
    {
        var ports = FlashApi.Classify();
        Assert.Null(FlashApi.DefaultPort(ports));
        Assert.Equal(FlashApi.NoBoardText, FlashApi.Message(ports));
    }

    [Fact]
    public void Multiple_boards_warning() // SPEC K13
    {
        var ports = FlashApi.Classify(("A (COM4)", Ch340), ("B (COM3)", Cp210x));
        Assert.Equal("COM3", FlashApi.DefaultPort(ports)!.PortName);
        Assert.Equal(FlashApi.MultipleBoardsText, FlashApi.Message(ports));
    }

    [Fact]
    public void Single_board_has_no_message() // SPEC K13: warning only for several boards
    {
        var ports = FlashApi.Classify(("A (COM4)", Ch340), ("B (COM1)", @"ACPI\PNP0501\0"));
        Assert.Null(FlashApi.Message(ports));
    }

    [Fact]
    public void Description_is_name_without_com_suffix() // SPEC K13 "COMn — <Description>" (assumption: Description excludes "(COMn)")
    {
        var ports = FlashApi.Classify(("USB-SERIAL CH340 (COM5)", Ch340));
        Assert.Equal("USB-SERIAL CH340", ports[0].Description);
    }

    [Fact]
    public void Display_format_for_board_and_non_board() // SPEC K13
    {
        var ports = FlashApi.Classify(("USB-SERIAL CH340 (COM5)", Ch340), ("Communications Port (COM1)", @"ACPI\PNP0501\0"));
        Assert.Equal("COM1 — Communications Port", FlashApi.Display(ports[0]));
        Assert.Equal("COM5 — USB-SERIAL CH340 (ESP32 board?)", FlashApi.Display(ports[1]));
    }
}
