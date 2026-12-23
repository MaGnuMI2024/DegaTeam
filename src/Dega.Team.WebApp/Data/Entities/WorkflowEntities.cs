using System.ComponentModel.DataAnnotations;

namespace Dega.Team.WebApp.Data.Entities;

public enum RequestStatus
{
    Pending,
    Accepted,
    Rejected
}

public class EventRegistration
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string EventTitle { get; set; } = string.Empty;
    public string EventDateText { get; set; } = string.Empty;
    public bool IsSeekingTeam { get; set; }
    public DateTime RegisteredAt { get; set; } = DateTime.UtcNow;
}

public class TeamJoinRequest
{
    public int Id { get; set; }
    public int TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public string UserId { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string UserFaculty { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public bool IsInvitation { get; set; }
    public RequestStatus Status { get; set; } = RequestStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}


public enum EventSubmissionStatus
{
    Pending = 0,
    Published = 1,
    Rejected = 2
}

public sealed class EventSubmission
{
    public int Id { get; set; }
    [Required, MaxLength(250)] public string Title { get; set; } = string.Empty;
    [Required, MaxLength(80)] public string Category { get; set; } = string.Empty;
    [Required] public DateTime EventDate { get; set; }
    [Required, MaxLength(500)] public string Location { get; set; } = string.Empty;
    [MaxLength(6000)] public string Description { get; set; } = string.Empty;
    [MaxLength(1500)] public string ImageUrl { get; set; } = "/images/events/dstu-banner.svg";
    [MaxLength(1500)] public string VideoUrl { get; set; } = string.Empty;
    [MaxLength(1500)] public string SourceUrl { get; set; } = string.Empty;
    [Required] public string SubmittedByUserId { get; set; } = string.Empty;
    public EventSubmissionStatus Status { get; set; } = EventSubmissionStatus.Pending;
    [MaxLength(1200)] public string ReviewComment { get; set; } = string.Empty;
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewedByUserId { get; set; }
    public int? PublishedEventId { get; set; }
}


public enum ModeratorApplicationStatus
{
    Pending = 0,
    Accepted = 1,
    Rejected = 2
}

public sealed class ModeratorApplication
{
    public int Id { get; set; }
    [Required] public string UserId { get; set; } = string.Empty;
    [Required, MaxLength(120)] public string FullName { get; set; } = string.Empty;
    [Required, MaxLength(40)] public string GroupName { get; set; } = string.Empty;
    [Required, MaxLength(160)] public string Faculty { get; set; } = string.Empty;
    [Required, MaxLength(8000)] public string Resume { get; set; } = string.Empty;
    public ModeratorApplicationStatus Status { get; set; } = ModeratorApplicationStatus.Pending;
    [MaxLength(1200)] public string AdminComment { get; set; } = string.Empty;
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewedByUserId { get; set; }
}

public sealed class AdminAuditLog
{
    public int Id { get; set; }
    [Required, MaxLength(100)] public string Action { get; set; } = string.Empty;
    [Required] public string ActorUserId { get; set; } = string.Empty;
    [Required] public string TargetUserId { get; set; } = string.Empty;
    [MaxLength(2000)] public string Details { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
