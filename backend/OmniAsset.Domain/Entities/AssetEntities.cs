using OmniAsset.Domain.Common;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Domain.Entities;

public class Asset : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    
    /// <summary>
    /// The exact enterprise Asset Tag (e.g. "TIPL/BN3/13399")
    /// </summary>
    public string AssetId { get; set; } = string.Empty;

    /// <summary>
    /// OS-compatible normalized hostname representation (e.g. "TIPL-BN3-13399")
    /// </summary>
    public string NormalizedHostname { get; set; } = string.Empty;

    public string AssetType { get; set; } = "Laptop";
    public string Manufacturer { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string SerialNumber { get; set; } = string.Empty;
    public string? AssetSubType { get; set; }
    public string? ConfigurationSpecification { get; set; }
    public string? Location { get; set; }
    public string? RackPosition { get; set; }
    public string? MACAddress { get; set; }
    public string? IPAddress { get; set; }
    public string? FirmwareVersion { get; set; }
    public string? SoftwareVersion { get; set; }
    public string? Capacity { get; set; }
    public string? PowerRating { get; set; }
    public string? PartNumber { get; set; }
    public string? Vendor { get; set; }
    public string? PurchaseOrderNumber { get; set; }
    public decimal? PurchaseCost { get; set; }
    public string? Currency { get; set; }

    public Guid? EmployeeId { get; set; }
    public Employee? Employee { get; set; }

    public Guid? ProjectId { get; set; }
    public Project? Project { get; set; }

    public AssetCondition Condition { get; set; } = AssetCondition.Good;
    public AssetStatus Status { get; set; } = AssetStatus.InStock;

    public DateTime? PurchaseDate { get; set; }
    public DateTime? WarrantyExpiry { get; set; }
    public string? Remarks { get; set; }

    // Relationship with enrolled endpoint device (if agent is installed)
    public Guid? DeviceId { get; set; }
    public Device? Device { get; set; }

    public ICollection<AssetAssignmentHistory> AssignmentHistories { get; set; } = new List<AssetAssignmentHistory>();
}

public class AssetAssignmentHistory : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }

    public Guid AssetId { get; set; }
    public Asset Asset { get; set; } = null!;

    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;

    public DateTime AssignedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ReturnedAtUtc { get; set; }

    public Guid? AssignedByUserId { get; set; }
    public Guid? ReturnedByUserId { get; set; }
    public string? Remarks { get; set; }
    public string? AssignmentConfirmationTokenHash { get; set; }
    public DateTime? AssignmentConfirmationExpiresAtUtc { get; set; }
    public DateTime? AssignmentAcceptedAtUtc { get; set; }
    public DateTime? AssignmentDeclinedAtUtc { get; set; }
    public string? ReturnTokenHash { get; set; }
    public DateTime? ReturnReportedAtUtc { get; set; }
    public AssetCondition? ReturnCondition { get; set; }
    public string? ReturnRemarks { get; set; }
}
