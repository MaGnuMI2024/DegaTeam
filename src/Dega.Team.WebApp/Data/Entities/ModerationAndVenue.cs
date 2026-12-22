using System.ComponentModel.DataAnnotations;

namespace Dega.Team.WebApp.Data.Entities;

public enum ComplaintStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

public enum BanAppealStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

public sealed class BanAppeal
{
    public int Id { get; set; }
    [Required] public string UserId { get; set; } = string.Empty;
    [Required, MaxLength(200)] public string FullName { get; set; } = string.Empty;
    [Required, MaxLength(4000)] public string Message { get; set; } = string.Empty;
    public BanAppealStatus Status { get; set; } = BanAppealStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewedByUserId { get; set; }
}

public sealed class UserComplaint
{
    public int Id { get; set; }
    [Required] public string ReporterUserId { get; set; } = string.Empty;
    [Required] public string TargetUserId { get; set; } = string.Empty;
    [Required, MaxLength(80)] public string Reason { get; set; } = string.Empty;
    [MaxLength(1200)] public string Details { get; set; } = string.Empty;
    public ComplaintStatus Status { get; set; } = ComplaintStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewedByUserId { get; set; }
    public ICollection<UserComplaintEvidence> Evidence { get; set; } = new List<UserComplaintEvidence>();
}

public sealed class UserComplaintEvidence
{
    public int Id { get; set; }
    public int ComplaintId { get; set; }
    public UserComplaint Complaint { get; set; } = null!;
    [Required, MaxLength(255)] public string FileName { get; set; } = string.Empty;
    [Required, MaxLength(100)] public string ContentType { get; set; } = string.Empty;
    [Required] public byte[] Data { get; set; } = [];
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Ручная привязка новости университета к месту на карте.</summary>
public sealed class EventVenueOverride
{
    public int Id { get; set; }
    [Required, MaxLength(250)] public string EventTitle { get; set; } = string.Empty;
    [Required, MaxLength(40)] public string CampusId { get; set; } = string.Empty;
    [Required, MaxLength(60)] public string BuildingId { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByUserId { get; set; }
}

public sealed class EventAdminOverride
{
    public int Id { get; set; }
    [Required, MaxLength(1500)] public string EventKey { get; set; } = string.Empty;
    [Required, MaxLength(250)] public string Title { get; set; } = string.Empty;
    [Required, MaxLength(80)] public string Category { get; set; } = string.Empty;
    [MaxLength(150)] public string DateText { get; set; } = string.Empty;
    [MaxLength(500)] public string Location { get; set; } = string.Empty;
    [MaxLength(6000)] public string Body { get; set; } = string.Empty;
    public DateTime? ParsedDate { get; set; }
    public bool IsDeleted { get; set; }
    public bool IsTop { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByUserId { get; set; }
}
