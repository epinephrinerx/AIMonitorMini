using System.IO;
using System.Reflection;
using System.Text;

namespace AIMonitorMini.Tray.Presentation;

internal static class AboutText
{
    private const int MaxBytes = 1024 * 1024;

    internal static string Version(string appVersion, string? bundledFirmware) =>
        $"AIMonitor Mini {appVersion}\nBundled firmware: {(string.IsNullOrWhiteSpace(bundledFirmware) ? "none" : bundledFirmware)}";

    internal static string AppVersion(Assembly assembly)
    {
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(version)) return "unknown";
        var plus = version.IndexOf('+');
        return plus >= 0 ? version[..plus] : version;
    }

    internal static string LoadDocument(string directory, string fileName)
    {
        try
        {
            using var stream = new FileStream(Path.Combine(directory, fileName), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var buffer = new byte[MaxBytes];
            var read = 0;
            while (read < MaxBytes)
            {
                var n = stream.Read(buffer, read, MaxBytes - read);
                if (n == 0) break;
                read += n;
            }
            return Encoding.UTF8.GetString(buffer, 0, read);
        }
        catch (Exception)
        {
            return $"{fileName} was not found.";
        }
    }
}
