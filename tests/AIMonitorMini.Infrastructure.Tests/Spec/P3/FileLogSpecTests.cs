using System.Text;
using AIMonitorMini.Infrastructure.Logging;

namespace AIMonitorMini.Infrastructure.Tests.Spec.P3;

/// <summary>
/// SPEC T8 (§4) + K29: FileLog(string path, long maxBytes = 1 MB); file never exceeds the cap, rotates to
/// `path.1` (one generation, older .1 replaced), never throws on IO failure. Temp dirs only.
/// </summary>
public sealed class FileLogSpecTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aimini-filelog-" + Guid.NewGuid().ToString("N"));

    public FileLogSpecTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    // ASSUMED (K29 does not name it): instance method `void Write(string message)`; implementation may add a timestamp.
    private static void Log(FileLog log, string message) => log.Write(message);

    private static string Read(string path) => File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : "";

    [Fact]
    public void Write_AppendsLines_InOrder()
    {
        var path = Path.Combine(_dir, "mini.log");
        var log = new FileLog(path);

        Log(log, "first-line");
        Log(log, "second-line");

        var text = Read(path);
        Assert.Contains("first-line", text);
        Assert.Contains("second-line", text);
        Assert.True(text.IndexOf("first-line", StringComparison.Ordinal) < text.IndexOf("second-line", StringComparison.Ordinal));
        Assert.False(File.Exists(path + ".1")); // small log: no rotation
    }

    [Fact]
    public void Write_CreatesMissingDirectory() // inferred from T8 path ...\logs\mini.log on a fresh machine; see Q5
    {
        var path = Path.Combine(_dir, "a", "b", "mini.log");
        Log(new FileLog(path), "hello");
        Assert.Contains("hello", Read(path));
    }

    [Fact]
    public void Write_Exceeding_MaxBytes_RotatesToDotOne_AndMainStaysWithinCap()
    {
        var path = Path.Combine(_dir, "mini.log");
        const long cap = 400;
        var log = new FileLog(path, cap);

        for (var i = 0; i < 30; i++)
        {
            Log(log, $"line-{i:D3}-" + new string('x', 30));
            Assert.True(new FileInfo(path).Length <= cap, $"main exceeded cap after write {i}"); // SPEC T8: never above max
        }

        Assert.True(File.Exists(path + ".1")); // SPEC T8: rotated to <path>.1
        Assert.True(new FileInfo(path + ".1").Length <= cap);
        Assert.Contains("line-029-", Read(path));            // newest stays in the live file
        Assert.DoesNotContain("line-029-", Read(path + ".1"));
    }

    [Fact]
    public void Rotation_KeepsOneGeneration_OlderDotOneIsReplaced_NoDotTwo()
    {
        var path = Path.Combine(_dir, "mini.log");
        var log = new FileLog(path, 300);

        for (var i = 0; i < 100; i++)
        {
            Log(log, $"entry-{i:D3}-" + new string('y', 30));
        }

        Assert.True(File.Exists(path + ".1"));
        Assert.False(File.Exists(path + ".2"));                       // SPEC T8: one generation only
        Assert.Equal(["mini.log", "mini.log.1"], Directory.GetFiles(_dir).Select(f => Path.GetFileName(f)!).OrderBy(n => n).ToArray());
        var all = Read(path) + Read(path + ".1");
        Assert.DoesNotContain("entry-000-", all);                     // oldest generation was replaced, not kept
        Assert.Contains("entry-099-", Read(path));
    }

    [Fact]
    public void DefaultCap_Is1MB()
    {
        var path = Path.Combine(_dir, "mini.log");
        var log = new FileLog(path);
        var line = new string('z', 1000);

        for (var i = 0; i < 2300; i++) // ~2.3 MB total
        {
            Log(log, line);
        }

        Assert.True(new FileInfo(path).Length <= 1024 * 1024); // SPEC T8: <= 1 MB
        Assert.True(File.Exists(path + ".1"));                 // total volume exceeded the cap -> rotated
    }

    [Fact]
    public void ExistingLargeFile_IsRotatedOnNextWrite_NotGrownBeyondCap()
    {
        var path = Path.Combine(_dir, "mini.log");
        File.WriteAllText(path, new string('o', 350)); // pre-existing content from a previous launch
        var log = new FileLog(path, 400);

        Log(log, new string('n', 100));

        Assert.True(new FileInfo(path).Length <= 400);        // SPEC T8: would exceed -> rotate first
        Assert.StartsWith("ooo", Read(path + ".1"));
    }

    [Fact]
    public void Size_IsCountedInUtf8Bytes_NotChars()
    {
        var path = Path.Combine(_dir, "mini.log");
        const long cap = 300;
        var log = new FileLog(path, cap);

        for (var i = 0; i < 20; i++)
        {
            Log(log, new string('€', 20)); // 20 chars but 60 UTF-8 bytes each
            Assert.True(new FileInfo(path).Length <= cap); // SPEC K31.5: bytes, not chars
        }

        Assert.True(File.Exists(path + ".1"));
    }

    [Fact]
    public void SingleLineLargerThanCap_RotatesFirst_ThenWritesTruncatedToCap()
    {
        var path = Path.Combine(_dir, "mini.log");
        const long cap = 200;
        var log = new FileLog(path, cap);
        Log(log, "before-big");

        Log(log, new string('B', 5000));

        Assert.Contains("before-big", Read(path + ".1")); // SPEC K31.5: rotate first
        Assert.True(new FileInfo(path).Length <= cap);     // then the line is cut to the cap
        Assert.Contains("BBBB", Read(path));
    }

    [Fact]
    public void Write_NeverThrows_WhenDirectoryCannotBeCreated()
    {
        var blocker = Path.Combine(_dir, "blocker");
        File.WriteAllText(blocker, "i am a file");
        var log = new FileLog(Path.Combine(blocker, "sub", "mini.log")); // parent is a file -> IO failure

        var ex = Record.Exception(() => Log(log, "x")); // SPEC T8: logging must never crash the app
        Assert.Null(ex);
    }

    [Fact]
    public void Write_NeverThrows_WhenFileIsLockedByAnotherProcess()
    {
        var path = Path.Combine(_dir, "mini.log");
        File.WriteAllText(path, "");
        using var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var log = new FileLog(path);

        Assert.Null(Record.Exception(() => Log(log, "x")));
    }

    [Fact]
    public void Write_NeverThrows_WhenDotOneCannotBeReplaced()
    {
        var path = Path.Combine(_dir, "mini.log");
        Directory.CreateDirectory(path + ".1"); // rotation target is a directory -> move/delete fails
        var log = new FileLog(path, 100);

        Assert.Null(Record.Exception(() =>
        {
            for (var i = 0; i < 10; i++) Log(log, new string('q', 40));
        }));
    }

    [Fact]
    public void Write_ConcurrentCallers_DoNotThrow()
    {
        var path = Path.Combine(_dir, "mini.log");
        var log = new FileLog(path, 2000);

        var ex = Record.Exception(() => Parallel.For(0, 200, i => Log(log, $"p-{i}-" + new string('c', 20))));

        Assert.Null(ex);
        Assert.True(new FileInfo(path).Length <= 2000);
    }

    [Fact]
    public void DefaultCap_IsExactly1048576_NotMore()
    {
        var path = Path.Combine(_dir, "mini.log");
        var log = new FileLog(path);
        var line = new string('z', 1000);

        for (var i = 0; i < 1200; i++) // about 1.2 MB: above 1,048,576 bytes, far below 2 MB
        {
            Log(log, line);
        }

        Assert.True(File.Exists(path + ".1"));                 // SPEC K42.1/M17: rotated once past 1 MB
        Assert.True(new FileInfo(path).Length <= 1_048_576);
    }

    [Fact]
    public void Error_LogsExceptionTypeNameOnly_NotMessageOrStack()
    {
        var path = Path.Combine(_dir, "mini.log");
        var log = new FileLog(path);
        Exception ex;
        try { throw new InvalidOperationException("SECRET-MARKER-7f3a token=abc"); }
        catch (Exception caught) { ex = caught; }

        log.Error("operation failed", ex);

        var text = Read(path);
        Assert.Contains("operation failed", text);
        Assert.Contains("InvalidOperationException", text);      // SPEC T8/K42.1/M18: type name only
        Assert.DoesNotContain("SECRET-MARKER", text);
        Assert.DoesNotContain("token=abc", text);
        Assert.DoesNotContain(" at AIMonitorMini", text);        // no stack trace
        Assert.DoesNotContain("StackTrace", text);
    }
}
