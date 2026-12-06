using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using AIMonitorMini.Application.Display;

namespace AIMonitorMini.Tray;

/// <summary>Asks for the CenterMonitor Bridge TCP port (R-MINI-011). The host is always 127.0.0.1.</summary>
internal sealed class BridgePortWindow : Window
{
    private readonly System.Windows.Controls.TextBox _text;
    private readonly TextBlock _error;

    public BridgePortWindow(int current)
    {
        Title = "CenterMonitor Bridge port";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        MinWidth = 340;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        var root = new StackPanel { Margin = new Thickness(12) };
        root.Children.Add(new TextBlock { Text = "TCP port on 127.0.0.1 (default " + BridgeEndpoint.DefaultPort.ToString(CultureInfo.InvariantCulture) + "):", Margin = new Thickness(0, 0, 0, 6) });
        _text = new System.Windows.Controls.TextBox { Text = current.ToString(CultureInfo.InvariantCulture), MaxLength = 5, Margin = new Thickness(0, 0, 0, 6) };
        root.Children.Add(_text);
        _error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 6) };
        root.Children.Add(_error);
        var buttons = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var ok = new System.Windows.Controls.Button { Content = "OK", MinWidth = 80, IsDefault = true, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(4, 0, 0, 0) };
        ok.Click += (_, _) => Accept();
        var cancel = new System.Windows.Controls.Button { Content = "Cancel", MinWidth = 80, IsCancel = true, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(4, 0, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        root.Children.Add(buttons);
        Content = root;
        Loaded += (_, _) => { _text.Focus(); _text.SelectAll(); };
    }

    /// <summary>The accepted port, or null when cancelled.</summary>
    public int? Port { get; private set; }

    private void Accept()
    {
        if (BridgeEndpoint.ParsePortText(_text.Text) is not { } port)
        {
            _error.Text = "Enter a number from 1 to 65535.";
            _error.Visibility = Visibility.Visible;
            return;
        }

        Port = port;
        DialogResult = true;
    }
}
