using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Dega.Team.WebApp.Data.Entities;

public class Event
{
    public const string ManualExternalIdPrefix = "manual:";

    public int Id { get; set; }
    public string ExternalId { get; set; } = string.Empty;
    [Required, MaxLength(250)] public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public DateTime EventDate { get; set; } = DateTime.UtcNow;
    public string Location { get; set; } = "ДГТУ, пл. Гагарина, 1";
    public string ImageUrl { get; set; } = "/images/events/dstu-banner.svg";
    [MaxLength(1500)] public string VideoUrl { get; set; } = string.Empty;
    public string SourceUrl { get; set; } = string.Empty;
    public bool IsFeatured { get; set; }
    public bool IsTop { get; set; }
}

public class EventFavorite
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    [MaxLength(1500)] public string EventKey { get; set; } = string.Empty;
    [Required, MaxLength(250)] public string Title { get; set; } = string.Empty;
    [MaxLength(80)] public string Category { get; set; } = string.Empty;
    [MaxLength(150)] public string DateText { get; set; } = string.Empty;
    [MaxLength(1500)] public string Url { get; set; } = string.Empty;
    [MaxLength(1500)] public string ImageUrl { get; set; } = string.Empty;
    [MaxLength(1500)] public string VideoUrl { get; set; } = string.Empty;
    [MaxLength(500)] public string Location { get; set; } = string.Empty;
    public bool IsTop { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
    [NotMapped]
    public bool HasImage =>
        !string.IsNullOrWhiteSpace(ImageUrl) &&
        !ImageUrl.EndsWith("/images/events/dstu-banner.svg", StringComparison.OrdinalIgnoreCase);
}

public class Team
{
    public int Id { get; set; }
    [Required, MaxLength(120)] public string Name { get; set; } = string.Empty;
    [MaxLength(600)] public string Description { get; set; } = string.Empty;
    public string RequiredRolesJson { get; set; } = string.Empty;
    public int MaxMembers { get; set; } = 5;
    public bool IsOpen { get; set; } = true;

    // Привязка к конкретному мероприятию (1 команда на 1 мероприятие от создателя)
    [Required] public string EventTitle { get; set; } = string.Empty;
    public string InviteCode { get; set; } = Guid.NewGuid().ToString("N")[..10];

    public string OwnerId { get; set; } = string.Empty;
    public string OwnerName { get; set; } = string.Empty;
    [MaxLength(500)] public string TeamChatUrl { get; set; } = string.Empty;
    public ICollection<TeamMember> Members { get; set; } = new List<TeamMember>();
    public ICollection<TeamJoinRequest> JoinRequests { get; set; } = new List<TeamJoinRequest>();
}

public class TeamMember
{
    public int Id { get; set; }
    public int TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public string UserId { get; set; } = string.Empty;
    public string Role { get; set; } = "Участник";
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
}
