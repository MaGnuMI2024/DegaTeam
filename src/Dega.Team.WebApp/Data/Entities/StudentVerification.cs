using System.ComponentModel.DataAnnotations;

namespace Dega.Team.WebApp.Data.Entities;

public enum StudentVerificationStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

public sealed class StudentVerificationRequest
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string ImageContentType { get; set; } = string.Empty;

    [Required]
    public byte[] ImageData { get; set; } = [];

    public StudentVerificationStatus Status { get; set; } = StudentVerificationStatus.Pending;

    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;

    [MaxLength(1000)]
    public string? AdminComment { get; set; }

    public DateTime? ReviewedAt { get; set; }

    public string? ReviewedByUserId { get; set; }
}
