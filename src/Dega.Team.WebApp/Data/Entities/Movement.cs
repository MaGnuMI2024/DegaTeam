using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Dega.Team.WebApp.Data.Entities;

public enum MovementPublicationStatus
{
    Draft,
    PendingReview,
    Published
}

public class Movement
{
    public int Id { get; set; }

    [Required, MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(80)]
    public string Type { get; set; } = string.Empty;

    [Required, MaxLength(300)]
    public string Summary { get; set; } = string.Empty;

    [MaxLength(4000)]
    public string Description { get; set; } = string.Empty;

    [MaxLength(1500)]
    public string ImageUrl { get; set; } = string.Empty;

    [MaxLength(500)]
    public string VkUrl { get; set; } = string.Empty;

    [MaxLength(500)]
    public string TelegramUrl { get; set; } = string.Empty;

    [MaxLength(500)]
    public string WebsiteUrl { get; set; } = string.Empty;

    [MaxLength(500)]
    public string MeetingInfo { get; set; } = string.Empty;

    public bool IsRecruiting { get; set; } = true;
    public MovementPublicationStatus PublicationStatus { get; set; } = MovementPublicationStatus.Draft;
    public string AdminComment { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<MovementLeader> Leaders { get; set; } = new List<MovementLeader>();
    public ICollection<MovementJoinRequest> JoinRequests { get; set; } = new List<MovementJoinRequest>();

    [NotMapped]
    public bool IsReadyForPublication =>
        !string.IsNullOrWhiteSpace(Name) &&
        !string.IsNullOrWhiteSpace(Type) &&
        !string.IsNullOrWhiteSpace(Summary) &&
        !string.IsNullOrWhiteSpace(Description) &&
        (!string.IsNullOrWhiteSpace(VkUrl) ||
         !string.IsNullOrWhiteSpace(TelegramUrl) ||
         !string.IsNullOrWhiteSpace(WebsiteUrl));
}

public class MovementLeader
{
    public int Id { get; set; }
    public int MovementId { get; set; }
    public Movement Movement { get; set; } = null!;
    [Required] public string UserId { get; set; } = string.Empty;
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
}

public class MovementLeaderRequest
{
    public int Id { get; set; }
    [Required] public string UserId { get; set; } = string.Empty;
    [Required, MaxLength(120)] public string MovementName { get; set; } = string.Empty;
    [Required, MaxLength(80)] public string MovementType { get; set; } = string.Empty;
    [MaxLength(1000)] public string VerificationInfo { get; set; } = string.Empty;
    public RequestStatus Status { get; set; } = RequestStatus.Pending;
    [MaxLength(1000)] public string AdminComment { get; set; } = string.Empty;
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewedByUserId { get; set; }
}

public class MovementJoinRequest
{
    public int Id { get; set; }
    public int MovementId { get; set; }
    public Movement Movement { get; set; } = null!;
    [Required] public string UserId { get; set; } = string.Empty;
    [MaxLength(1000)] public string Message { get; set; } = string.Empty;
    public RequestStatus Status { get; set; } = RequestStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
}
