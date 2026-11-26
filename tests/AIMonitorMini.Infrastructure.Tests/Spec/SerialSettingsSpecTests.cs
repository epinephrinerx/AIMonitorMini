using System.IO.Ports;
using AIMonitorMini.Infrastructure.Display;

namespace AIMonitorMini.Infrastructure.Tests.Spec;

/// <summary>R-MINI-001 criterion 6 / SPEC 2.3 + K26.4: serial settings, observable without hardware.</summary>
public sealed class SerialSettingsSpecTests
{
    [Fact]
    public void CreatePort_Is115200_8N1_DtrRtsOff_NewLineLf_AndNotOpen()
    {
        using var port = SerialPortDisplayPort.CreatePort("COM5");

        Assert.Equal("COM5", port.PortName);
        Assert.Equal(115200, port.BaudRate);
        Assert.Equal(8, port.DataBits);
        Assert.Equal(Parity.None, port.Parity);
        Assert.Equal(StopBits.One, port.StopBits);
        Assert.False(port.DtrEnable); // opening must not reset the board
        Assert.False(port.RtsEnable);
        Assert.Equal("\n", port.NewLine);
        Assert.False(port.IsOpen);
    }
}
