using Dega.Team.WebApp.Data;
using Dega.Team.WebApp.Data.Entities;
using Dega.Team.WebApp.Integrations.University;
using Dega.Team.WebApp.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using TeamEntity = Dega.Team.WebApp.Data.Entities.Team;

namespace Dega.Team.Tests;

public sealed class CriticalScenariosTests
{
    [Fact]
    public async Task Migration_creates_database_and_unique_constraints()
    {
        var file = Path.Combine(Path.GetTempPath(), $"dega-{Guid.NewGuid():N}.db");
        try
        {
            await using var db = CreateContext(file);
            await db.Database.MigrateAsync();

            Assert.True(await db.Database.CanConnectAsync());
            Assert.True(await db.Database.GetPendingMigrationsAsync() is var pending && pending.Any() == false);

            db.Teams.Add(new TeamEntity
            {
                Name = "Team A",
                EventTitle = "Hackathon",
                OwnerId = "owner",
                OwnerName = "Owner"
            });
            await db.SaveChangesAsync();

            db.Teams.Add(new TeamEntity
            {
                Name = "Team B",
                EventTitle = "Hackathon",
                OwnerId = "owner-2",
                OwnerName = "Owner 2"
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(file)) File.Delete(file);
        }
    }

    [Fact]
    public async Task Student_verification_can_be_resubmitted_after_rejection_and_preserves_the_reason()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;
        var factory = new TestDbContextFactory(options);
        await using (var setup = new ApplicationDbContext(options))
        {
            await setup.Database.MigrateAsync();
            setup.Users.Add(new ApplicationUser
            {
                Id = "student-1",
                UserName = "student@example.com",
                Email = "student@example.com",
                NormalizedUserName = "STUDENT@EXAMPLE.COM",
                NormalizedEmail = "STUDENT@EXAMPLE.COM"
            });
            setup.UserProfiles.Add(new UserProfile { UserId = "student-1", FullName = "Test Student" });
            await setup.SaveChangesAsync();
        }

        var service = new StudentVerificationService(factory);
        var firstImage = new byte[] { 0xFF, 0xD8, 0xFF, 0x01 };
        var correctedImage = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01 };

        Assert.Equal(
            StudentVerificationSubmissionResult.Submitted,
            await service.SubmitAsync("student-1", firstImage, "image/jpeg"));
        Assert.Equal(
            StudentVerificationSubmissionResult.Pending,
            await service.SubmitAsync("student-1", correctedImage, "image/png"));
        Assert.Equal(
            StudentVerificationReviewResult.CommentRequired,
            await service.ReviewAsync(1, "admin-1", approve: false, comment: "  "));
        Assert.Equal(
            StudentVerificationReviewResult.CommentTooLong,
            await service.ReviewAsync(1, "admin-1", approve: false, comment: new string('x', 1001)));
        Assert.Equal(
            StudentVerificationReviewResult.Reviewed,
            await service.ReviewAsync(1, "admin-1", approve: false, comment: "Фото размыто."));
        Assert.Equal(
            StudentVerificationSubmissionResult.Submitted,
            await service.SubmitAsync("student-1", correctedImage, "image/png"));

