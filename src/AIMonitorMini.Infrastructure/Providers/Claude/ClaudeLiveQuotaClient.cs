// Ported from AIMonitor 2.0 src/AIMonitor.Infrastructure/Providers/Claude/ClaudeLiveQuotaClient.cs
using System.Net.Http.Headers;
using System.Net;
using System.Text;
using AIMonitorMini.Application.Providers;
using AIMonitorMini.Application.Time;
using AIMonitorMini.Domain;

namespace AIMonitorMini.Infrastructure.Providers.Claude;

/// <summary>Reads Claude Code OAuth credentials and its live quota endpoint without modifying local credentials.</summary>
public sealed class ClaudeLiveQuotaClient : IProviderQuotaClient
{
    private const string ProviderId = "claude";
    private const string ValueNote = "Equivalent API value at list price - a subscription is not billed per token.";
    private const string OAuthBeta = "oauth-2025-04-20";
    private const string UserAgentValue = "AIUsageMonitor/2.0";
    private const string TimeoutMessage = "The Claude usage request timed out. Try again.";
    private const string TransportErrorMessage = "Could not reach api.anthropic.com. Check your network connection and try again.";
    private const string ResponseBodyErrorMessage = "Could not read the Claude usage response. Try again.";
    private const string GenericRateLimitMessage = "Anthropic is rate-limiting usage requests. Try again shortly.";
    private const int MaxDisplayableRetryAfterSeconds = 86400;
    private static readonly TimeSpan MaxSupportedTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

    public const string SetupHint = "Sign in to Claude Code on this machine (run `claude` in a terminal). This app reads that existing login read-only and never writes to it.";
    private static readonly Uri UsageEndpoint = new("https://api.anthropic.com/api/oauth/usage");
    private readonly HttpClient _httpClient;
    private readonly string? _configDirectory;
    private readonly string _profileDirectory;
    private readonly IClock _clock;
    private readonly IClaudeCredentialReader _credentials;
    private readonly TimeSpan _timeout;
    private readonly int _maxBodyBytes;

