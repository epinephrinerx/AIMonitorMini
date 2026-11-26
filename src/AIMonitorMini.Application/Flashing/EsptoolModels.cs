using System.Text.RegularExpressions;

namespace AIMonitorMini.Application.Flashing;

public sealed record EsptoolRunResult(
    int ExitCode,
    string Log,
    bool TimedOut = false,
    bool ExecutableMissing = false,
    bool StartFailed = false);

public interface IEsptoolRunner
{
    Task<EsptoolRunResult> RunAsync(
        string esptoolPath,
        string portName,
        string binPath,
        Action<int>? onProgress = null,
        Action<string>? onLogLine = null,
        CancellationToken cancellationToken = default);
}

public static class EsptoolArguments
{
    public static IReadOnlyList<string> Build(string portName, string binPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(portName);
        ArgumentException.ThrowIfNullOrWhiteSpace(binPath);

        return
        [
            "--chip",
            "esp32",
            "--port",
            portName,
            "--baud",
            "460800",
            "write-flash",
            "0x0",
            binPath,
        ];
    }
}

public static partial class EsptoolProgress
{
    public static bool TryParse(string? line, out int percent)
    {
        percent = 0;
        if (string.IsNullOrEmpty(line))
        {
            return false;
        }

        var match = ProgressRegex().Match(line);
        if (!match.Success || !int.TryParse(match.Groups[1].Value, out var value))
        {
            return false;
        }

        percent = Math.Clamp(value, 0, 100);
        return true;
    }

    [GeneratedRegex(@"\((\d{1,3}) ?%\)", RegexOptions.CultureInvariant)]
    private static partial Regex ProgressRegex();
}
