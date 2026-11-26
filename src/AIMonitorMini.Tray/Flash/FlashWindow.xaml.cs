using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;

namespace AIMonitorMini.Tray.Flash;

public partial class FlashWindow : Window
{
    private readonly FlashViewModel _viewModel;
    public bool IsFeedSuspended => _viewModel.IsFeedSuspended;

    public FlashWindow(FlashDependencies dependencies)
    {
        InitializeComponent();
        _viewModel = new FlashViewModel(dependencies);
        _viewModel.AskBusyPort = AskBusyPortAsync;
        _viewModel.AskForceClose = AskForceCloseAsync;
        DataContext = _viewModel;
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.CheckOnlineAsync();
        }
        catch (Exception ex)
        {
            HandleHandlerError("Check online failed", ex);
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_viewModel.IsFlashing)
        {
            System.Windows.MessageBox.Show(
                this,
                "Flashing is in progress. Wait until it finishes before closing this window.",
                "AIMonitor Mini",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            e.Cancel = true;
        }
    }

    private void OnRefreshPortsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            _viewModel.RefreshPorts();
        }
        catch (Exception ex)
        {
            HandleHandlerError("Refresh ports failed", ex);
        }
    }

    private async void OnCheckOnlineClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.CheckOnlineAsync();
        }
        catch (Exception ex)
        {
            HandleHandlerError("Check online failed", ex);
        }
    }

    private async void OnFindFreePortsClick(object sender, RoutedEventArgs e)
    {
        try { await _viewModel.FindFreePortsAsync(); }
        catch (Exception ex) { HandleHandlerError("Port scan failed", ex); }
    }

    private async void OnFlashBundledClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var confirmedPort = _viewModel.SelectedPort?.PortName;
            if (!ConfirmFlash(confirmedPort))
            {
                return;
            }

            await _viewModel.FlashBundledAsync(confirmedPort);
        }
        catch (Exception ex)
        {
            HandleHandlerError("Flash failed", ex);
        }
    }

    private async void OnFlashOnlineClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var confirmedPort = _viewModel.SelectedPort?.PortName;
            if (!ConfirmFlash(confirmedPort))
            {
                return;
            }

            await _viewModel.DownloadAndFlashOnlineAsync(confirmedPort);
        }
        catch (Exception ex)
        {
            HandleHandlerError("Flash failed", ex);
        }
    }

    private void OnCopyLogClick(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(_viewModel.LogText);
        }
        catch (Exception ex)
        {
            HandleHandlerError("Could not copy log", ex);
        }
    }

    private void OnDriverLinkNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            e.Handled = true;
        }
        catch (Exception ex)
        {
            HandleHandlerError("Could not open driver link", ex);
        }
    }

    private void HandleHandlerError(string prefix, Exception ex)
    {
        var message = prefix + " (" + ex.GetType().Name + ").";
        _viewModel.ReportError(message);
        System.Windows.MessageBox.Show(
            this,
            message,
            "AIMonitor Mini",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private bool ConfirmFlash(string? portName)
    {
        if (string.IsNullOrWhiteSpace(portName))
        {
            return false;
        }

        var result = System.Windows.MessageBox.Show(
            this,
            $"This replaces the firmware on the board at {portName}. Continue?",
            "Confirm Flash",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        return result == MessageBoxResult.Yes;
    }

    private Task<AIMonitorMini.Tray.Presentation.BusyPortChoice> AskBusyPortAsync(IReadOnlyList<string> ports)
    {
        var message = $"AIMonitor may be using the display port ({string.Join(", ", ports)}). What would you like to do?";
        var dialog = new Window { Owner = this, Title = "AIMonitor Mini", Width = 430, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false };
        var root = new System.Windows.Controls.StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new System.Windows.Controls.TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) });
        var buttons = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var result = AIMonitorMini.Tray.Presentation.BusyPortChoice.DoNothing;
        void Add(string text, AIMonitorMini.Tray.Presentation.BusyPortChoice choice) { var button = new System.Windows.Controls.Button { Content = text, Margin = new Thickness(4, 0, 0, 0), Padding = new Thickness(8, 4, 8, 4), MinWidth = 90 }; button.Click += (_, _) => { result = choice; dialog.Close(); }; buttons.Children.Add(button); }
        Add("Close AIMonitor", AIMonitorMini.Tray.Presentation.BusyPortChoice.CloseMonitor);
        Add("Find another port", AIMonitorMini.Tray.Presentation.BusyPortChoice.FindAnotherPort);
        Add("Cancel", AIMonitorMini.Tray.Presentation.BusyPortChoice.DoNothing);
        root.Children.Add(buttons); dialog.Content = root; dialog.ShowDialog(); return Task.FromResult(result);
    }

    private Task<bool> AskForceCloseAsync()
    {
        var dialog = new Window { Owner = this, Title = "AIMonitor Mini", Width = 430, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false };
        var root = new System.Windows.Controls.StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new System.Windows.Controls.TextBlock { Text = "AIMonitor did not close. Force it to close?", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) });
        var buttons = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var force = false;
        void Add(string text, bool value) { var button = new System.Windows.Controls.Button { Content = text, Margin = new Thickness(4, 0, 0, 0), Padding = new Thickness(8, 4, 8, 4), MinWidth = 90 }; button.Click += (_, _) => { force = value; dialog.Close(); }; buttons.Children.Add(button); }
        Add("Force close", true); Add("Cancel", false); root.Children.Add(buttons); dialog.Content = root; dialog.ShowDialog();
        return Task.FromResult(force);
    }
}