    public ClaudeLiveQuotaClient(HttpClient httpClient, string? claudeConfigDirOverride, string userProfileDirectory,
        IClock clock, IClaudeCredentialReader? credentialReader = null, TimeSpan? timeout = null, int? maxResponseBodyBytes = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        ArgumentException.ThrowIfNullOrWhiteSpace(userProfileDirectory);
        _profileDirectory = userProfileDirectory;
        _configDirectory = claudeConfigDirOverride;
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _credentials = credentialReader ?? new ClaudeCredentialFileReader();
        _timeout = ValidateTimeout(timeout ?? TimeSpan.FromSeconds(15));
        _maxBodyBytes = maxResponseBodyBytes ?? 1_000_000;
        if (_maxBodyBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxResponseBodyBytes));
    }

    private static TimeSpan ValidateTimeout(TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(timeout), timeout, "Timeout must be a positive duration.");
        }

        if (timeout > MaxSupportedTimeout)
        {
            throw new ArgumentOutOfRangeException(
                nameof(timeout), timeout, "Timeout exceeds the maximum duration CancellationTokenSource supports.");
        }

        return timeout;
    }

    public async Task<ProviderSnapshot> GetSnapshotAsync(ProviderSnapshotRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var path = ClaudeCredentialPathResolver.Resolve(_configDirectory, _profileDirectory);
        var result = await _credentials.ReadAsync(path, _clock, cancellationToken).ConfigureAwait(false);
        var detection = ClaudeDetection.Detect(result);
        if (result.Status is ClaudeCredentialStatus.Missing or ClaudeCredentialStatus.Invalid)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new("claude", configured: false, unauthorized: true, error: "No Claude Code login found. Sign in by running `claude` in a terminal, then refresh.", setupHint: SetupHint, detection: detection);
        }
        if (result.Status == ClaudeCredentialStatus.Expired)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new("claude", configured: true, unauthorized: true, error: "The stored access token has expired. Start Claude Code to refresh your login, then refresh here.", setupHint: SetupHint, detection: detection);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return await FetchUsageAsync(result.Credentials!.AccessToken, detection, cancellationToken).ConfigureAwait(false);
    }


    private async Task<ProviderSnapshot> FetchUsageAsync(
        string accessToken, DetectionInfo detection, CancellationToken cancellationToken)
    {
        using var timeoutCts = new CancellationTokenSource(_timeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        HttpResponseMessage response;
        using (var httpRequest = BuildRequest(accessToken))
        {
            try
            {
                response = await _httpClient
                    .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, linkedCts.Token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // The linked token fired from the timeout side, not the caller's — a safe error
                // snapshot, not a propagated cancellation. Rechecked in case the caller cancelled in
                // the narrow window between the exception and this line.
                cancellationToken.ThrowIfCancellationRequested();
                return ErrorSnapshot(detection, TimeoutMessage);
            }
            catch (HttpRequestException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return ErrorSnapshot(detection, TransportErrorMessage);
            }
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return HandleErrorResponse(response, detection);
            }

            string body;
            try
            {
                body = await ReadResponseBodyAsync(response, linkedCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return ErrorSnapshot(detection, TimeoutMessage);
            }
            catch (ClaudeResponseBodyException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return ErrorSnapshot(detection, ResponseBodyErrorMessage);
            }

            IReadOnlyList<Meter> meters;
            try
            {
                meters = ClaudeQuotaParser.Parse(body);
            }
            catch (ClaudeQuotaParseException ex)
            {
                // The parser's own message is already a fixed, safe string — never payload content.
                cancellationToken.ThrowIfCancellationRequested();
                return ErrorSnapshot(detection, ex.Message);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return new ProviderSnapshot(
                ProviderId,
                configured: true,
                meters: meters,
                fetchedAt: _clock.UtcNow,
                detection: detection,
                setupHint: SetupHint,
                valueNote: ValueNote);
        }
    }

    /// <summary>Marker for a response-body failure that must become a fixed safe snapshot: never
    /// carries the offending bytes/text, so it is safe to catch broadly at the call site.</summary>
    private sealed class ClaudeResponseBodyException : Exception;

    /// <summary>
    /// Reads the response body from a stream with a byte cap enforced independent of
    /// <c>Content-Length</c> (which may be absent or understated), then decodes it with a strict
    /// UTF-8 decoder. <see cref="IOException"/>, <see cref="InvalidOperationException"/> (e.g. an
    /// unsupported charset resolving to no decoder), <see cref="HttpRequestException"/> (a transport
    /// failure surfacing mid-read rather than at the initial send), a decoder fallback, and a cap
    /// overflow all become <see cref="ClaudeResponseBodyException"/> — never the raw bytes or
    /// exception text.
    /// </summary>
    private async Task<string> ReadResponseBodyAsync(HttpResponseMessage response, CancellationToken token)
    {
        Stream stream;
        try
        {
            stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or HttpRequestException)
        {
            throw new ClaudeResponseBodyException();
        }

        await using (stream.ConfigureAwait(false))
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int bytesRead;
            try
            {
                while ((bytesRead = await stream.ReadAsync(chunk, token).ConfigureAwait(false)) > 0)
                {
                    if (buffer.Length + bytesRead > _maxBodyBytes)
                    {
                        throw new ClaudeResponseBodyException();
                    }

                    buffer.Write(chunk, 0, bytesRead);
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or HttpRequestException)
            {
                throw new ClaudeResponseBodyException();
            }

            try
            {
                return StrictUtf8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
            }
            catch (DecoderFallbackException)
            {
                throw new ClaudeResponseBodyException();
            }
        }
    }

    private static HttpRequestMessage BuildRequest(string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, UsageEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.TryAddWithoutValidation("anthropic-beta", OAuthBeta);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.TryParseAdd(UserAgentValue);
        return request;
    }

    private static ProviderSnapshot HandleErrorResponse(HttpResponseMessage response, DetectionInfo detection)
    {
        var statusCode = (int)response.StatusCode;

        if (statusCode is 401 or 403)
        {
            return ErrorSnapshot(
                detection,
                $"Claude rejected the stored access token (HTTP {statusCode}). Start Claude Code to " +
                "refresh your login, then refresh here.",
                unauthorized: true);
        }

        if (statusCode == 429)
        {
            return ErrorSnapshot(detection, RateLimitMessage(response.Headers.RetryAfter));
        }

        // No response body is ever echoed here — an arbitrary server-provided message is untrusted.
        return ErrorSnapshot(detection, $"Claude usage request failed (HTTP {statusCode}).");
    }

    /// <summary>
    /// Formats the <c>Retry-After</c> delta safely: zero is shown explicitly, a positive fractional
    /// value is rounded up (so "try again in Ns" is never reached before N seconds have actually
    /// passed), and the cast to <see cref="long"/> only ever happens after the value has been bounded
    /// below <see cref="MaxDisplayableRetryAfterSeconds"/> so it can never overflow or narrow
    /// unexpectedly. A missing or negative delta falls back to a generic message.
    /// </summary>
    private static string RateLimitMessage(RetryConditionHeaderValue? retryAfter)
    {
        if (retryAfter?.Delta is not TimeSpan delta || delta < TimeSpan.Zero)
        {
            return GenericRateLimitMessage;
        }

        var wholeSecondsCeiling = Math.Ceiling(delta.TotalSeconds);
        if (double.IsNaN(wholeSecondsCeiling) || wholeSecondsCeiling > MaxDisplayableRetryAfterSeconds)
        {
            return "Anthropic is rate-limiting usage requests. Try again later.";
        }

        var wholeSeconds = (long)wholeSecondsCeiling;
        return $"Anthropic is rate-limiting usage requests. Try again in {wholeSeconds}s.";
    }

    private static ProviderSnapshot ErrorSnapshot(DetectionInfo detection, string error, bool unauthorized = false) =>
        new(
            ProviderId,
            configured: true,
            unauthorized: unauthorized,
            error: error,
            setupHint: SetupHint,
            detection: detection);
}
