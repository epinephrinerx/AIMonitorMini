using System.Text.Json;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Infrastructure.Providers.Claude;
using AIMonitorMini.Infrastructure.Providers.OpenAI;

namespace AIMonitorMini.Infrastructure.Tests.Ported;

public sealed class ProviderParserPortTests
{
    [Fact]
    public void Claude_credentials_classify_valid_and_expired_tokens_without_file_access()
    {
        var clock = new FixedClock(DateTimeOffset.FromUnixTimeSeconds(2_000_000_000));
        var valid = ClaudeCredentialReader.Parse("{\"claudeAiOauth\":{\"accessToken\":\"synthetic-token\",\"expiresAt\":2100000000}}", "fixture", clock);
        var expired = ClaudeCredentialReader.Parse("{\"claudeAiOauth\":{\"accessToken\":\"synthetic-token\",\"expiresAt\":1000000000}}", "fixture", clock);
        Assert.Equal(ClaudeCredentialStatus.Found, valid.Status);
        Assert.Equal(ClaudeCredentialStatus.Expired, expired.Status);
        Assert.DoesNotContain("synthetic-token", valid.ToString());
    }

    [Fact]
    public void Codex_OAuth_parser_reads_only_chatgpt_login()
    {
        var clock = new FixedClock(DateTimeOffset.FromUnixTimeSeconds(1_700_000_000));
        var parsed = CodexOAuthParser.Parse("{\"tokens\":{\"access_token\":\"synthetic-token\"}}", "fixture", clock);
        Assert.Equal(CodexOAuthStatus.Found, parsed.Status);
        Assert.NotNull(parsed.Credential);
        Assert.DoesNotContain("synthetic-token", parsed.Credential.ToString());
        Assert.Equal(CodexOAuthStatus.Invalid, CodexOAuthParser.Parse("{\"OPENAI_API_KEY\":\"synthetic\"}", "fixture", clock).Status);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
