using System.Net;
using System.Text.Json;
using Dega.Team.WebApp.Data;
using Dega.Team.WebApp.Data.Entities;
using Microsoft.EntityFrameworkCore;
using WebPush;

namespace Dega.Team.WebApp.Integrations.University;

public sealed record PushSubscriptionRequest(
    string Endpoint,
    string P256dh,
    string Auth);

public interface IPushNotificationService
{
    Task SendAsync(string userId, string title, string body, string? link = null);
}

public sealed class PushNotificationService(
    VapidKeyStore keyStore,
    ApplicationDbContext db,
    IEmailNotificationService emailNotifications,
    ILogger<PushNotificationService> logger) : IPushNotificationService
{
    public async Task SendAsync(string userId, string title, string body, string? link = null)
    {
        db.Notifications.Add(new Notification
        {
            UserId = userId,
            Title = title,
            Body = body,
            Link = link
        });
        await db.SaveChangesAsync();

        var recipientEmail = await db.Users
            .AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => user.Email)
            .FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(recipientEmail))
        {
            logger.LogWarning("Notification recipient {UserId} has no email address", userId);
        }
        else
        {
            var safeBody = WebUtility.HtmlEncode(body)
                .Replace("\r\n", "<br/>")
                .Replace("\n", "<br/>");
            await emailNotifications.SendNotificationEmailAsync(recipientEmail, title, $"<p>{safeBody}</p>");
        }

        var subscriptions = await db.PushSubscriptions
            .Where(x => x.UserId == userId)
            .ToListAsync();
        if (subscriptions.Count == 0) return;

        var keys = keyStore.Get();
        var payload = JsonSerializer.Serialize(new
        {
            title,
            body,
            url = link ?? "/"
        });
        var vapid = new VapidDetails(keys.Subject, keys.PublicKey, keys.PrivateKey);
        var client = new WebPushClient();

        foreach (var subscription in subscriptions)
        {
            try
            {
                await client.SendNotificationAsync(
                    new WebPush.PushSubscription(
                        subscription.Endpoint,
                        subscription.P256dh,
                        subscription.Auth),
                    payload,
                    vapid);
            }
            catch (WebPushException ex)
            {
                logger.LogWarning(ex, "Web Push delivery failed for subscription {SubscriptionId}", subscription.Id);
                if (ex.StatusCode is System.Net.HttpStatusCode.Gone)
                {
                    db.PushSubscriptions.Remove(subscription);
                }
            }
        }
        await db.SaveChangesAsync();
    }
}
