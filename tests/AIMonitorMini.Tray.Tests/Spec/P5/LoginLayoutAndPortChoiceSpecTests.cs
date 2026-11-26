using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using SystemColors = System.Windows.SystemColors;
using AIMonitorMini.Application.Flashing;
using AIMonitorMini.Application.Login;
using AIMonitorMini.Tray;
using AIMonitorMini.Tray.Flash;
using AIMonitorMini.Tray.Presentation;

namespace AIMonitorMini.Tray.Tests.Spec.P5;

/// <summary>
/// SPEC_MINI 31.1 L1-L4 (+K44.1) LoginLayout and 31.6 K44.13 PortChoice.DisplayLabel. WPF objects are built on an STA
/// thread; nothing is shown. Compiles only once the P5 API exists.
/// </summary>
public sealed class LoginLayoutAndPortChoiceSpecTests
{
    private static void Sta(Action body)
    {
        Exception? error = null;
        var t = new Thread(() =>
        {
            try { body(); } catch (Exception e) { error = e; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error is not null)
        {
            throw new Xunit.Sdk.XunitException("STA body failed: " + error);
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T hit)
            {
                yield return hit;
            }

            foreach (var d in Descendants<T>(child))
            {
                yield return d;
            }
        }
    }

    private static LoginStatusRowViewModel Row(string provider = "claude", bool canLogIn = true) =>
        new(new LoginStatus(provider, LoginState.NotSignedIn, "detail", null), canLogIn);

    [Fact]
    public void Constants_match_the_spec() // L2/L4
    {
        Assert.Equal(96d, LoginLayout.ButtonWidth);
        Assert.Equal(32d, LoginLayout.ButtonHeight);
        Assert.Equal(new Thickness(12, 4, 12, 4), LoginLayout.ButtonPadding);
    }

    [Fact]
    public void BuildRow_returns_a_border_with_the_specified_frame() // L1
    {
        Sta(() =>
        {
            var border = LoginLayout.BuildRow(Row(), _ => { });

            Assert.Equal(new Thickness(1), border.BorderThickness);
            Assert.Equal(new CornerRadius(4), border.CornerRadius);
            Assert.Equal(new Thickness(10), border.Padding);
            Assert.Equal(new Thickness(0, 0, 0, 8), border.Margin);
            Assert.Equal(SystemColors.ActiveBorderBrush, border.BorderBrush);
        });
    }

    [Theory]
    [InlineData("claude")]
    [InlineData("openai")]
    [InlineData("agy")]
    public void BuildRow_contains_a_fixed_size_right_aligned_Log_in_button(string provider) // L2
    {
        Sta(() =>
        {
            var border = LoginLayout.BuildRow(Row(provider), _ => { });

            var button = Descendants<Button>(border).Single();
            Assert.Equal("Log in", button.Content);
            Assert.Equal(96d, button.Width);
            Assert.Equal(32d, button.Height);
            Assert.Equal(new Thickness(12, 4, 12, 4), button.Padding);
            Assert.Equal(HorizontalAlignment.Right, button.HorizontalAlignment);
            Assert.Equal(VerticalAlignment.Center, button.VerticalAlignment);
        });
    }

    [Fact]
    public void BuildRow_row_text_has_no_fixed_440_width() // L2: "เลิก fix ความกว้าง 440"
    {
        Sta(() =>
        {
            var border = LoginLayout.BuildRow(Row(), _ => { });

            Assert.DoesNotContain(Descendants<FrameworkElement>(border), e => e.Width == 440d);
            Assert.NotEqual(440d, border.Width);
        });
    }

    [Fact]
    public void BuildRow_button_honours_CanLogIn()
    {
        Sta(() =>
        {
            var off = Descendants<Button>(LoginLayout.BuildRow(Row(canLogIn: false), _ => { })).Single();
            var on = Descendants<Button>(LoginLayout.BuildRow(Row(canLogIn: true), _ => { })).Single();

            Assert.False(off.IsEnabled);
            Assert.True(on.IsEnabled);
        });
    }

    // ---------- PortChoice.DisplayLabel (K44.13) ----------

    private static readonly BoardPort Likely = new("COM5", "USB Serial", true);
    private static readonly BoardPort Plain = new("COM6", "Communications Port", false);

    [Theory]
    [InlineData(PortAvailability.Free, " — free")]
    [InlineData(PortAvailability.Busy, " — in use")]
    [InlineData(PortAvailability.Unavailable, " — unavailable")]
    [InlineData(PortAvailability.UsedByMini, " — used by AIMonitor Mini")]
    public void DisplayLabel_appends_the_exact_suffix(PortAvailability availability, string suffix)
    {
        Assert.Equal(Likely.DisplayLabel + suffix, new PortChoice(Likely, availability).DisplayLabel);
        Assert.Equal(Plain.DisplayLabel + suffix, new PortChoice(Plain, availability).DisplayLabel);
    }

    [Fact]
    public void DisplayLabel_has_no_suffix_when_availability_is_null()
    {
        Assert.Equal(Likely.DisplayLabel, new PortChoice(Likely, null).DisplayLabel);
    }

    [Fact]
    public void DisplayLabel_keeps_the_board_marker_from_the_port_label()
    {
        Assert.Equal("COM5 — USB Serial (ESP32 board?) — free", new PortChoice(Likely, PortAvailability.Free).DisplayLabel);
    }

    // ---------- L3 + K49.1: the real LoginWindow (built on STA, never shown) ----------

    [Fact]
    public void Refresh_button_has_the_same_size_and_padding_as_Log_in() // L3
    {
        Sta(() =>
        {
            var window = new LoginWindow(new Spec.TrayAdapter.LoginHarness().Vm);

            var refresh = Descendants<Button>(window).Single(b => Equals(b.Content, "Refresh"));
            Assert.Equal(96d, refresh.Width);
            Assert.Equal(32d, refresh.Height);
            Assert.Equal(new Thickness(12, 4, 12, 4), refresh.Padding);
        });
    }

    [Fact]
    public void Login_window_sizes_to_content_in_height_with_fixed_width_and_min_height() // K49.1
    {
        Sta(() =>
        {
            var window = new LoginWindow(new Spec.TrayAdapter.LoginHarness().Vm);

            Assert.Equal(SizeToContent.Height, window.SizeToContent);
            Assert.Equal(540d, window.Width);
            Assert.Equal(200d, window.MinHeight);
        });
    }
}
