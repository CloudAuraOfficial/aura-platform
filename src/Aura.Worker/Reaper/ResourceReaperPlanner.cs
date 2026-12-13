using Aura.Worker.Operations.Common;

namespace Aura.Worker.Reaper;

/// <summary>
/// Pure selection logic for the reaper: which tagged resources are past their expiry, and in what order to delete them.
/// Kept free of I/O so it can be unit-tested without a cloud.
/// </summary>
public static class ResourceReaperPlanner
{
    /// <summary>
    /// Returns the expired resources owned by <paramref name="tenantId"/>, dependency-safe ordered. A resource is
    /// selected when its aura-tenant-id equals the tenant and its aura-expires-at is valid UTC at or before
    /// <paramref name="utcNow"/>. Missing or malformed values are never selected, so an unreadable or foreign tag
    /// cannot cause a delete (another tenant's, another Aura instance's, or a customer's own resource).
    /// </summary>
    public static IReadOnlyList<ReapableResource> SelectExpired(
        IEnumerable<ReapableResource> candidates, Guid tenantId, DateTime utcNow)
    {
        return candidates
            .Where(r => Guid.TryParse(r.TenantIdTag, out var owner) && owner == tenantId)
            .Where(r => ResourceTags.TryParseExpiry(r.ExpiresAtTag, out var expiresAt) && expiresAt <= utcNow)
            .DistinctBy(r => (r.Provider, r.Id))
            .OrderBy(r => r.DeletionRank)
            .ThenBy(r => r.Id, StringComparer.Ordinal)
            .ToList();
    }
}
