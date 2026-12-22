using Dega.Team.WebApp.Data;
using Dega.Team.WebApp.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Dega.Team.WebApp.Services;

public enum StudentVerificationSubmissionResult
{
    Submitted,
    Pending,
    Approved,
    UserNotFound
}

public enum StudentVerificationReviewResult
{
    Reviewed,
    CommentRequired,
    CommentTooLong,
    StudentDataRequired,
    StudentDataInvalid,
    AlreadyReviewed
}

public sealed record StudentVerificationStudentData(string FullName, string Faculty, int? Course);

public sealed class StudentVerificationService(IDbContextFactory<ApplicationDbContext> dbFactory)
{
    public const long MaxImageBytes = 5 * 1024 * 1024;
    public const int MaxAdminCommentLength = 1000;

    public static string? DetectImageContentType(ReadOnlySpan<byte> imageData)
    {
        if (imageData.Length >= 3 &&
            imageData[0] == 0xFF && imageData[1] == 0xD8 && imageData[2] == 0xFF)
            return "image/jpeg";

        if (imageData.Length >= 8 &&
            imageData[0] == 0x89 && imageData[1] == 0x50 && imageData[2] == 0x4E && imageData[3] == 0x47 &&
            imageData[4] == 0x0D && imageData[5] == 0x0A && imageData[6] == 0x1A && imageData[7] == 0x0A)
            return "image/png";

        if (imageData.Length >= 12 &&
            imageData[0] == 0x52 && imageData[1] == 0x49 && imageData[2] == 0x46 && imageData[3] == 0x46 &&
            imageData[8] == 0x57 && imageData[9] == 0x45 && imageData[10] == 0x42 && imageData[11] == 0x50)
            return "image/webp";

        return null;
    }

    public async Task<StudentVerificationSubmissionResult> SubmitAsync(
        string userId,
        byte[] imageData,
        string imageContentType,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentNullException.ThrowIfNull(imageData);
        if (imageData.Length <= 0 || imageData.LongLength > MaxImageBytes ||
            DetectImageContentType(imageData) != imageContentType)
            throw new ArgumentException("The student card must be a supported image no larger than 5 MB.", nameof(imageData));

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var user = await db.Users
            .Include(item => item.Profile)
            .FirstOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null)
            return StudentVerificationSubmissionResult.UserNotFound;

        var requestStatus = await db.StudentVerificationRequests
            .Where(item => item.UserId == userId)
            .Select(item => (StudentVerificationStatus?)item.Status)
            .FirstOrDefaultAsync(cancellationToken);
        if (user.Profile?.IsVerifiedStudent == true ||
            requestStatus == StudentVerificationStatus.Approved)
            return StudentVerificationSubmissionResult.Approved;

        if (requestStatus == StudentVerificationStatus.Pending)
            return StudentVerificationSubmissionResult.Pending;

