using System.Diagnostics;
using AIMonitorMini.Application.Login;

namespace AIMonitorMini.Infrastructure.Login;

/// <summary>Starts a validated login command in a fresh console. Process startup is injectable for tests.</summary>
public sealed class ConsoleLoginLauncher : ILoginLauncher
{
    private readonly Func<ProcessStartInfo, bool> _start;
    public ConsoleLoginLauncher(Func<ProcessStartInfo, bool>? start = null) => _start = start ?? Start;

    public bool TryLaunch(LoginCommand? command)
    {
        var arguments = LoginCommandLine.Build(command);
        if (arguments is null) return false;
        try
        {
            return _start(new ProcessStartInfo
            {
                FileName = Environment.GetEnvironmentVariable("COMSPEC") ?? "cmd.exe",
                Arguments = arguments,
                UseShellExecute = true,
                CreateNoWindow = false,
            });
        }
        catch { return false; }
    }

    private static bool Start(ProcessStartInfo startInfo) => Process.Start(startInfo) is not null;
}
