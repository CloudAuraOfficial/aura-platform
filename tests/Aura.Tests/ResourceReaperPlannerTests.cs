using Aura.Core.Enums;
using Aura.Worker.Operations.Common;
using Aura.Worker.Reaper;
using Xunit;

namespace Aura.Tests;

/// <summary>#53: selection and ordering for the reaper. Pure logic, no cloud.</summary>
public class ResourceReaperPlannerTests
{
    private static readonly DateTime Now = new(2026, 10, 11, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Tenant = Guid.Parse("7d1c1f2e-0000-4000-8000-000000000002");

    private static ReapableResource Resource(string id, int rank, string expiresAt, string? tenantTag = null) =>
        new(CloudProvider.Azure, "Microsoft.Compute/virtualMachines", id, "eastus", rank, expiresAt,
            tenantTag ?? Tenant.ToString());

    [Fact]
    public void SelectExpired_KeepsOnlyResourcesPastExpiry()
    {
        var candidates = new[]
        {
            Resource("expired", 10, "20261011095959"),
            Resource("future", 10, "20261011100001"),
        };

        var selected = ResourceReaperPlanner.SelectExpired(candidates, Tenant, Now);

        Assert.Equal(new[] { "expired" }, selected.Select(r => r.Id));
    }

    [Fact]
    public void SelectExpired_ExpiryExactlyNow_IsExpired()
    {
        var selected = ResourceReaperPlanner.SelectExpired(
            new[] { Resource("boundary", 10, ResourceTags.FormatExpiry(Now)) }, Tenant, Now);

        Assert.Single(selected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("2020-01-01T00:00:00Z")]
    public void SelectExpired_MalformedExpiry_IsNeverSelected(string expiresAt)
    {
        var selected = ResourceReaperPlanner.SelectExpired(new[] { Resource("bad-tag", 10, expiresAt) }, Tenant, Now);

        Assert.Empty(selected);
    }

    [Fact]
    public void SelectExpired_OrdersByDeletionRankThenId()
    {
        var past = "20200101000000";
        var candidates = new[]
        {
            Resource("vnet", 40, past),
            Resource("nic-b", 20, past),
            Resource("vm", 10, past),
            Resource("nic-a", 20, past),
        };

        var selected = ResourceReaperPlanner.SelectExpired(candidates, Tenant, Now);

        Assert.Equal(new[] { "vm", "nic-a", "nic-b", "vnet" }, selected.Select(r => r.Id));
    }

    [Fact]
    public void SelectExpired_DuplicateResource_SelectedOnce()
    {
        var past = "20200101000000";
        var selected = ResourceReaperPlanner.SelectExpired(
            new[] { Resource("same", 10, past), Resource("same", 10, past) }, Tenant, Now);

        Assert.Single(selected);
    }

    [Fact]
    public void SelectExpired_SameIdDifferentProvider_BothKept()
    {
        var past = "20200101000000";
        var azure = Resource("shared-id", 10, past);
        var aws = azure with { Provider = CloudProvider.Aws };

        var selected = ResourceReaperPlanner.SelectExpired(new[] { azure, aws }, Tenant, Now);

        Assert.Equal(2, selected.Count);
    }

    [Fact]
    public void SelectExpired_NoCandidates_ReturnsEmpty()
    {
        Assert.Empty(ResourceReaperPlanner.SelectExpired(Array.Empty<ReapableResource>(), Tenant, Now));
    }

    [Fact]
    public void SelectExpired_ForeignTenantResource_IsNeverSelected()
    {
        var past = "20200101000000";
        var candidates = new[]
        {
            Resource("mine", 10, past),
            Resource("other-tenant", 10, past, tenantTag: Guid.NewGuid().ToString()),
        };

        var selected = ResourceReaperPlanner.SelectExpired(candidates, Tenant, Now);

        Assert.Equal(new[] { "mine" }, selected.Select(r => r.Id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-guid")]
    public void SelectExpired_MissingOrMalformedTenantTag_IsNeverSelected(string? tenantTag)
    {
        var selected = ResourceReaperPlanner.SelectExpired(
            new[] { Resource("untenanted", 10, "20200101000000") with { TenantIdTag = tenantTag } },
            Tenant, Now);

        Assert.Empty(selected);
    }

    [Fact]
    public void SelectExpired_TenantTagCaseInsensitive_IsSelected()
    {
        var selected = ResourceReaperPlanner.SelectExpired(
            new[] { Resource("upper", 10, "20200101000000", Tenant.ToString().ToUpperInvariant()) }, Tenant, Now);

        Assert.Single(selected);
    }
}
