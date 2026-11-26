using System.Net.Http.Headers;
using AIMonitorMini.Application.Providers;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;

namespace AIMonitorMini.Infrastructure.Providers.Claude;

/// <summary>Reads Claude Code OAuth credentials and its live quota endpoint without modifying local credentials.</summary>
public sealed class ClaudeLiveQuotaClient : IProviderQuotaClient
{
    public const string SetupHint = "Sign in to Claude Code on this machine (run `claude` in a terminal). This app reads that existing login read-only and never writes to it.";
    private static readonly Uri UsageEndpoint = new("https://api.anthropic.com/api/oauth/usage");
    private readonly HttpClient _http;
    private readonly string? _configDirectory;
    private readonly string _profileDirectory;
    private readonly IClock _clock;
    private readonly IClaudeCredentialReader _credentials;
    private readonly TimeSpan _timeout;
    private readonly int _maxBodyBytes;

    public ClaudeLiveQuotaClient(HttpClient httpClient, string? claudeConfigDirOverride, string userProfileDirectory,
        IClock clock, IClaudeCredentialReader? credentialReader = null, TimeSpan? timeout = null, int? maxResponseBodyBytes = null)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        ArgumentException.ThrowIfNullOrWhiteSpace(userProfileDirectory);
        _profileDirectory = userProfileDirectory;
        _configDirectory = claudeConfigDirOverride;
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _credentials = credentialReader ?? new ClaudeCredentialFileReader();
        _timeout = timeout ?? TimeSpan.FromSeconds(15);
        _maxBodyBytes = maxResponseBodyBytes ?? 1_000_000;
        if (_timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout));
        if (_maxBodyBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxResponseBodyBytes));
    }

    public async Task<ProviderSnapshot> GetSnapshotAsync(ProviderSnapshotRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var path = ClaudeCredentialPathResolver.Resolve(_configDirectory, _profileDirectory);
        var result = await _credentials.ReadAsync(path, _clock, cancellationToken).ConfigureAwait(false);
        var detection = ClaudeDetection.Detect(result);
        if (result.Status is ClaudeCredentialStatus.Missing or ClaudeCredentialStatus.Invalid)
            return new("claude", false, error: "No Claude Code login found. Sign in by running `claude` in a terminal, then refresh.", setupHint: SetupHint, detection: detection);
        if (result.Status == ClaudeCredentialStatus.Expired)
            return new("claude", true, unauthorized: true, error: "The stored access token has expired. Start Claude Code to refresh your login, then refresh here.", setupHint: SetupHint, detection: detection);

        using var timeout = new CancellationTokenSource(_timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        using var message = new HttpRequestMessage(HttpMethod.Get, UsageEndpoint);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", result.Credentials!.AccessToken);
        message.Headers.TryAddWithoutValidation("anthropic-beta", "oauth-2025-04-20");
        message.Headers.Accept.Add(new("application/json"));
        message.Headers.UserAgent.ParseAdd("AIUsageMonitor/2.0");
        try
        {
            using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return new("claude", true, unauthorized: response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden,
                    error: $"Claude usage request failed (HTTP {(int)response.StatusCode}).", setupHint: SetupHint, detection: detection);
            var bytes = await response.Content.ReadAsByteArrayAsync(linked.Token).ConfigureAwait(false);
            if (bytes.Length > _maxBodyBytes) throw new InvalidDataException();
            var meters = ClaudeQuotaParser.Parse(new System.Text.UTF8Encoding(false, true).GetString(bytes));
            return new("claude", true, meters: meters, fetchedAt: _clock.UtcNow, detection: detection, setupHint: SetupHint,
                valueNote: "Equivalent API value at list price - a subscription is not billed per token.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { return new("claude", true, error: "The Claude usage request timed out. Try again.", setupHint: SetupHint, detection: detection); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or System.Text.DecoderFallbackException or ClaudeQuotaParseException)
        { cancellationToken.ThrowIfCancellationRequested(); return new("claude", true, error: "Could not read the Claude usage response. Try again.", setupHint: SetupHint, detection: detection); }
    }
}
