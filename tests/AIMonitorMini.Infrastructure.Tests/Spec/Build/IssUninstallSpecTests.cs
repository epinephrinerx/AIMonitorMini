using System.Text.Json;
using System.Text.RegularExpressions;

namespace AIMonitorMini.Infrastructure.Tests.Spec.Build;

/// <summary>SPEC K40 (replaces K38.1's method): esptool is stopped only under {app}, from [Code], without wildcards.</summary>
public sealed class IssUninstallSpecTests
{
    private static string Iss() => File.ReadAllText(Path.Combine(BuildArtifactsSpecTests.Root(), "installer", "AIMonitorMini.iss"));

    private static string Section(string name)
    {
        var m = Regex.Match(Iss(), @"^\[" + name + @"\]\s*$(.*?)(?=^\[|\z)", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        Assert.True(m.Success, $"section [{name}] missing");
        return m.Groups[1].Value;
    }

    private static List<string> Active(string text) =>
        text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith(';') && !l.StartsWith("//")).ToList();

    /// <summary>The body of the [Code] branch that handles usUninstall (not usPostUninstall).</summary>
    private static string UninstallStepBody()
    {
        var code = string.Join("\n", Active(Section("Code")));
        var m = Regex.Match(code, @"\busUninstall\b(.*?)(?=\busPostUninstall\b|\z)", RegexOptions.Singleline);
        Assert.True(m.Success, "no usUninstall step in [Code]");
        return m.Groups[1].Value;
    }

