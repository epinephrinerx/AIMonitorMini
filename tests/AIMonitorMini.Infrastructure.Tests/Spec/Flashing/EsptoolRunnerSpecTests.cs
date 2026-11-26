using System.Diagnostics;
using System.Management;
using AIMonitorMini.Application.Flashing;
using AIMonitorMini.Infrastructure.Flashing;

namespace AIMonitorMini.Infrastructure.Tests.Spec.Flashing;

/// <summary>
/// SPEC F2, K14, K35.11. esptool is never run: a harmless batch file stands in for it (the runner only needs an
/// existing executable path; ProcessStartInfo launches .bat through cmd.exe without a shell window).
/// </summary>
public sealed class EsptoolRunnerSpecTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aimm-runner-" + Guid.NewGuid().ToString("N"));

    public EsptoolRunnerSpecTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string Bat(string name, params string[] lines)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllLines(path, ["@echo off", .. lines]);
        return path;
    }

    private static int CountProcessesWithCommandLine(string marker)
    {
        using var s = new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE Name = 'PING.EXE'");
        return s.Get().Cast<ManagementObject>().Count(o => (o["CommandLine"] as string ?? "").Contains(marker, StringComparison.Ordinal));
    }

    [Fact]
    public void Default_timeout_is_180_seconds() // SPEC F2 / K35.11
    {
        Assert.Equal(TimeSpan.FromSeconds(180), EsptoolProcessRunner.ProcessTimeout);
    }

    [Fact]
    public async Task Missing_executable_is_reported_without_starting_anything() // SPEC K14
    {
        var runner = new EsptoolProcessRunner(TimeSpan.FromSeconds(1));
        var r = await runner.RunAsync(@"C:\definitely\not\here\esptool.exe", "COM7", @"C:\fw\x.bin");
        Assert.True(r.ExecutableMissing);
        Assert.False(r.TimedOut);
        Assert.NotEqual(0, r.ExitCode);
    }

    [Fact]
    public async Task Constructor_timeout_is_honoured_and_whole_process_tree_is_killed() // SPEC F2 "timeout รวม 180 s -> kill", K14 "kill ทั้ง process tree", K35.11
    {
        // child "ping -n 37" is a grandchild of the runner's process: only a tree kill removes it
        var bat = Bat("esptool.bat", "echo started", "ping -n 37 127.0.0.1 >nul");
        var runner = new EsptoolProcessRunner(TimeSpan.FromSeconds(1));
        var sw = Stopwatch.StartNew();
        var r = await runner.RunAsync(bat, "COM7", @"C:\fw\x.bin");
        sw.Stop();

        Assert.True(r.TimedOut);
        Assert.False(r.ExecutableMissing);
        Assert.False(r.StartFailed);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(15), $"returned after {sw.Elapsed}; the 1 s constructor timeout was ignored");
        Assert.Contains("started", r.Log);

        for (var i = 0; i < 20 && CountProcessesWithCommandLine("-n 37") > 0; i++)
        {
            await Task.Delay(250); // process exit is asynchronous after Kill
        }

        Assert.Equal(0, CountProcessesWithCommandLine("-n 37"));
    }

    [Fact]
    public async Task Output_is_captured_line_by_line_which_requires_no_shell_execute() // SPEC F2: ProcessStartInfo, no shell
    {
        var bat = Bat("esptool.bat",
            "echo Connecting....",
            "echo Writing at 0x00010000... (42 %%)",
            "echo oops 1>&2",
            "echo Writing at 0x00020000... (100 %%)",
            "exit /b 3");
        var lines = new List<string>();
        var pct = new List<int>();
        var runner = new EsptoolProcessRunner(TimeSpan.FromSeconds(60));

        var r = await runner.RunAsync(bat, "COM7", @"C:\fw\x.bin", pct.Add, lines.Add);

        Assert.False(r.TimedOut);
        Assert.Equal(3, r.ExitCode); // exit code returned
        Assert.Contains("Connecting....", r.Log); // stdout
        Assert.Contains("oops", r.Log); // stderr
        Assert.Contains(lines, l => l.Contains("Connecting...."));
        Assert.Contains(lines, l => l.Contains("oops"));
        Assert.Equal([42, 100], pct.Order().ToList()); // F2: progress from "(NN %)" lines
    }

    [Fact]
    public async Task Arguments_are_passed_in_spec_order() // SPEC F2
    {
        var bat = Bat("esptool.bat", "echo %1 %2 %3 %4 %5 %6 %7 %8 %9");
        var runner = new EsptoolProcessRunner(TimeSpan.FromSeconds(60));
        var r = await runner.RunAsync(bat, "COM7", @"C:\fw\x.bin");
        Assert.Contains("--chip esp32 --port COM7 --baud 460800 write-flash 0x0 C:\\fw\\x.bin", r.Log);
    }

    [Fact]
    public async Task Caller_cancel_kills_the_process_and_throws() // SPEC K24.8
    {
        var bat = Bat("esptool.bat", "echo started", "ping -n 41 127.0.0.1 >nul");
        var runner = new EsptoolProcessRunner(TimeSpan.FromSeconds(60));
        using var cts = new CancellationTokenSource();
        var run = runner.RunAsync(bat, "COM7", @"C:\fw\x.bin", null, l => { if (l.Contains("started")) { cts.Cancel(); } }, cts.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

        for (var i = 0; i < 20 && CountProcessesWithCommandLine("-n 41") > 0; i++)
        {
            await Task.Delay(250);
        }

        Assert.Equal(0, CountProcessesWithCommandLine("-n 41"));
    }

    [Fact]
    public async Task Timeout_also_covers_output_reading_when_a_child_keeps_the_pipe_open() // SPEC K38.2
    {
        // The batch file stays alive while a child inherits stdout/stderr; the 1 s total timeout must still end the run.
        var bat = Bat("esptool.bat", "start /b ping -n 59 127.0.0.1", "ping -n 59 127.0.0.1 >nul");
        var runner = new EsptoolProcessRunner(TimeSpan.FromSeconds(1));
        var sw = Stopwatch.StartNew();
        var r = await runner.RunAsync(bat, "COM7", @"C:\fw\x.bin");
        sw.Stop();

        Assert.True(r.TimedOut);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"returned after {sw.Elapsed} (1 s timeout + at most 5 s drain)");
        for (var i = 0; i < 20 && CountProcessesWithCommandLine("-n 59") > 0; i++)
        {
            await Task.Delay(250);
        }

        Assert.Equal(0, CountProcessesWithCommandLine("-n 59"));
    }

    [Fact]
    public async Task Run_does_not_hang_when_the_process_exits_but_a_child_holds_the_pipe() // SPEC K38.2 (orphaned child)
    {
        var bat = Bat("esptool.bat", "start /b ping -n 47 127.0.0.1");
        var runner = new EsptoolProcessRunner(TimeSpan.FromSeconds(1));
        var sw = Stopwatch.StartNew();
        var r = await runner.RunAsync(bat, "COM7", @"C:\fw\x.bin");
        sw.Stop();

        Assert.True(r.TimedOut); // the total timeout covers reading, so an undrained pipe is a timeout
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"returned after {sw.Elapsed}");
        // The orphaned ping is not a descendant of the already exited batch file, so a tree kill cannot reach it;
        // it ends by itself after about 47 s. Not asserted.
    }
}
