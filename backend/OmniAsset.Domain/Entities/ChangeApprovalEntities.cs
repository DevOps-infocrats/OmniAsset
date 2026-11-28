using OmniAsset.Domain.Common;

namespace OmniAsset.Domain.Entities;

public class ChangeApprovalRequest : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;

    public string EntityType { get; set; } = string.Empty;
    public Guid EntityId { get; set; }
    public string EntityDisplayName { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public string? CurrentDataJson { get; set; }
    public string? ProposedChangesJson { get; set; }

    public Guid? RequestedByUserId { get; set; }
    public string RequestedByEmail { get; set; } = string.Empty;
    public Guid? ReviewedByUserId { get; set; }
    public string? ReviewedByEmail { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ReviewComment { get; set; }
}