    [Fact]
    public void UninstallRun_does_not_touch_esptool() // SPEC K40.1
    {
        var lines = Active(Section("UninstallRun"));
        Assert.DoesNotContain(lines, l => l.Contains("esptool", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(lines, l => Regex.IsMatch(l, @"-like|-match|Get-CimInstance|Stop-Process", RegexOptions.IgnoreCase));
    }

    [Fact]
    public void UninstallRun_keeps_taskkill_tree_for_the_app() // SPEC K40.4 / K35.13
    {
        var lines = Active(Section("UninstallRun"));
        var app = Assert.Single(lines, l => l.Contains("AIMonitorMini.exe"));
        Assert.Contains("taskkill", app, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(@"/F\b", app);
        Assert.Matches(@"/T\b", app);
        Assert.Matches(@"/IM\s+AIMonitorMini\.exe", app);
    }

    [Fact]
    public void Esptool_stop_lives_in_code_at_usUninstall_via_exec() // SPEC K40.1
    {
        var step = UninstallStepBody();
        Assert.Contains("esptool.exe", step);
        Assert.Matches(@"\bExec\s*\(", step);
        Assert.Contains("powershell", step, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ExecutablePath", step);
        Assert.Contains("Stop-Process", step);
        Assert.Contains("ExpandConstant('{app}')", step.Replace("\"", "'"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Esptool_filter_uses_literal_prefix_compare_without_wildcards() // SPEC K40.2
    {
        var code = string.Join("\n", Active(Section("Code")));
        Assert.DoesNotMatch(@"(?i)-like\b|-match\b|-ilike\b|-clike\b|-notlike\b|-imatch\b|-cmatch\b", code);
        Assert.Matches(@"\.StartsWith\(", code);
        Assert.Matches(@"OrdinalIgnoreCase", code);
        // the prefix is "<app>\" (so C:\App does not match C:\App2)
        Assert.Matches(@"StartsWith\([^)]*\\\\?[^)]*OrdinalIgnoreCase", code);
    }

    [Fact]
    public void App_path_is_escaped_for_a_single_quoted_literal() // SPEC K40.3
    {
        var step = UninstallStepBody();
        // Pascal: StringChangeEx(S, '''', '''''', True)  => replaces ' with ''
        Assert.Matches(@"StringChangeEx\(\s*[^,]+,\s*'''',\s*'''''',\s*(True|False)\s*\)", step);
    }

    [Fact]
    public void Exec_failure_does_not_abort_uninstall() // SPEC K40.4
    {
        var step = UninstallStepBody();
        Assert.DoesNotMatch(@"(?i)\b(RaiseException|Abort)\b", step);
        Assert.DoesNotMatch(@"(?i)\bResult\s*:=\s*False", step);
    }

    [Fact]
    public void Hkcu_run_value_delete_remains() // SPEC K40.4 / K35.13
    {
        var code = Section("Code");
        Assert.Matches(
            @"RegDeleteValue\(\s*HKEY_CURRENT_USER\s*,\s*'Software\\Microsoft\\Windows\\CurrentVersion\\Run'\s*,\s*'AIMonitorMini'\s*\)",
            code);
    }

    // ---- best effort: reassemble the PowerShell command from the Pascal literals and parse it ----

    /// <summary>Evaluates the Pascal string expression assigned to Params (literals joined by +, up to its ';').</summary>
    private static string EvaluateParams(string escapedApp)
    {
        var step = UninstallStepBody();
        var m = Regex.Match(step, @"\bParams\s*:=");
        Assert.True(m.Success, "no Params := assignment in the usUninstall step");
        var sb = new System.Text.StringBuilder();
        var i = m.Index + m.Length;
        while (i < step.Length && step[i] != ';')
        {
            var c = step[i];
            if (c == '\'')
            {
                i++;
                while (true)
                {
                    if (step[i] == '\'')
                    {
                        if (i + 1 < step.Length && step[i + 1] == '\'') { sb.Append('\''); i += 2; continue; }
                        i++;
                        break;
                    }

                    sb.Append(step[i++]);
                }
            }
            else if (char.IsLetter(c) || c == '_')
            {
                while (i < step.Length && (char.IsLetterOrDigit(step[i]) || step[i] == '_')) { i++; }
                sb.Append(escapedApp); // the only variable in the expression is the app path
            }
            else
            {
                i++; // whitespace and '+'
            }
        }

        return sb.ToString();
    }

    /// <summary>Splits a command line the way CommandLineToArgvW / the .NET runtime does (backslash and quote rules).</summary>
    private static List<string> SplitArgv(string commandLine)
    {
        var args = new List<string>();
        var cur = new System.Text.StringBuilder();
        var inArg = false;
        var inQuote = false;
        var i = 0;
        while (i < commandLine.Length)
        {
            var c = commandLine[i];
            if (c == '\\')
            {
                var n = 0;
                while (i < commandLine.Length && commandLine[i] == '\\') { n++; i++; }
                inArg = true;
                if (i < commandLine.Length && commandLine[i] == '"')
                {
                    cur.Append('\\', n / 2);
                    if (n % 2 == 1) { cur.Append('"'); i++; }
                }
                else
                {
                    cur.Append('\\', n);
                }
            }
            else if (c == '"')
            {
                inArg = true;
                inQuote = !inQuote;
                i++;
            }
            else if (char.IsWhiteSpace(c) && !inQuote)
            {
                if (inArg) { args.Add(cur.ToString()); cur.Clear(); inArg = false; }
                i++;
            }
            else
            {
                inArg = true;
                cur.Append(c);
                i++;
            }
        }

        if (inArg) { args.Add(cur.ToString()); }
        return args;
    }

    private static string AssembleCommand(string escapedApp)
    {
        var argv = SplitArgv(EvaluateParams(escapedApp));
        var i = argv.FindIndex(a => a.Equals("-Command", StringComparison.OrdinalIgnoreCase));
        Assert.True(i >= 0 && i + 1 < argv.Count, "no -Command argument in Params: " + string.Join(" | ", argv));
        return string.Join(" ", argv.Skip(i + 1)); // powershell.exe joins everything after -Command
    }

    [Theory]
    [InlineData(@"C:\Apps\O'Neil [1]", @"C:\Apps\O''Neil [1]")]
    [InlineData(@"C:\Program Files\AIMonitor Mini", @"C:\Program Files\AIMonitor Mini")]
    [InlineData(@"C:\Users\a b\[x]\*?", @"C:\Users\a b\[x]\*?")]
    public void Assembled_powershell_command_parses_with_the_escaped_path(string app, string escaped) // SPEC K40.3 (parse only, never executed)
    {
        Assert.Equal(escaped, app.Replace("'", "''")); // the escaping rule the spec prescribes
        var command = AssembleCommand(escaped);
        using var d = PsAst.ParseText("powershell.exe", command);
        Assert.True(d.RootElement.GetProperty("errors").GetInt32() == 0,
            "parse errors in: " + command + " :: " + d.RootElement.GetProperty("messages"));
        var strings = d.RootElement.GetProperty("strings").EnumerateArray().Select(e => e.GetString() ?? "").ToList();
        Assert.Contains(strings, s => s.Contains(app, StringComparison.Ordinal)); // the literal round-trips to the real path
    }
}
