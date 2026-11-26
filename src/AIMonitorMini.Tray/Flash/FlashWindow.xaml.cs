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
        await _viewModel.CheckOnlineAsync();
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
        _viewModel.RefreshPorts();
    }

    private async void OnCheckOnlineClick(object sender, RoutedEventArgs e)
    {
        await _viewModel.CheckOnlineAsync();
    }

    private async void OnFlashBundledClick(object sender, RoutedEventArgs e)
    {
        if (!ConfirmFlash())
        {
            return;
        }

        await _viewModel.FlashBundledAsync();
    }

    private async void OnFlashOnlineClick(object sender, RoutedEventArgs e)
    {
        if (!ConfirmFlash())
        {
            return;
        }

        await _viewModel.DownloadAndFlashOnlineAsync();
    }

    private void OnCopyLogClick(object sender, RoutedEventArgs e)
    {
        System.Windows.Clipboard.SetText(_viewModel.LogText);
    }

    private void OnDriverLinkNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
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
