using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace AIMonitorMini.Infrastructure.Tests.Spec.Build;

/// <summary>
/// Parses a PowerShell script with the language parser in a child powershell.exe and returns its facts as JSON.
/// The script itself is never executed.
/// </summary>
internal static class PsAst
{
    private const string Snippet = @"
$ErrorActionPreference = 'Stop'
$t = $null; $e = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($env:AIMM_SCRIPT, [ref]$t, [ref]$e)
$cmds = @($ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.CommandAst] }, $true) | ForEach-Object {
    [pscustomobject]@{
        name = [string]$_.GetCommandName()
        op = [string]$_.InvocationOperator
        first = [string]$_.CommandElements[0].Extent.Text
        args = @($_.CommandElements | ForEach-Object { [string]$_.Extent.Text })
        start = $_.Extent.StartOffset
        end = $_.Extent.EndOffset
    }
})
$ifs = @($ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.IfStatementAst] }, $true) | ForEach-Object {
    foreach ($c in $_.Clauses) {
        $bin = $c.Item1.Find({ param($x) $x -is [System.Management.Automation.Language.BinaryExpressionAst] }, $true)
        [pscustomobject]@{
            cond = [string]$c.Item1.Extent.Text
            body = [string]$c.Item2.Extent.Text
            start = $_.Extent.StartOffset
            bodyStart = $c.Item2.Extent.StartOffset
            bodyEnd = $c.Item2.Extent.EndOffset
            hasThrow = ($c.Item2.FindAll({ param($x) $x -is [System.Management.Automation.Language.ThrowStatementAst] }, $true).Count -gt 0)
            throwText = [string](($c.Item2.FindAll({ param($x) $x -is [System.Management.Automation.Language.ThrowStatementAst] }, $true) | ForEach-Object { $_.Extent.Text }) -join '|')
            op = if ($bin) { [string]$bin.Operator } else { '' }
            left = if ($bin) { [string]$bin.Left.Extent.Text } else { '' }
            right = if ($bin) { [string]$bin.Right.Extent.Text } else { '' }
        }
    }
})
$assigns = @($ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.AssignmentStatementAst] }, $true) | ForEach-Object {
    [pscustomobject]@{ left = [string]$_.Left.Extent.Text; right = [string]$_.Right.Extent.Text; start = $_.Extent.StartOffset }
})
[pscustomobject]@{ errors = @($e).Count; commands = $cmds; ifs = $ifs; assigns = $assigns } | ConvertTo-Json -Depth 6 -Compress
";


    private const string TextSnippet = @"
$ErrorActionPreference = 'Stop'
$t = $null; $e = $null
$ast = [System.Management.Automation.Language.Parser]::ParseInput($env:AIMM_TEXT, [ref]$t, [ref]$e)
$strs = @($ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.StringConstantExpressionAst] }, $true) | ForEach-Object { [string]$_.Value })
$msgs = @($e | ForEach-Object { [string]$_.Message })
[pscustomobject]@{ errors = @($e).Count; messages = $msgs; strings = $strs } | ConvertTo-Json -Depth 4 -Compress
";

    public static JsonDocument ParseText(string host, string text)
    {
        var exe = FindOnPath(host) ?? throw new FileNotFoundException(host);
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(TextSnippet)) })
        {
            psi.ArgumentList.Add(a);
        }

        psi.Environment["AIMM_TEXT"] = text;
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(60_000))
        {
            p.Kill(true);
            throw new TimeoutException("PowerShell parser host did not finish");
        }

        var o = stdout.Result.Trim();
        Assert.True(o.StartsWith('{'), "parser host failed: " + stderr.Result + o);
        return JsonDocument.Parse(o);
    }

    public static string? FindOnPath(string exe) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Where(d => d.Length > 0)
            .Select(d => Path.Combine(d.Trim('"'), exe))
            .FirstOrDefault(File.Exists);

    public static JsonDocument Parse(string host, string scriptPath)
    {
        var exe = FindOnPath(host) ?? throw new FileNotFoundException(host);
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(Snippet)) })
        {
            psi.ArgumentList.Add(a);
        }

        psi.Environment["AIMM_SCRIPT"] = scriptPath;
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(60_000))
        {
            p.Kill(true);
            throw new TimeoutException("PowerShell parser host did not finish");
        }

        var text = stdout.Result.Trim();
        Assert.True(text.StartsWith('{'), "parser host failed: " + stderr.Result + text);
        return JsonDocument.Parse(text);
    }

    public static IEnumerable<JsonElement> Items(JsonDocument d, string name)
    {
        var e = d.RootElement.GetProperty(name);
        return e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().ToList() : [e];
    }

    public static string Str(this JsonElement e, string prop) => e.GetProperty(prop).GetString() ?? "";

    public static List<string> Args(this JsonElement e) =>
        e.GetProperty("args").ValueKind == JsonValueKind.Array
            ? e.GetProperty("args").EnumerateArray().Select(a => a.GetString() ?? "").ToList()
            : [e.GetProperty("args").GetString() ?? ""];
}

/// <summary>Skips (reported as Skipped, not passed) when PowerShell 7 is not installed.</summary>
public sealed class RequiresPwshFactAttribute : FactAttribute
{
    public RequiresPwshFactAttribute()
    {
        if (PsAst.FindOnPath("pwsh.exe") is null)
        {
            Skip = "pwsh.exe (PowerShell 7) not found on PATH";
        }
    }
}
