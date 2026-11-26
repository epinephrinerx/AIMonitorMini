// Ported from AIMonitor 2.0 src/AIMonitor.Application/Providers/ProviderSnapshotRequest.cs
namespace AIMonitorMini.Application.Providers;

/// <summary>
/// What a caller is asking a provider client for.
/// </summary>
public sealed record ProviderSnapshotRequest
{
    /// <summary>Providers the user switched off ("Monitor this service"); the refresh skips them entirely.</summary>
    public IReadOnlySet<string> DisabledProviders { get; }

    /// <summary>When set, only this provider is refreshed ("Re-detect" on one connection card).</summary>
    public string? OnlyProviderId { get; }

    public ProviderSnapshotRequest(
        IEnumerable<string>? disabledProviders = null,
        string? onlyProviderId = null)
    {
        DisabledProviders = new HashSet<string>(disabledProviders ?? [], StringComparer.OrdinalIgnoreCase);
        OnlyProviderId = string.IsNullOrWhiteSpace(onlyProviderId) ? null : onlyProviderId;
    }

    // The disabled set is compared by content: record equality would otherwise compare the set by reference.
    public bool Equals(ProviderSnapshotRequest? other) =>
        other is not null
        && OnlyProviderId == other.OnlyProviderId
        && DisabledProviders.SetEquals(other.DisabledProviders);

    public override int GetHashCode() => HashCode.Combine(DisabledProviders.Count, OnlyProviderId);

    /// <summary>The request a caller sends when it only wants the current quota.</summary>
    public static ProviderSnapshotRequest Default { get; } = new();
}
