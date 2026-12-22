namespace Dega.Team.WebApp.Data.Entities;

// Legacy persistence type only. No messaging surface is registered in the app.
public class ChatMember
{
    public int Id { get; set; }
    public int ChatId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public bool IsHidden { get; set; }
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
}
