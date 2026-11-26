namespace AIMonitorMini.Application.Display;

public interface IDisplayFeedControl
{
    Task SuspendAsync(CancellationToken cancellationToken = default);

    void Resume();
}
