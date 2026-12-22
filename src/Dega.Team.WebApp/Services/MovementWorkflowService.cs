using Dega.Team.WebApp.Data;
using Dega.Team.WebApp.Data.Entities;
using Dega.Team.WebApp.Integrations.University;
using Microsoft.EntityFrameworkCore;

namespace Dega.Team.WebApp.Services;

public enum MovementWorkflowResult
{
    Success,
    InvalidInput,
    DuplicatePendingRequest,
    NotFound,
    NotAuthorized,
    AlreadyReviewed,
    NotAvailable
}

public sealed record MovementLeaderRequestInput(string MovementName, string MovementType, string VerificationInfo);

public sealed record MovementEditorInput(
    string Name,
    string Type,
    string Summary,
    string Description,
    string ImageUrl,
    string VkUrl,
    string TelegramUrl,
    string WebsiteUrl,
    string MeetingInfo,
    bool IsRecruiting);

public sealed class MovementWorkflowService(
    ApplicationDbContext db,
    IPushNotificationService notifications)
{
    public async Task<MovementWorkflowResult> SubmitLeaderRequestAsync(
        string userId,
        MovementLeaderRequestInput input,
        CancellationToken cancellationToken = default)
    {
        var name = input.MovementName.Trim();
        var type = input.MovementType.Trim();
        var verificationInfo = input.VerificationInfo.Trim();
        if (string.IsNullOrWhiteSpace(userId) ||
            string.IsNullOrWhiteSpace(name) ||
            string.IsNullOrWhiteSpace(type) ||
            name.Length > 120 ||
            type.Length > 80 ||
            verificationInfo.Length > 1000)
            return MovementWorkflowResult.InvalidInput;

        var normalizedName = name.ToLowerInvariant();
        if (await db.MovementLeaderRequests.AnyAsync(request =>
                request.UserId == userId &&
                request.Status == RequestStatus.Pending &&
                request.MovementName.ToLower() == normalizedName,
                cancellationToken))
            return MovementWorkflowResult.DuplicatePendingRequest;

        db.MovementLeaderRequests.Add(new MovementLeaderRequest
        {
            UserId = userId,
            MovementName = name,
            MovementType = type,
            VerificationInfo = verificationInfo
        });
        await db.SaveChangesAsync(cancellationToken);
        return MovementWorkflowResult.Success;
    }

    public async Task<MovementWorkflowResult> ReviewLeaderRequestAsync(
        int requestId,
        string reviewerUserId,
        bool approve,
        string? comment = null,
        CancellationToken cancellationToken = default)
    {
        var request = await db.MovementLeaderRequests
            .FirstOrDefaultAsync(item => item.Id == requestId, cancellationToken);
        if (request is null)
            return MovementWorkflowResult.NotFound;
        if (request.Status != RequestStatus.Pending)
            return MovementWorkflowResult.AlreadyReviewed;

        request.Status = approve ? RequestStatus.Accepted : RequestStatus.Rejected;
        request.AdminComment = (comment ?? string.Empty).Trim();
        request.ReviewedAt = DateTime.UtcNow;
        request.ReviewedByUserId = reviewerUserId;

        if (approve)
        {
            var movement = new Movement
            {
                Name = request.MovementName,
                Type = request.MovementType,
                Leaders =
                {
                    new MovementLeader { UserId = request.UserId }
                }
            };
            db.Movements.Add(movement);
        }

        await db.SaveChangesAsync(cancellationToken);
        await notifications.SendAsync(
            request.UserId,
            approve ? "Доступ руководителя подтверждён" : "Запрос руководителя отклонён",
            approve
                ? $"Теперь ты можешь заполнить карточку организации «{request.MovementName}»."
                : string.IsNullOrWhiteSpace(request.AdminComment)
                    ? $"Запрос для организации «{request.MovementName}» отклонён."
                    : $"Запрос для организации «{request.MovementName}» отклонён: {request.AdminComment}",
            "/movements/manage");
        return MovementWorkflowResult.Success;
    }

    public async Task<MovementWorkflowResult> SaveMovementAsync(
        int movementId,
        string userId,
        MovementEditorInput input,
        bool submitForReview,
        CancellationToken cancellationToken = default)
    {
        var movement = await db.Movements
            .Include(item => item.Leaders)
            .FirstOrDefaultAsync(item => item.Id == movementId, cancellationToken);
        if (movement is null)
            return MovementWorkflowResult.NotFound;
        if (!movement.Leaders.Any(leader => leader.UserId == userId))
            return MovementWorkflowResult.NotAuthorized;

        var name = input.Name.Trim();
        var type = input.Type.Trim();
        var summary = input.Summary.Trim();
        var description = input.Description.Trim();
        var imageUrl = input.ImageUrl.Trim();
        var meetingInfo = input.MeetingInfo.Trim();
        if (string.IsNullOrWhiteSpace(name) ||
            string.IsNullOrWhiteSpace(type) ||
            name.Length > 120 ||
            type.Length > 80 ||
            summary.Length > 300 ||
            description.Length > 4000 ||
            imageUrl.Length > 1500 ||
            meetingInfo.Length > 500)
            return MovementWorkflowResult.InvalidInput;

        if (!SocialLinks.TryNormalizeVk(input.VkUrl, out var vkUrl) ||
            !SocialLinks.TryNormalizeTelegram(input.TelegramUrl, out var telegramUrl) ||
            !TryNormalizeWebsite(input.WebsiteUrl, out var websiteUrl) ||
            !TryNormalizeImageUrl(imageUrl, out imageUrl))
            return MovementWorkflowResult.InvalidInput;

        if ((submitForReview || movement.PublicationStatus == MovementPublicationStatus.Published) &&
            (string.IsNullOrWhiteSpace(summary) ||
             string.IsNullOrWhiteSpace(description) ||
             (string.IsNullOrWhiteSpace(vkUrl) &&
              string.IsNullOrWhiteSpace(telegramUrl) &&
              string.IsNullOrWhiteSpace(websiteUrl))))
            return MovementWorkflowResult.InvalidInput;

        movement.Name = name;
        movement.Type = type;
        movement.Summary = summary;
        movement.Description = description;
        movement.ImageUrl = imageUrl;
        movement.VkUrl = vkUrl;
        movement.TelegramUrl = telegramUrl;
        movement.WebsiteUrl = websiteUrl;
        movement.MeetingInfo = meetingInfo;
        movement.IsRecruiting = input.IsRecruiting;
        movement.UpdatedAt = DateTime.UtcNow;

        if (submitForReview)
        {
            if (movement.PublicationStatus != MovementPublicationStatus.Published)
            {
                movement.PublicationStatus = MovementPublicationStatus.PendingReview;
                movement.AdminComment = string.Empty;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return MovementWorkflowResult.Success;
    }

    public async Task<MovementWorkflowResult> ReviewPublicationAsync(
        int movementId,
        string reviewerUserId,
        bool approve,
        string? comment = null,
        CancellationToken cancellationToken = default)
    {
        var movement = await db.Movements
            .Include(item => item.Leaders)
            .FirstOrDefaultAsync(item => item.Id == movementId, cancellationToken);
        if (movement is null)
            return MovementWorkflowResult.NotFound;
        if (movement.PublicationStatus != MovementPublicationStatus.PendingReview)
            return MovementWorkflowResult.AlreadyReviewed;
        if (approve && !movement.IsReadyForPublication)
            return MovementWorkflowResult.InvalidInput;

        movement.PublicationStatus = approve
            ? MovementPublicationStatus.Published
            : MovementPublicationStatus.Draft;
        movement.AdminComment = (comment ?? string.Empty).Trim();
        movement.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        foreach (var leaderId in movement.Leaders.Select(leader => leader.UserId).Distinct())
        {
            await notifications.SendAsync(
                leaderId,
                approve ? "Карточка организации опубликована" : "Карточку нужно доработать",
                approve
                    ? $"Организация «{movement.Name}» появилась в разделе «Движения»."
                    : string.IsNullOrWhiteSpace(movement.AdminComment)
                        ? $"Карточка «{movement.Name}» возвращена на доработку."
                        : $"Карточка «{movement.Name}» возвращена на доработку: {movement.AdminComment}",
                "/movements/manage");
        }

        return MovementWorkflowResult.Success;
    }

    public async Task<MovementWorkflowResult> SubmitJoinRequestAsync(
        int movementId,
        string userId,
        string message,
        CancellationToken cancellationToken = default)
    {
        var movement = await db.Movements
            .Include(item => item.Leaders)
            .FirstOrDefaultAsync(item =>
                item.Id == movementId &&
                item.PublicationStatus == MovementPublicationStatus.Published,
                cancellationToken);
        if (movement is null || !movement.IsRecruiting)
            return MovementWorkflowResult.NotAvailable;
        if (movement.Leaders.Any(leader => leader.UserId == userId))
            return MovementWorkflowResult.NotAuthorized;

        var trimmedMessage = message.Trim();
        if (trimmedMessage.Length > 1000)
            return MovementWorkflowResult.InvalidInput;
        if (await db.MovementJoinRequests.AnyAsync(request =>
                request.MovementId == movementId &&
                request.UserId == userId &&
                request.Status == RequestStatus.Pending,
                cancellationToken))
            return MovementWorkflowResult.DuplicatePendingRequest;

        db.MovementJoinRequests.Add(new MovementJoinRequest
        {
            MovementId = movementId,
            UserId = userId,
            Message = trimmedMessage
        });
        await db.SaveChangesAsync(cancellationToken);

        foreach (var leaderId in movement.Leaders.Select(leader => leader.UserId).Distinct())
        {
            await notifications.SendAsync(
                leaderId,
                "Новая заявка в организацию",
                $"Пользователь отправил заявку в «{movement.Name}».",
                "/movements/manage");
        }
        return MovementWorkflowResult.Success;
    }

    public async Task<MovementWorkflowResult> ReviewJoinRequestAsync(
        int requestId,
        string userId,
        bool approve,
        CancellationToken cancellationToken = default)
    {
        var request = await db.MovementJoinRequests
            .Include(item => item.Movement)
            .ThenInclude(item => item.Leaders)
            .FirstOrDefaultAsync(item => item.Id == requestId, cancellationToken);
        if (request is null)
            return MovementWorkflowResult.NotFound;
        if (!request.Movement.Leaders.Any(leader => leader.UserId == userId))
            return MovementWorkflowResult.NotAuthorized;
        if (request.Status != RequestStatus.Pending)
            return MovementWorkflowResult.AlreadyReviewed;

        request.Status = approve ? RequestStatus.Accepted : RequestStatus.Rejected;
        request.ReviewedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await notifications.SendAsync(
            request.UserId,
            approve ? "Заявка принята" : "Заявка отклонена",
            approve
                ? $"Твоя заявка в «{request.Movement.Name}» принята."
                : $"Твоя заявка в «{request.Movement.Name}» отклонена.",
            $"/movements/{request.MovementId}");
        return MovementWorkflowResult.Success;
    }

    private static bool TryNormalizeWebsite(string? value, out string normalizedUrl)
    {
        normalizedUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
            return true;

        var candidate = value.Trim();
        if (!candidate.Contains("://", StringComparison.Ordinal))
            candidate = $"https://{candidate}";

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !uri.IsDefaultPort ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            string.IsNullOrWhiteSpace(uri.Host))
            return false;

        normalizedUrl = uri.GetLeftPart(UriPartial.Path) + uri.Query + uri.Fragment;
        return true;
    }

    private static bool TryNormalizeImageUrl(string? value, out string normalizedUrl)
    {
        normalizedUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
            return true;

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !uri.IsDefaultPort ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            string.IsNullOrWhiteSpace(uri.Host))
            return false;

        normalizedUrl = uri.GetLeftPart(UriPartial.Path) + uri.Query + uri.Fragment;
        return true;
    }
}
