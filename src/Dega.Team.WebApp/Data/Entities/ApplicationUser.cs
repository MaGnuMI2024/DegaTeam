using Microsoft.AspNetCore.Identity;

namespace Dega.Team.WebApp.Data.Entities;

public class ApplicationUser : IdentityUser
{
    public UserProfile? Profile { get; set; }

    public bool IsBanned { get; set; }
    public string? BanReason { get; set; }
    public DateTime? BannedAt { get; set; }
    public string? BannedByUserId { get; set; }
}