        if (requestStatus == StudentVerificationStatus.Rejected)
        {
            var submittedAt = DateTime.UtcNow;
            var updatedCount = await db.StudentVerificationRequests
                .Where(item => item.UserId == userId && item.Status == StudentVerificationStatus.Rejected)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.ImageData, imageData)
                    .SetProperty(item => item.ImageContentType, imageContentType)
                    .SetProperty(item => item.Status, StudentVerificationStatus.Pending)
                    .SetProperty(item => item.SubmittedAt, submittedAt)
                    .SetProperty(item => item.ReviewedAt, (DateTime?)null)
                    .SetProperty(item => item.ReviewedByUserId, (string?)null), cancellationToken);
            if (updatedCount > 0)
                return StudentVerificationSubmissionResult.Submitted;

            requestStatus = await db.StudentVerificationRequests
                .Where(item => item.UserId == userId)
                .Select(item => (StudentVerificationStatus?)item.Status)
                .FirstOrDefaultAsync(cancellationToken);
            if (requestStatus == StudentVerificationStatus.Pending)
                return StudentVerificationSubmissionResult.Pending;
            if (requestStatus == StudentVerificationStatus.Approved)
                return StudentVerificationSubmissionResult.Approved;
        }

        db.StudentVerificationRequests.Add(new StudentVerificationRequest
        {
            UserId = userId,
            ImageData = imageData,
            ImageContentType = imageContentType,
            SubmittedAt = DateTime.UtcNow
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await using var checkDb = await dbFactory.CreateDbContextAsync(cancellationToken);
            var currentStatus = await checkDb.StudentVerificationRequests
                .Where(item => item.UserId == userId)
                .Select(item => (StudentVerificationStatus?)item.Status)
                .FirstOrDefaultAsync(cancellationToken);
            if (currentStatus == StudentVerificationStatus.Pending)
                return StudentVerificationSubmissionResult.Pending;
            if (currentStatus == StudentVerificationStatus.Approved)
                return StudentVerificationSubmissionResult.Approved;

            throw;
        }

        return StudentVerificationSubmissionResult.Submitted;
    }

    public async Task<StudentVerificationReviewResult> ReviewAsync(
        int requestId,
        string reviewerUserId,
        bool approve,
        string? comment,
        StudentVerificationStudentData? studentData = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reviewerUserId);
        if (!approve && string.IsNullOrWhiteSpace(comment))
            return StudentVerificationReviewResult.CommentRequired;
        if (!approve && comment!.Trim().Length > MaxAdminCommentLength)
            return StudentVerificationReviewResult.CommentTooLong;
        if (approve && (studentData is null ||
                        string.IsNullOrWhiteSpace(studentData.FullName) ||
                        string.IsNullOrWhiteSpace(studentData.Faculty) ||
                        studentData.Course is null))
            return StudentVerificationReviewResult.StudentDataRequired;
        if (approve && (studentData!.FullName.Trim().Length > 100 ||
                        !DstuFacultyCatalog.Options.Contains(studentData.Faculty, StringComparer.Ordinal) ||
                        studentData.Course is < 1 or > 6))
            return StudentVerificationReviewResult.StudentDataInvalid;

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var userId = await db.StudentVerificationRequests
            .Where(item => item.Id == requestId && item.Status == StudentVerificationStatus.Pending)
            .Select(item => item.UserId)
            .FirstOrDefaultAsync(cancellationToken);
        if (userId is null)
            return StudentVerificationReviewResult.AlreadyReviewed;

        var reviewedAt = DateTime.UtcNow;
        var status = approve ? StudentVerificationStatus.Approved : StudentVerificationStatus.Rejected;
        var updatedCount = await db.StudentVerificationRequests
            .Where(item => item.Id == requestId && item.Status == StudentVerificationStatus.Pending)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.Status, status)
                .SetProperty(item => item.AdminComment, approve ? null : comment!.Trim())
                .SetProperty(item => item.ReviewedAt, reviewedAt)
                .SetProperty(item => item.ReviewedByUserId, reviewerUserId), cancellationToken);
        if (updatedCount == 0)
            return StudentVerificationReviewResult.AlreadyReviewed;

        if (approve)
        {
            var profile = await db.UserProfiles.FirstOrDefaultAsync(item => item.UserId == userId, cancellationToken);
            if (profile is null)
            {
                profile = new UserProfile
                {
                    UserId = userId,
                    FullName = studentData!.FullName.Trim(),
                    Faculty = studentData.Faculty,
                    Course = studentData.Course!.Value,
                    University = "ДГТУ",
                    IsVerifiedStudent = true
                };
                db.UserProfiles.Add(profile);
            }
            else
            {
                profile.FullName = studentData!.FullName.Trim();
                profile.Faculty = studentData.Faculty;
                profile.Course = studentData.Course!.Value;
                profile.IsVerifiedStudent = true;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return StudentVerificationReviewResult.Reviewed;
    }
}
