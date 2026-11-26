using AIMonitorMini.Application.Login;

namespace AIMonitorMini.Application.Tests.Spec.P2;

/// <summary>
/// SPEC_MINI K16 + K25: LoginCommandLine.Build(LoginCommand) returns the cmd.exe argument string or null.
/// Uses real (empty) files in a private temp directory because K16 requires the file to exist.
/// Open questions: Q3 (empty-args trailing space), Q4 (is the fixed-argument-set enforced in Build?).
/// </summary>
public sealed class LoginCommandLineSpecTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "aimm-p2-" + Guid.NewGuid().ToString("N"));

    public LoginCommandLineSpecTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string MakeFile(string relativeDir, string fileName)
    {
        var dir = Path.Combine(_root, relativeDir);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, fileName);
        File.WriteAllBytes(path, []);
        return path;
    }

    [Fact]
    public void Claude_command_has_exact_format()
    {
        var exe = MakeFile("bin", "claude.exe");

        var line = LoginCommandLine.Build(new LoginCommand(exe, ["auth", "login"]));

        // SPEC K16: `/k ""<exe>" <args separated by space>"`
        Assert.Equal($"/k \"\"{exe}\" auth login\"", line);
    }

    [Fact]
    public void Codex_command_has_exact_format()
    {
        var exe = MakeFile("bin", "codex.exe");

        Assert.Equal($"/k \"\"{exe}\" login\"", LoginCommandLine.Build(new LoginCommand(exe, ["login"])));
    }

    [Fact]
    public void Agy_command_with_no_arguments_is_built()
    {
        var exe = MakeFile("bin", "agy.exe");

        var line = LoginCommandLine.Build(new LoginCommand(exe, []));

        // SPEC K16: AGY Arguments = []. Whether a trailing space precedes the last quote is not specified (Q3).
        Assert.True(line == $"/k \"\"{exe}\"\"" || line == $"/k \"\"{exe}\" \"", line);
    }

    [Fact]
    public void Path_with_spaces_is_accepted_and_quoted()
    {
        var exe = MakeFile("Program Files\\Some Tool", "claude.cmd");

        Assert.Equal($"/k \"\"{exe}\" auth login\"", LoginCommandLine.Build(new LoginCommand(exe, ["auth", "login"])));
    }

    [Fact]
    public void Relative_path_is_rejected()
    {
        var exe = MakeFile("bin", "claude.exe");
        var relative = Path.GetRelativePath(Directory.GetCurrentDirectory(), exe);
        Assert.False(Path.IsPathFullyQualified(relative));

        // SPEC K16: must be an absolute path.
        Assert.Null(LoginCommandLine.Build(new LoginCommand(relative, ["auth", "login"])));
        Assert.Null(LoginCommandLine.Build(new LoginCommand("claude.exe", ["auth", "login"])));
    }

    [Fact]
    public void Nonexistent_file_is_rejected()
    {
        var missing = Path.Combine(_root, "bin", "nope.exe");

        // SPEC K16: the file must really exist.
        Assert.Null(LoginCommandLine.Build(new LoginCommand(missing, ["login"])));
    }

    [Fact]
    public void Directory_instead_of_file_is_rejected()
    {
        Directory.CreateDirectory(Path.Combine(_root, "dir.exe"));

        Assert.Null(LoginCommandLine.Build(new LoginCommand(Path.Combine(_root, "dir.exe"), ["login"])));
    }

    [Theory]
    [InlineData("a&b")]
    [InlineData("a^b")]
    [InlineData("a%b")]
    public void Existing_file_whose_path_has_a_cmd_metacharacter_is_rejected(string name)
    {
        var exe = MakeFile("bin", name + ".exe");
        Assert.True(File.Exists(exe));

        // SPEC K16: any of "&|<>^% in the path -> null.
        Assert.Null(LoginCommandLine.Build(new LoginCommand(exe, ["login"])));
    }

    [Theory]
    [InlineData("&")]
    [InlineData("^")]
    [InlineData("%")]
    public void Existing_directory_with_a_metacharacter_in_the_path_is_rejected(string ch)
    {
        var exe = MakeFile("x" + ch + "y", "codex.exe");
        Assert.True(File.Exists(exe));

        Assert.Null(LoginCommandLine.Build(new LoginCommand(exe, ["login"])));
    }

    [Theory]
    [InlineData("\"")]
    [InlineData("|")]
    [InlineData("<")]
    [InlineData(">")]
    [InlineData("&")]
    [InlineData("^")]
    [InlineData("%")]
    public void Absolute_path_containing_forbidden_character_is_rejected(string ch)
    {
        // These cannot all exist on NTFS, so this also covers the pure character rule for absolute paths.
        var path = Path.Combine(_root, "bin", "claude" + ch + ".exe");

        Assert.Null(LoginCommandLine.Build(new LoginCommand(path, ["auth", "login"])));
    }

    public static TheoryData<string[]> ForeignArguments => new()
    {
        new[] { "auth" },
        new[] { "login", "--device-auth" },
        new[] { "auth", "login", "&calc" },
        new[] { "/c", "calc" },
        new[] { "login", "&", "calc" },
        new[] { "logout" },
    };

    [Theory]
    [MemberData(nameof(ForeignArguments))]
    public void Arguments_outside_the_fixed_sets_are_rejected(string[] args)
    {
        var exe = MakeFile("bin", "claude.exe");

        // SPEC K16: "Arguments มาจากชุดคงที่เท่านั้น" (Q4: assumed to be enforced by Build).
        Assert.Null(LoginCommandLine.Build(new LoginCommand(exe, args)));
    }
}
