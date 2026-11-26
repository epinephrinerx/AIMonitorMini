using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;

namespace AIMonitorMini.Tray.Flash;

public partial class FlashWindow : Window
{
    private readonly FlashViewModel _viewModel;

    public FlashWindow(FlashDependencies dependencies)
    {
        InitializeComponent();
        _viewModel = new FlashViewModel(dependencies);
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
            if (!ConfirmFlash())
            {
                return;
            }

            await _viewModel.FlashBundledAsync();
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
            if (!ConfirmFlash())
            {
                return;
            }

            await _viewModel.DownloadAndFlashOnlineAsync();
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
        var message = $"{prefix}: {ex.Message}";
        _viewModel.ReportError(message);
        System.Windows.MessageBox.Show(
            this,
            message,
            "AIMonitor Mini",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private bool ConfirmFlash()
    {
        var portName = _viewModel.SelectedPort?.PortName;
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
}
