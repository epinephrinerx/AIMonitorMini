using System.Text;

namespace AIMonitorMini.Infrastructure.Logging;

/// <summary>Small rolling UTF-8 log that keeps one backup and never writes credential data by itself.</summary>
public sealed class FileLog(string path, long maxBytes = 1_048_576) : IDisposable
{
    private readonly object _gate = new();
    private bool _disposed;

    public void Write(string message) => Write("INFO", message, null);
    public void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private void Write(string level, string message, Exception? exception)
    {
        ArgumentNullException.ThrowIfNull(message);
        lock (_gate)
        {
            if (_disposed) return;
            try
            {
                var line = $"{DateTimeOffset.Now:O} [{level}] {message}{(exception is null ? "" : " " + exception.GetType().Name)}{Environment.NewLine}";
                var bytes = Encoding.UTF8.GetBytes(line);
                if (bytes.Length > maxBytes)
                {
                    var textBudget = Math.Max(0, (int)Math.Min(int.MaxValue, maxBytes));
                    var builder = new StringBuilder();
                    var usedBytes = 0;
                    foreach (var rune in line.EnumerateRunes())
                    {
                        if (usedBytes + rune.Utf8SequenceLength > textBudget) break;
                        builder.Append(rune.ToString());
                        usedBytes += rune.Utf8SequenceLength;
                    }
                    bytes = Encoding.UTF8.GetBytes(builder.ToString());
                }
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                if (File.Exists(path) && new FileInfo(path).Length + bytes.Length > maxBytes)
                {
                    var backup = path + ".1";
                    if (File.Exists(backup)) File.Delete(backup);
                    File.Move(path, backup);
                }
                File.AppendAllBytes(path, bytes);
            }
            catch { /* Logging must never take down the tray process. */ }
        }
    }

    public void Dispose() { lock (_gate) _disposed = true; }
}