        await using var db = new ApplicationDbContext(options);
        var request = await db.StudentVerificationRequests.SingleAsync();
        Assert.Equal(StudentVerificationStatus.Pending, request.Status);
        Assert.Equal("Фото размыто.", request.AdminComment);
        Assert.Equal("image/png", request.ImageContentType);
        Assert.Equal(correctedImage, request.ImageData);
        Assert.Null(request.ReviewedAt);
    }

    [Fact]
    public async Task Approving_student_verification_sets_the_profile_status_and_prevents_another_submission()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;
        var factory = new TestDbContextFactory(options);
        await using (var setup = new ApplicationDbContext(options))
        {
            await setup.Database.MigrateAsync();
            setup.Users.Add(new ApplicationUser
            {
                Id = "student-2",
                UserName = "student2@example.com",
                Email = "student2@example.com",
                NormalizedUserName = "STUDENT2@EXAMPLE.COM",
                NormalizedEmail = "STUDENT2@EXAMPLE.COM"
            });
            setup.UserProfiles.Add(new UserProfile { UserId = "student-2", FullName = "Second Student" });
            await setup.SaveChangesAsync();
        }

        var service = new StudentVerificationService(factory);
        var image = new byte[] { 0xFF, 0xD8, 0xFF, 0x02 };
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SubmitAsync("student-2", [0x00, 0x01, 0x02], "image/jpeg"));
        Assert.Equal(
            StudentVerificationSubmissionResult.Submitted,
            await service.SubmitAsync("student-2", image, "image/jpeg"));
        Assert.Equal(
            StudentVerificationReviewResult.StudentDataRequired,
            await service.ReviewAsync(1, "admin-1", approve: true, comment: null));
        Assert.Equal(
            StudentVerificationReviewResult.StudentDataRequired,
            await service.ReviewAsync(
                1,
                "admin-1",
                approve: true,
                comment: null,
                studentData: new StudentVerificationStudentData(
                    "Иван Иванов",
                    "Информатика и вычислительная техника",
                    null)));
        Assert.Equal(
            StudentVerificationReviewResult.StudentDataInvalid,
            await service.ReviewAsync(
                1,
                "admin-1",
                approve: true,
                comment: null,
                studentData: new StudentVerificationStudentData("Иван Иванов", "Неизвестный факультет", 2)));
        Assert.Equal(
            StudentVerificationReviewResult.Reviewed,
            await service.ReviewAsync(
                1,
                "admin-1",
                approve: true,
                comment: null,
                studentData: new StudentVerificationStudentData(
                    "Иван Иванов",
                    "Информатика и вычислительная техника",
                    2)));
        Assert.Equal(
            StudentVerificationSubmissionResult.Approved,
            await service.SubmitAsync("student-2", image, "image/jpeg"));

        await using var db = new ApplicationDbContext(options);
        var profile = await db.UserProfiles.SingleAsync(profile => profile.UserId == "student-2");
        Assert.True(profile.IsVerifiedStudent);
        Assert.Equal("Иван Иванов", profile.FullName);
        Assert.Equal("Информатика и вычислительная техника", profile.Faculty);
        Assert.Equal(2, profile.Course);
        Assert.Equal(StudentVerificationStatus.Approved,
            (await db.StudentVerificationRequests.SingleAsync()).Status);
    }

    [Fact]
    public void Student_verification_accepts_only_supported_image_signatures()
    {
        Assert.Equal(
            "image/jpeg",
            StudentVerificationService.DetectImageContentType([0xFF, 0xD8, 0xFF, 0x01]));
        Assert.Equal(
            "image/png",
            StudentVerificationService.DetectImageContentType([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]));
        Assert.Null(StudentVerificationService.DetectImageContentType([0x00, 0x01, 0x02]));
    }

    [Fact]
    public async Task Event_registration_is_unique_per_user()
    {
        var file = Path.Combine(Path.GetTempPath(), $"dega-{Guid.NewGuid():N}.db");
        try
        {
            await using var db = CreateContext(file);
            await db.Database.MigrateAsync();

            db.EventRegistrations.Add(new EventRegistration
            {
                UserId = "user-1",
                EventTitle = "Conference",
                EventDateText = "Tomorrow"
            });
            await db.SaveChangesAsync();

            db.EventRegistrations.Add(new EventRegistration
            {
                UserId = "user-1",
                EventTitle = "Conference",
                EventDateText = "Tomorrow"
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(file)) File.Delete(file);
        }
    }

    [Fact]
    public async Task Event_favorites_are_unique_per_user_and_event()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();

        db.EventFavorites.AddRange(
            new EventFavorite { UserId = "user-1", EventKey = "EVENT-1", Title = "Event 1" },
            new EventFavorite { UserId = "user-2", EventKey = "EVENT-1", Title = "Event 1" });
        await db.SaveChangesAsync();

        db.EventFavorites.Add(new EventFavorite
        {
            UserId = "user-1",
            EventKey = "EVENT-1",
            Title = "Event 1"
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public void Event_favorite_does_not_treat_the_default_banner_as_an_image()
    {
        Assert.False(new EventFavorite { ImageUrl = "/images/events/dstu-banner.svg" }.HasImage);
        Assert.True(new EventFavorite { ImageUrl = "/images/events/featured.jpg" }.HasImage);
        Assert.False(new EventFavorite { ImageUrl = "" }.HasImage);
    }

    [Fact]
    public async Task Vk_id_user_info_is_fetched_from_the_provider_using_the_access_token()
    {
        var handler = new CapturingResponseHandler(
            """{"user":{"user_id":12345,"email":"student@example.com","first_name":"Ivan","last_name":"Petrov","avatar":"https://vk.example/avatar.jpg"}}""");
        using var httpClient = new HttpClient(handler);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Authentication:VKID:AppId"] = "54977388" })
            .Build();
        var service = new VkIdUserInfoClient(httpClient, configuration);

        var user = await service.GetUserInfoAsync("access+token", CancellationToken.None);

        Assert.Equal("12345", user.UserId);
        Assert.Equal("student@example.com", user.Email);
        Assert.Equal("Ivan Petrov", user.FullName);
        Assert.Equal("https://vk.example/avatar.jpg", user.AvatarUrl);
        Assert.Equal("https://vk.com/id12345", user.ProfileUrl);
        Assert.Equal("https://id.vk.ru/oauth2/user_info", handler.RequestUri?.GetLeftPart(UriPartial.Path));
        Assert.Equal("54977388", handler.RequestUri?.Query.TrimStart('?').Split('=').Last());
        Assert.Contains("access_token=access%2Btoken", handler.RequestBody);
    }

    [Fact]
    public async Task Vk_id_user_info_rejects_provider_errors()
    {
        var handler = new CapturingResponseHandler("{}", System.Net.HttpStatusCode.Unauthorized);
        using var httpClient = new HttpClient(handler);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Authentication:VKID:AppId"] = "54977388" })
            .Build();
        var service = new VkIdUserInfoClient(httpClient, configuration);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            service.GetUserInfoAsync("invalid-token", CancellationToken.None));
    }

    [Fact]
    public async Task Team_seeking_is_explicit_per_registered_event()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        db.EventRegistrations.AddRange(
            new EventRegistration
            {
                UserId = "student",
                EventTitle = "Contest A",
                IsSeekingTeam = true
            },
            new EventRegistration
            {
                UserId = "student",
                EventTitle = "Contest B",
                IsSeekingTeam = false
            },
            new EventRegistration
            {
                UserId = "other-student",
                EventTitle = "Contest A",
                IsSeekingTeam = false
            });
        await db.SaveChangesAsync();

        var visibleSearchEvents = await db.EventRegistrations
            .Where(registration => registration.IsSeekingTeam)
            .Select(registration => new { registration.UserId, registration.EventTitle })
            .ToListAsync();

        var seeking = Assert.Single(visibleSearchEvents);
        Assert.Equal("student", seeking.UserId);
        Assert.Equal("Contest A", seeking.EventTitle);
    }

    [Fact]
    public async Task Team_invitations_are_distinguished_from_member_requests()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var team = new TeamEntity
        {
            Name = "Open Team",
            EventTitle = "Project Contest",
            OwnerId = "captain",
            OwnerName = "Captain"
        };
        db.Teams.Add(team);
        await db.SaveChangesAsync();

        db.TeamJoinRequests.AddRange(
            new TeamJoinRequest
            {
                TeamId = team.Id,
                UserId = "applicant",
                UserName = "Applicant",
                Message = "I would like to join."
            },
            new TeamJoinRequest
            {
                TeamId = team.Id,
                UserId = "invitee",
                UserName = "Invitee",
                Message = "Captain invites you.",
                IsInvitation = true
            });
        await db.SaveChangesAsync();

        var pendingRequests = await db.TeamJoinRequests
            .Where(request => request.Status == RequestStatus.Pending && !request.IsInvitation)
            .ToListAsync();
        var pendingInvitations = await db.TeamJoinRequests
            .Where(request => request.Status == RequestStatus.Pending && request.IsInvitation)
            .ToListAsync();

        Assert.Equal("applicant", Assert.Single(pendingRequests).UserId);
        Assert.Equal("invitee", Assert.Single(pendingInvitations).UserId);
    }

    [Fact]
    public async Task Manual_events_are_merged_with_cached_university_events()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        db.Events.Add(new Event
        {
            ExternalId = Event.ManualExternalIdPrefix + Guid.NewGuid().ToString("N"),
            Title = "Ручной фестиваль",
            Category = "Культура",
            EventDate = DateTime.UtcNow.AddDays(4),
            Location = "Ростов-на-Дону, ДГТУ",
            Description = "Описание ручного события",
            ImageUrl = "/images/events/festival.jpg",
            SourceUrl = "https://example.com/festival",
            IsFeatured = true,
            IsTop = true
        });
        await db.SaveChangesAsync();

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new DstuNewsService(
            new HttpClient(new StaticResponseHandler(
                "<html><body><article><h4>Открытая научная конференция ДГТУ</h4></article></body></html>")),
            cache: cache,
            dbContextFactory: new TestDbContextFactory(options));

        var firstResult = await service.GetUpcomingEventsAsync();
        var manualEvent = Assert.Single(firstResult, item => item.Title == "Ручной фестиваль");
        Assert.Equal("Культура", manualEvent.Category);
        Assert.Equal("Ростов-на-Дону, ДГТУ", manualEvent.Location);
        Assert.Equal("Описание ручного события", manualEvent.Body);
        Assert.Equal("https://example.com/festival", manualEvent.Url);
        Assert.True(manualEvent.IsTop);
        Assert.Equal("Ручной фестиваль", manualEvent.Title);

        db.Events.Add(new Event
        {
            ExternalId = Event.ManualExternalIdPrefix + Guid.NewGuid().ToString("N"),
            Title = "Вторая ручная лекция",
            Category = "Лекция",
            EventDate = DateTime.UtcNow.AddDays(5),
            Location = "ДГТУ"
        });
        await db.SaveChangesAsync();

        var cachedResult = await service.GetUpcomingEventsAsync();
        var nonTopEvent = Assert.Single(cachedResult, item => item.Title == "Вторая ручная лекция");
        Assert.Equal("Вторая ручная лекция", nonTopEvent.Title);
        Assert.Single(await service.GetUpcomingEventsAsync(categoryFilter: "Культура"));
        Assert.Equal("Ручной фестиваль",
            Assert.Single(await service.GetUpcomingEventsAsync(categoryFilter: "Несуществующая")).Title);
    }

    [Fact]
    public async Task Upcoming_events_are_loaded_from_the_published_DGTU_calendar_api()
    {
        const string response = """
            {
              "data": [
                {
                  "eventID": 2913,
                  "name": "Профориентационный квест",
                  "description": "Мероприятие в Кванториуме",
                  "place": "Гагарина, 1",
                  "dateStart": "2027-01-31T15:00:00",
                  "dateEnd": "2027-01-31T17:00:00",
                  "typeEvent": "Кораблестроение и морская техника",
                  "statusID": 3,
                  "status": "Опубликовано"
                },
                {
                  "eventID": 2915,
                  "name": "Ранее мероприятие",
                  "description": "Событие на день раньше",
                  "place": "8-701",
                  "dateStart": "2027-01-30T09:00:00",
                  "dateEnd": "2027-01-30T10:00:00",
                  "typeEvent": "Наука",
                  "statusID": 3,
                  "status": "Опубликовано"
                },
                {
                  "eventID": 2914,
                  "name": "Черновик мероприятия",
                  "dateStart": "2027-01-31T15:00:00",
                  "statusID": 1,
                  "status": "Черновик"
                }
              ]
            }
            """;
        var handler = new CapturingResponseHandler(response);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new DstuNewsService(new HttpClient(handler), cache: cache);

        var events = await service.GetUpcomingEventsAsync();

        Assert.Equal(new[] { "Ранее мероприятие", "Профориентационный квест" }, events.Select(item => item.Title));
        var loadedEvent = events[1];
        Assert.Equal("Профориентационный квест", loadedEvent.Title);
        Assert.Equal("Кораблестроение и морская техника", loadedEvent.Category);
        Assert.Equal("Гагарина, 1", loadedEvent.Location);
        Assert.Equal("31 января 2027, 15:00–17:00", loadedEvent.DateText);
        Assert.Equal("Мероприятие в Кванториуме", loadedEvent.Body);
        Assert.Equal("lk-event:2913", loadedEvent.AdminKey);
        Assert.Equal("https://lk.donstu.ru/WebApp/#/EventsCalendar/Common/EventView/2913", loadedEvent.Url);
        Assert.Equal("lk.donstu.ru", handler.RequestUri?.Host);
        Assert.Contains("/api/EventCalendar/EventListForCalendar", handler.RequestUri?.AbsolutePath);
        Assert.Contains("dateFrom=", handler.RequestUri?.Query);
        Assert.Contains("dateTo=", handler.RequestUri?.Query);
    }

    [Fact]
    public async Task Event_admin_overrides_update_and_hide_mapped_events()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var manualKey = Event.ManualExternalIdPrefix + Guid.NewGuid().ToString("N");
        db.Events.Add(new Event
        {
            ExternalId = manualKey,
            Title = "Скрытая ручная лекция",
            Category = "Лекция",
            EventDate = DateTime.UtcNow.AddDays(3),
            Location = "ДГТУ"
        });
        db.EventAdminOverrides.AddRange(
            new EventAdminOverride
            {
                EventKey = "https://news.donstu.ru/events/open-science",
                Title = "Отредактированная конференция",
                Category = "Наука",
                DateText = "15 декабря 2026",
                Location = "ДГТУ, 8 корпус",
                Body = "Обновлённое описание",
                IsTop = true
            },
            new EventAdminOverride
            {
                EventKey = "https://news.donstu.ru/events/removed",
                Title = "Удалённая конференция",
                Category = "Наука",
                DateText = "16 декабря 2026",
                Location = "ДГТУ",
                Body = "",
                IsDeleted = true
            },
            new EventAdminOverride
            {
                EventKey = manualKey,
                Title = "Скрытая ручная лекция",
                Category = "Лекция",
                DateText = "17 декабря 2026",
                Location = "ДГТУ",
                Body = "",
                IsDeleted = true
            });
        await db.SaveChangesAsync();

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new DstuNewsService(
            new HttpClient(new StaticResponseHandler("""
                <html><body>
                  <article><h4><a href="/events/open-science">Открытая научная конференция ДГТУ</a></h4></article>
                  <article><h4><a href="/events/removed">Конференция с удалённой программой ДГТУ</a></h4></article>
                </body></html>
                """)),
            cache: cache,
            dbContextFactory: new TestDbContextFactory(options));

        var events = await service.GetUpcomingEventsAsync();

        var edited = Assert.Single(events);
        Assert.Equal("Отредактированная конференция", edited.Title);
        Assert.Equal("15 декабря 2026", edited.DateText);
        Assert.Equal("ДГТУ, 8 корпус", edited.Location);
        Assert.Equal("Обновлённое описание", edited.Body);
        Assert.True(edited.IsTop);
        Assert.Equal("Отредактированная конференция", edited.Title);
        Assert.Equal("Отредактированная конференция",
            Assert.Single(await service.GetUpcomingEventsAsync(categoryFilter: "Несуществующая")).Title);
    }

    [Fact]
    public void Profile_skills_preserve_legacy_values_and_limit_new_selections()
    {
        var legacySkills = ProfileSkillCatalog.Parse("C#, Python, Figma");
        Assert.Equal(new[] { "C#", "Python", "Figma" }, legacySkills);
        Assert.DoesNotContain("Легко знакомлюсь", ProfileSkillCatalog.Parse("[\"Легко знакомлюсь\",\"Работаю в команде\"]"));
        Assert.Equal(
            new[] { "Создаю оформление (Figma/Photoshop)", "Разбираюсь в социальных сетях и публикациях", "Могу настроить страницу или приложение" },
            ProfileSkillCatalog.Parse("Делаю дизайн (Figma/Photoshop), Разбираюсь в соцсетях и контенте, Могу настроить сайт/приложение"));

        var selectedSkills = new[] { "Готовлю вкусную еду", "Создаю оформление (Figma/Photoshop)" };
        var serialized = ProfileSkillCatalog.Serialize(selectedSkills);
        Assert.Equal(selectedSkills, ProfileSkillCatalog.Parse(serialized));

        var tooManySkills = Enumerable.Range(1, ProfileSkillCatalog.MaxSkills + 1).Select(index => $"Навык {index}");
        Assert.Throws<ArgumentOutOfRangeException>(() => ProfileSkillCatalog.Serialize(tooManySkills));
    }

    [Fact]
    public void Social_links_are_normalized_and_restricted_to_social_hosts()
    {
        Assert.True(SocialLinks.TryNormalizeVk("vk.com/id123", out var vkUrl));
        Assert.Equal("https://vk.com/id123", vkUrl);
        Assert.True(SocialLinks.TryNormalizeTelegram("https://t.me/student", out var telegramUrl));
        Assert.Equal("https://t.me/student", telegramUrl);
        Assert.True(SocialLinks.TryNormalizeVk("  ", out var emptyUrl));
        Assert.Equal(string.Empty, emptyUrl);
        Assert.True(SocialLinks.TryNormalizeTeamChat("vk.me/join/team", out var vkChatUrl));
        Assert.Equal("https://vk.me/join/team", vkChatUrl);
        Assert.True(SocialLinks.TryNormalizeTeamChat("https://t.me/+invite", out var telegramChatUrl));
        Assert.Equal("https://t.me/+invite", telegramChatUrl);
        Assert.False(SocialLinks.TryNormalizeVk("https://vk.com.attacker.example/profile", out _));
        Assert.False(SocialLinks.TryNormalizeTelegram("javascript://t.me/student", out _));
        Assert.False(SocialLinks.TryNormalizeVk("https://t.me/student", out _));
        Assert.False(SocialLinks.TryNormalizeTeamChat("https://t.me.attacker.example/invite", out _));
    }

    [Fact]
    public async Task Chat_membership_is_unique()
    {
        var file = Path.Combine(Path.GetTempPath(), $"dega-{Guid.NewGuid():N}.db");
        try
        {
            await using var db = CreateContext(file);
            await db.Database.MigrateAsync();

            db.Chats.Add(new Chat { Title = "Private", IsGroup = false });
            await db.SaveChangesAsync();

            db.ChatMembers.Add(new ChatMember { ChatId = 1, UserId = "user-1" });
            await db.SaveChangesAsync();

            db.ChatMembers.Add(new ChatMember { ChatId = 1, UserId = "user-1" });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(file)) File.Delete(file);
        }
    }

    [Fact]
    public async Task Ban_appeals_are_persisted_and_only_one_pending_appeal_is_allowed_per_user()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        db.BanAppeals.Add(new BanAppeal
        {
            UserId = "banned-user",
            FullName = "Test Student",
            Message = "Please review my account."
        });
        await db.SaveChangesAsync();

        var savedAppeal = await db.BanAppeals.SingleAsync();
        Assert.Equal("banned-user", savedAppeal.UserId);
        Assert.Equal(BanAppealStatus.Pending, savedAppeal.Status);

        db.BanAppeals.Add(new BanAppeal
        {
            UserId = "banned-user",
            FullName = "Test Student",
            Message = "Duplicate appeal."
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public void Ban_appeal_ticket_proves_user_identity_and_rejects_tampering()
    {
        var tickets = new Dega.Team.WebApp.Services.BanAppealTicketService(
            new EphemeralDataProtectionProvider());
        var ticket = tickets.Create("banned-user");

        Assert.True(tickets.TryGetUserId(ticket, out var userId));
        Assert.Equal("banned-user", userId);
        Assert.False(tickets.TryGetUserId($"{ticket}tampered", out _));
        Assert.False(tickets.TryGetUserId(null, out _));
    }

    [Fact]
    public async Task Notification_is_saved_and_emailed_without_a_browser_subscription()
    {
        var contentRoot = Path.Combine(Path.GetTempPath(), $"dega-notification-{Guid.NewGuid():N}");
        Directory.CreateDirectory(contentRoot);

        try
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(connection)
                .Options;
            await using var db = new ApplicationDbContext(options);
            await db.Database.EnsureCreatedAsync();
            db.Users.Add(new ApplicationUser
            {
                Id = "user-1",
                UserName = "user-1",
                Email = "user@example.com"
            });
            await db.SaveChangesAsync();

            var email = new RecordingEmailNotificationService();
            var keyStore = new VapidKeyStore(
                new TestWebHostEnvironment(contentRoot),
                new ConfigurationBuilder().Build(),
                NullLogger<VapidKeyStore>.Instance);
            var service = new PushNotificationService(
                keyStore,
                db,
                email,
                NullLogger<PushNotificationService>.Instance);

            await service.SendAsync("user-1", "Test notice", "<b>Hello</b>\nWorld", "/events");

            var savedNotification = await db.Notifications.SingleAsync();
            Assert.Equal("Test notice", savedNotification.Title);
            Assert.Equal("<b>Hello</b>\nWorld", savedNotification.Body);
            Assert.False(savedNotification.IsRead);
            var sentEmail = Assert.Single(email.Messages);
            Assert.Equal("user@example.com", sentEmail.To);
            Assert.Equal("Test notice", sentEmail.Subject);
            Assert.Equal("<p>&lt;b&gt;Hello&lt;/b&gt;<br/>World</p>", sentEmail.Body);
        }
        finally
        {
            Directory.Delete(contentRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Movement_leader_approval_creates_a_draft_and_first_publication_requires_review()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var notifications = new RecordingPushNotificationService();
        var service = new MovementWorkflowService(db, notifications);

        Assert.Equal(
            MovementWorkflowResult.Success,
            await service.SubmitLeaderRequestAsync(
                "leader-1",
                new MovementLeaderRequestInput("Дебатный клуб", "Клуб и сообщество", "Председатель клуба")));
        var request = await db.MovementLeaderRequests.SingleAsync();
        Assert.Equal(RequestStatus.Pending, request.Status);

        Assert.Equal(
            MovementWorkflowResult.Success,
            await service.ReviewLeaderRequestAsync(request.Id, "admin-1", approve: true));
        var movement = await db.Movements.Include(item => item.Leaders).SingleAsync();
        Assert.Equal(MovementPublicationStatus.Draft, movement.PublicationStatus);
        Assert.Equal("leader-1", Assert.Single(movement.Leaders).UserId);

        var incompleteInput = new MovementEditorInput(
            movement.Name, movement.Type, "", "", "", "", "", "", "", true);
        Assert.Equal(
            MovementWorkflowResult.InvalidInput,
            await service.SaveMovementAsync(movement.Id, "leader-1", incompleteInput, submitForReview: true));
        Assert.Equal("", (await db.Movements.SingleAsync()).Summary);

        var completeInput = new MovementEditorInput(
            movement.Name,
            movement.Type,
            "Встречаемся и учимся спорить.",
            "Открытые дебаты и тренировки для студентов.",
            "",
            "vk.com/debate-club",
            "",
            "",
            "Главный корпус",
            true);
        Assert.Equal(
            MovementWorkflowResult.Success,
            await service.SaveMovementAsync(movement.Id, "leader-1", completeInput, submitForReview: true));
        Assert.Equal(MovementPublicationStatus.PendingReview, (await db.Movements.SingleAsync()).PublicationStatus);
        Assert.Equal(0, await db.Movements.CountAsync(item => item.PublicationStatus == MovementPublicationStatus.Published));

        Assert.Equal(
            MovementWorkflowResult.Success,
            await service.ReviewPublicationAsync(movement.Id, "admin-1", approve: true));
        Assert.Equal(MovementPublicationStatus.Published, (await db.Movements.SingleAsync()).PublicationStatus);
        Assert.Equal(
            MovementWorkflowResult.InvalidInput,
            await service.SaveMovementAsync(
                movement.Id,
                "leader-1",
                completeInput with { VkUrl = "" },
                submitForReview: false));
        Assert.Equal("https://vk.com/debate-club", (await db.Movements.SingleAsync()).VkUrl);
        Assert.Contains(notifications.Sent, notice => notice.UserId == "leader-1" && notice.Title == "Карточка организации опубликована");
    }

    [Fact]
    public async Task Movement_join_requests_are_unique_while_pending_and_only_organization_leaders_can_review()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var movement = new Movement
        {
            Name = "Сборная ДГТУ",
            Type = "Сборная",
            Summary = "Команда университета.",
            Description = "Представляем университет на соревнованиях.",
            WebsiteUrl = "https://example.com",
            PublicationStatus = MovementPublicationStatus.Published,
            Leaders = { new MovementLeader { UserId = "leader-1" } }
        };
        db.Movements.Add(movement);
        await db.SaveChangesAsync();

        var notifications = new RecordingPushNotificationService();
        var service = new MovementWorkflowService(db, notifications);
        Assert.Equal(
            MovementWorkflowResult.Success,
            await service.SubmitJoinRequestAsync(movement.Id, "applicant-1", "Хочу попробовать."));
        Assert.Equal(
            MovementWorkflowResult.DuplicatePendingRequest,
            await service.SubmitJoinRequestAsync(movement.Id, "applicant-1", "Повторная заявка."));
        var request = await db.MovementJoinRequests.SingleAsync();

        Assert.Equal(
            MovementWorkflowResult.NotAuthorized,
            await service.ReviewJoinRequestAsync(request.Id, "another-user", approve: true));
        Assert.Equal(RequestStatus.Pending, (await db.MovementJoinRequests.SingleAsync()).Status);
        Assert.Equal(
            MovementWorkflowResult.Success,
            await service.ReviewJoinRequestAsync(request.Id, "leader-1", approve: true));
        Assert.Equal(RequestStatus.Accepted, (await db.MovementJoinRequests.SingleAsync()).Status);
        Assert.Contains(notifications.Sent, notice => notice.UserId == "applicant-1" && notice.Title == "Заявка принята");
    }

    private static ApplicationDbContext CreateContext(string file)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite($"Data Source={file}")
            .Options;
        return new ApplicationDbContext(options);
    }

    private sealed class RecordingEmailNotificationService : IEmailNotificationService
    {
        public List<(string To, string Subject, string Body)> Messages { get; } = [];

        public Task SendNotificationEmailAsync(string toEmail, string subject, string body)
        {
            Messages.Add((toEmail, subject, body));
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingPushNotificationService : IPushNotificationService
    {
        public List<(string UserId, string Title, string Body, string? Link)> Sent { get; } = [];

        public Task SendAsync(string userId, string title, string body, string? link = null)
        {
            Sent.Add((userId, title, body, link));
            return Task.CompletedTask;
        }
    }

    private sealed class StaticResponseHandler(string html) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(html)
            });
    }

    private sealed class CapturingResponseHandler(
        string responseBody,
        System.Net.HttpStatusCode statusCode = System.Net.HttpStatusCode.OK) : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }
        public string RequestBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            RequestBody = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(statusCode) { Content = new StringContent(responseBody) };
        }
    }

    private sealed class TestDbContextFactory(DbContextOptions<ApplicationDbContext> options)
        : IDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext() => new(options);

        public Task<ApplicationDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());
    }

    private sealed class TestWebHostEnvironment(string contentRootPath) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Dega.Team.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = contentRootPath;
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = contentRootPath;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
