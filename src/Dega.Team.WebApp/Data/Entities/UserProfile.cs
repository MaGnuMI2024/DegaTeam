using System.ComponentModel.DataAnnotations;

namespace Dega.Team.WebApp.Data.Entities;

public class UserProfile
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;

    [Required, MaxLength(100)]
    public string FullName { get; set; } = string.Empty;

    public string AvatarUrl { get; set; } = "/images/avatars/default.svg";

    // Специфика ДГТУ (Ростов-на-Дону)
    public string University { get; set; } = "ДГТУ";
    public string Faculty { get; set; } = "";
    public int Course { get; set; } = 1;
    public bool IsVerifiedStudent { get; set; } = false;

    [MaxLength(500)]
    public string Bio { get; set; } = string.Empty;

    public string SkillsJson { get; set; } = "[]";
    [MaxLength(500)]
    public string VkUrl { get; set; } = string.Empty;
    [MaxLength(500)]
    public string TelegramUrl { get; set; } = string.Empty;
    public bool ShowContacts { get; set; }
}
