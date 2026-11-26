namespace AIMonitorMini.Application.Display;

public sealed class FreePortSearch(ISerialDisplayPort port)
{
    private const int MaxProbeLines = 6;

    private readonly ISerialDisplayPort _port = port ?? throw new ArgumentNullException(nameof(port));

    public string? FindDisplay(IReadOnlyCollection<string> exclude)
    {
        ArgumentNullException.ThrowIfNull(exclude);

        IReadOnlyList<string> candidates;
        try
        {
            candidates = _port.GetPortNames();
        }
        catch (Exception)
        {
            return null;
        }

        var excluded = new HashSet<string>(exclude, StringComparer.OrdinalIgnoreCase);
        foreach (var name in candidates)
        {
            if (string.IsNullOrWhiteSpace(name) || excluded.Contains(name))
            {
                continue;
            }

            ISerialDisplayConnection? connection = null;
            try
            {
                connection = _port.Open(name);
                connection.WriteLine(DisplayFeed.PingLine);
                for (var i = 0; i < MaxProbeLines; i++)
                {
                    var reply = connection.ReadLine(DisplayFeed.ProbeTimeout);
                    if (reply is null)
                    {
                        break;
                    }

                    if (string.Equals(reply.Trim(), DisplayFeed.ExpectedPong, StringComparison.Ordinal))
                    {
                        return name;
                    }
                }
            }
            catch (Exception)
            {
                // Missing, busy or unrelated device: try the next one.
            }
            finally
            {
                SafeDispose(connection);
            }
        }

        return null;
    }

    private static void SafeDispose(IDisposable? disposable)
    {
        try
        {
            disposable?.Dispose();
        }
        catch (Exception)
        {
            // Closing a port whose device vanished can throw; nothing else to do.
        }
    }
}
