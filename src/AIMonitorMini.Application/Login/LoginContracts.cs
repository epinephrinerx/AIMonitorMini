using AIMonitorMini.Domain;

namespace AIMonitorMini.Application.Login;

public enum LoginState { Checking, SignedIn, NotSignedIn, Expired, ToolMissing, Unknown }
public sealed record LoginCommand(string ExecutablePath, IReadOnlyList<string> Arguments);
public sealed record LoginStatus(string ProviderId, LoginState State, string Detail, LoginCommand? LoginCommand);

public interface ILoginStatusProvider
{
    Task<IReadOnlyList<LoginStatus>> GetStatusesAsync(IReadOnlyDictionary<string, ProviderSnapshot>? latest, CancellationToken ct);
}

public interface ILoginLauncher { bool TryLaunch(LoginCommand command); }

public static class LoginCommandLine
{
    private static readonly char[] Unsafe = ['"', '&', '|', '<', '>', '^', '%'];

    public static string? Build(LoginCommand? command)
    {
        if (command is null) return null;
        if (string.IsNullOrWhiteSpace(command.ExecutablePath) || !Path.IsPathFullyQualified(command.ExecutablePath)
            || command.ExecutablePath.IndexOfAny(Unsafe) >= 0 || !File.Exists(command.ExecutablePath)
            || command.Arguments is null || command.Arguments.Any(a => a is null || a.IndexOfAny(Unsafe) >= 0)) return null;
        var allowed = command.Arguments.Count == 0
            || command.Arguments.SequenceEqual(["login"], StringComparer.Ordinal)
            || command.Arguments.SequenceEqual(["auth", "login"], StringComparer.Ordinal);
        if (!allowed) return null;
        return $"/k \"\"{command.ExecutablePath}\"{(command.Arguments.Count == 0 ? "" : " " + string.Join(" ", command.Arguments))}\"";
    }
}
