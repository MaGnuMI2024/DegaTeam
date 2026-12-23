using Dega.Team.WebApp.Data.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TeamEntity = Dega.Team.WebApp.Data.Entities.Team;

namespace Dega.Team.WebApp.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();
    public DbSet<StudentVerificationRequest> StudentVerificationRequests => Set<StudentVerificationRequest>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<EventFavorite> EventFavorites => Set<EventFavorite>();
    public DbSet<EventSubmission> EventSubmissions => Set<EventSubmission>();
    public DbSet<ModeratorApplication> ModeratorApplications => Set<ModeratorApplication>();
    public DbSet<AdminAuditLog> AdminAuditLogs => Set<AdminAuditLog>();
    public DbSet<TeamEntity> Teams => Set<TeamEntity>();
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();
    public DbSet<Movement> Movements => Set<Movement>();
    public DbSet<MovementLeader> MovementLeaders => Set<MovementLeader>();
    public DbSet<MovementLeaderRequest> MovementLeaderRequests => Set<MovementLeaderRequest>();
    public DbSet<MovementJoinRequest> MovementJoinRequests => Set<MovementJoinRequest>();
    // Legacy tables remain in the schema for backward compatibility; messaging UI and runtime are removed.
    public DbSet<Chat> Chats => Set<Chat>();
    public DbSet<ChatMember> ChatMembers => Set<ChatMember>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<EventRegistration> EventRegistrations => Set<EventRegistration>();
    public DbSet<TeamJoinRequest> TeamJoinRequests => Set<TeamJoinRequest>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<BanAppeal> BanAppeals => Set<BanAppeal>();
    public DbSet<UserComplaint> UserComplaints => Set<UserComplaint>();
    public DbSet<UserComplaintEvidence> UserComplaintEvidence => Set<UserComplaintEvidence>();
    public DbSet<EventVenueOverride> EventVenueOverrides => Set<EventVenueOverride>();
    public DbSet<EventAdminOverride> EventAdminOverrides => Set<EventAdminOverride>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<ChatMember>().HasIndex(x => new { x.ChatId, x.UserId }).IsUnique();
        builder.Entity<ChatMember>().HasIndex(x => new { x.UserId, x.IsHidden });
        builder.Entity<TeamEntity>().HasIndex(x => x.EventTitle).IsUnique();
        builder.Entity<MovementLeader>().HasIndex(x => new { x.MovementId, x.UserId }).IsUnique();
        builder.Entity<MovementJoinRequest>()
            .HasIndex(x => new { x.MovementId, x.UserId })
            .IsUnique()
            .HasFilter("\"Status\" = 0");
        builder.Entity<Event>().HasIndex(x => x.ExternalId).IsUnique();
        builder.Entity<EventFavorite>().HasIndex(x => new { x.UserId, x.EventKey }).IsUnique();
        builder.Entity<EventSubmission>().HasIndex(x => new { x.Status, x.SubmittedAt });
        builder.Entity<EventSubmission>().HasIndex(x => x.SubmittedByUserId);
        builder.Entity<ModeratorApplication>().HasIndex(x => new { x.UserId, x.Status })
            .HasFilter("\"Status\" = 0").IsUnique();
        builder.Entity<ModeratorApplication>().HasIndex(x => new { x.Status, x.SubmittedAt });
        builder.Entity<AdminAuditLog>().HasIndex(x => new { x.TargetUserId, x.CreatedAt });
        builder.Entity<EventRegistration>().HasIndex(x => new { x.UserId, x.EventTitle }).IsUnique();
        builder.Entity<TeamJoinRequest>().HasIndex(x => new { x.TeamId, x.UserId }).IsUnique();
        builder.Entity<UserProfile>().HasIndex(x => x.UserId).IsUnique();
        builder.Entity<StudentVerificationRequest>().HasIndex(x => x.UserId).IsUnique();
        builder.Entity<StudentVerificationRequest>()
            .HasOne<ApplicationUser>()
            .WithOne()
            .HasForeignKey<StudentVerificationRequest>(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Entity<TeamMember>().HasIndex(x => new { x.TeamId, x.UserId }).IsUnique();
        builder.Entity<PushSubscription>().HasIndex(x => new { x.UserId, x.Endpoint }).IsUnique();
        builder.Entity<Notification>().HasIndex(x => new { x.UserId, x.CreatedAt });
        builder.Entity<BanAppeal>()
            .HasIndex(x => x.UserId)
            .IsUnique()
            .HasFilter("\"Status\" = 0");
        builder.Entity<UserComplaint>().HasIndex(x => new { x.ReporterUserId, x.TargetUserId }).IsUnique();
        builder.Entity<UserComplaint>().HasIndex(x => new { x.TargetUserId, x.Status });
        builder.Entity<UserComplaint>()
            .HasMany(x => x.Evidence)
            .WithOne(x => x.Complaint)
            .HasForeignKey(x => x.ComplaintId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Entity<EventVenueOverride>().HasIndex(x => x.EventTitle).IsUnique();
        builder.Entity<EventAdminOverride>().HasIndex(x => x.EventKey).IsUnique();

        builder.Entity<Chat>()
            .HasMany(x => x.Messages)
            .WithOne(x => x.Chat)
            .HasForeignKey(x => x.ChatId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<TeamEntity>()
            .HasMany(x => x.Members)
            .WithOne(x => x.Team)
            .HasForeignKey(x => x.TeamId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Entity<TeamEntity>()
            .HasMany(x => x.JoinRequests)
            .WithOne(x => x.Team)
            .HasForeignKey(x => x.TeamId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Entity<Movement>()
            .HasMany(x => x.Leaders)
            .WithOne(x => x.Movement)
            .HasForeignKey(x => x.MovementId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Entity<Movement>()
            .HasMany(x => x.JoinRequests)
            .WithOne(x => x.Movement)
            .HasForeignKey(x => x.MovementId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}