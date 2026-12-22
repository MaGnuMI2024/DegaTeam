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
