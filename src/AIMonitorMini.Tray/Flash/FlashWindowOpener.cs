namespace AIMonitorMini.Tray.Flash;

/// <summary>Binds the tray's <see cref="IFlashWindowOpener"/> (menu, --flash, second-instance event) to <see cref="FlashWindowHost"/>.</summary>
internal sealed class FlashWindowOpener(FlashDependencies dependencies) : IFlashWindowOpener
{
    private readonly FlashDependencies _dependencies = dependencies ?? throw new ArgumentNullException(nameof(dependencies));

    public bool IsSuspended => FlashWindowHost.IsSuspended;
    public void ShowOrActivate() => FlashWindowHost.ShowOrActivate(_dependencies);
}
