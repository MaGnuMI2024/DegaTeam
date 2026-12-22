using System.Text.RegularExpressions;
using Dega.Team.WebApp.Data;
using Microsoft.EntityFrameworkCore;

namespace Dega.Team.WebApp.Integrations.University;

public sealed class EventReminderService(IServiceScopeFactory scopeFactory, ILogger<EventReminderService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await SendRemindersAsync(stoppingToken); }
            catch (Exception ex) { logger.LogWarning(ex, "Event reminder scan failed"); }
            try { await timer.WaitForNextTickAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    private async Task SendRemindersAsync(CancellationToken token)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var push = scope.ServiceProvider.GetRequiredService<IPushNotificationService>();
        var registrations = await db.EventRegistrations.AsNoTracking().ToListAsync(token);
        var now = DateTime.Now;
        foreach (var candidate in registrations)
        {
            var eventWasDeleted = await db.EventAdminOverrides.AsNoTracking().AnyAsync(item =>
                item.IsDeleted && item.Title == candidate.EventTitle, token);
            if (eventWasDeleted) continue;

            var date = ParseDate(candidate.EventDateText);
            if (date is null) continue;
            var until = date.Value - now;
            // Reminder is delivered once during the 24-hour window before the event.
            if (until < TimeSpan.Zero || until > TimeSpan.FromHours(24)) continue;

            // Re-check the live registration immediately before delivery. If a user
            // cancelled after the scan started, no email or push reminder is sent.
            var stillRegistered = await db.EventRegistrations.AsNoTracking().AnyAsync(r =>
                r.Id == candidate.Id && r.UserId == candidate.UserId && r.EventTitle == candidate.EventTitle, token);
            if (!stillRegistered) continue;

            var title = "Скоро мероприятие";
            var body = $"Напоминание: «{candidate.EventTitle}» состоится {candidate.EventDateText}.";
            var alreadySent = await db.Notifications.AsNoTracking().AnyAsync(n =>
                n.UserId == candidate.UserId && n.Title == title && n.Body == body, token);
            if (alreadySent) continue;

            // Final cancellation check before either channel is triggered.
            stillRegistered = await db.EventRegistrations.AsNoTracking().AnyAsync(r => r.Id == candidate.Id, token);
            if (!stillRegistered) continue;

            await push.SendAsync(candidate.UserId, title, body, "/events");
        }
    }

    private static DateTime? ParseDate(string text)
    {
        var match = Regex.Match(text ?? "", @"(\d{1,2})\s+([а-яё]+)(?:\s+(20\d{2}))?", RegexOptions.IgnoreCase);
        if (!match.Success || !int.TryParse(match.Groups[1].Value, out var day)) return null;
        var months = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        { ["января"] = 1, ["февраля"] = 2, ["марта"] = 3, ["апреля"] = 4, ["мая"] = 5, ["июня"] = 6, ["июля"] = 7, ["августа"] = 8, ["сентября"] = 9, ["октября"] = 10, ["ноября"] = 11, ["декабря"] = 12 };
        if (!months.TryGetValue(match.Groups[2].Value, out var month)) return null;
        var year = match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : DateTime.Now.Year;
        try
        {
            var date = new DateTime(year, month, day);
            if (!match.Groups[3].Success && date < DateTime.Today.AddDays(-1)) date = date.AddYears(1);
            return date;
        }
        catch { return null; }
    }
}
