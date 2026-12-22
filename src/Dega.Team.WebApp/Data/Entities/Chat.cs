namespace Dega.Team.WebApp.Data.Entities;

// Legacy persistence type kept for compatibility with the original database schema.
// The messaging feature, UI route, hub, and runtime service are removed from this release.
public class Chat
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public bool IsGroup { get; set; }
    public int? TeamId { get; set; }
    public DateTime LastMessageAt { get; set; } = DateTime.UtcNow;
    public ICollection<Message> Messages { get; set; } = new List<Message>();
}
