using System.Text.Json;
using Dega.Team.WebApp.Components;
using Dega.Team.WebApp.Data;
using Dega.Team.WebApp.Data.Entities;
using Dega.Team.WebApp.Integrations.University;
using Dega.Team.WebApp.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

var vkIdAppId = builder.Configuration["Authentication:VKID:AppId"];
var vkIdConfigured = int.TryParse(vkIdAppId, out _);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
        | ForwardedHeaders.XForwardedProto
        | ForwardedHeaders.XForwardedHost;
    // Render terminates TLS at its ingress proxy. Trust the single forwarded
    // hop so HTTPS scheme/host are correct for redirects and external auth URLs.
    // Render's ingress supplies the authoritative X-Forwarded-* headers.
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddCascadingAuthenticationState();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=Data/dega_dstu.db";
builder.Services.AddDbContextFactory<ApplicationDbContext>(options => options.UseSqlite(connectionString));
var dataProtectionKeysDirectory = builder.Configuration["DataProtection:KeysDirectory"];
if (string.IsNullOrWhiteSpace(dataProtectionKeysDirectory))
    dataProtectionKeysDirectory = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "data-protection-keys");
Directory.CreateDirectory(dataProtectionKeysDirectory);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysDirectory));
builder.Services.AddSingleton<BanAppealTicketService>();
builder.Services.AddSingleton<EventMediaStorage>();
builder.Services.AddScoped<StudentVerificationService>();
builder.Services.AddScoped<MovementWorkflowService>();

builder.Services.Configure<SecurityStampValidatorOptions>(options =>
{
    // Refresh role claims on the next authenticated request after an administrator changes roles.
    options.ValidationInterval = TimeSpan.Zero;
});

builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false;
        options.User.RequireUniqueEmail = true;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = IdentityConstants.ApplicationScheme;
}).AddIdentityCookies();
builder.Services.AddAntiforgery(options => options.HeaderName = "X-CSRF-TOKEN");

// A ban invalidates an already-issued login cookie on its next request.
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Events.OnValidatePrincipal = async context =>
    {
        var userManager = context.HttpContext.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
        var user = context.Principal is null ? null : await userManager.GetUserAsync(context.Principal);
        if (user?.IsBanned == true)
        {
            var tickets = context.HttpContext.RequestServices.GetRequiredService<BanAppealTicketService>();
            var ticket = tickets.Create(user.Id);
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            context.HttpContext.Response.Redirect($"/blocked?ticket={Uri.EscapeDataString(ticket)}");
            return;
        }

        // Preserve Identity's role/security-stamp refresh in addition to the custom ban check.
        await SecurityStampValidator.ValidatePrincipalAsync(context);
    };
});

builder.Services.AddAuthorization();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<VkIdUserInfoClient>(client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient("university-feed", client => client.Timeout = TimeSpan.FromSeconds(40));
builder.Services.AddSingleton<IDstuNewsService>(sp => new DstuNewsService(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient("university-feed"),
    sp.GetRequiredService<IWebHostEnvironment>(),
    sp.GetRequiredService<ILogger<DstuNewsService>>(),
    sp.GetRequiredService<IMemoryCache>(),
    sp.GetRequiredService<IDbContextFactory<ApplicationDbContext>>()));
builder.Services.AddHostedService<DstuFeedRefreshService>();
builder.Services.AddHostedService<EventReminderService>();
builder.Services.AddScoped<IEmailNotificationService, EmailNotificationService>();
builder.Services.AddSingleton<VapidKeyStore>();
builder.Services.AddScoped<IPushNotificationService, PushNotificationService>();

var app = builder.Build();
Directory.CreateDirectory(Path.Combine(app.Environment.ContentRootPath, "Data"));

app.UseForwardedHeaders();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await DatabaseBootstrapper.InitializeAsync(db, app.Environment);

    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    if (!await roleManager.RoleExistsAsync("Admin"))
        await roleManager.CreateAsync(new IdentityRole("Admin"));
    if (!await roleManager.RoleExistsAsync("Moderator"))
        await roleManager.CreateAsync(new IdentityRole("Moderator"));

    var configuredAdminEmail = app.Configuration["Admin:Email"];
    if (!string.IsNullOrWhiteSpace(configuredAdminEmail))
    {
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var configuredAdmin = await userManager.FindByEmailAsync(configuredAdminEmail);
        if (configuredAdmin is not null && !(await userManager.GetRolesAsync(configuredAdmin)).Contains("Admin"))
            await userManager.AddToRoleAsync(configuredAdmin, "Admin");
    }

    // No application-data reset is run at startup; existing users and event data are preserved.
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

// Uploaded event media lives in App_Data (a persistent writable volume in Docker),
// while keeping stable public URLs compatible with existing VideoUrl/ImageUrl values.
var eventMediaStorage = app.Services.GetRequiredService<EventMediaStorage>();
var eventMediaContentTypes = new FileExtensionContentTypeProvider();
eventMediaContentTypes.Mappings[".mp4"] = "video/mp4";
eventMediaContentTypes.Mappings[".webm"] = "video/webm";
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(eventMediaStorage.ImagesDirectory),
    RequestPath = EventMediaStorage.ImageRequestPath
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(eventMediaStorage.VideosDirectory),
    RequestPath = EventMediaStorage.VideoRequestPath,
    ContentTypeProvider = eventMediaContentTypes
});
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapGet("/auth/vk-login-token", (HttpContext httpContext, IAntiforgery antiforgery) =>
{
    var tokens = antiforgery.GetAndStoreTokens(httpContext);
    httpContext.Response.Headers.CacheControl = "no-store";
    return Results.Ok(new { requestToken = tokens.RequestToken });
}).AllowAnonymous();

app.MapGet("/auth/demo", async (HttpContext httpContext) =>
{
    if (httpContext.User.Identity?.IsAuthenticated == true && !DemoMode.IsDemo(httpContext.User))
        return Results.Redirect("/");

    await httpContext.SignInAsync(
        IdentityConstants.ApplicationScheme,
        DemoMode.CreatePrincipal(),
        new AuthenticationProperties { IsPersistent = false });
    return Results.Redirect("/");
}).AllowAnonymous();

app.MapPost("/auth/vk-login", async (
    HttpContext httpContext,
    IAntiforgery antiforgery,
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> userManager,
    ApplicationDbContext db,
    IConfiguration configuration,
    BanAppealTicketService appealTickets,
    VkIdUserInfoClient vkIdUserInfoClient,
    VkIdLoginRequest request,
    ILogger<Program> logger) =>
{
    if (!await antiforgery.IsRequestValidAsync(httpContext))
        return Results.BadRequest(new { error = "csrf_failed" });
    if (!vkIdConfigured)
        return Results.BadRequest(new { error = "vkid_not_configured" });
    if (string.IsNullOrWhiteSpace(request.AccessToken) || request.AccessToken.Length > 8192)
        return Results.BadRequest(new { error = "vk_auth_failed" });

    VkIdUserProfile vkUser;
    try
    {
        vkUser = await vkIdUserInfoClient.GetUserInfoAsync(request.AccessToken, httpContext.RequestAborted);
    }
    catch (HttpRequestException exception)
    {
        logger.LogWarning(exception, "VK ID user info request failed.");
        return Results.BadRequest(new { error = "vk_auth_failed" });
    }
    catch (JsonException exception)
    {
        logger.LogWarning(exception, "VK ID returned an invalid user info response.");
        return Results.BadRequest(new { error = "vk_auth_failed" });
    }
    catch (OperationCanceledException exception) when (!httpContext.RequestAborted.IsCancellationRequested)
    {
        logger.LogWarning(exception, "VK ID user info request timed out.");
        return Results.Json(new { error = "vk_auth_failed" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    if (string.IsNullOrWhiteSpace(vkUser.Email))
        return Results.BadRequest(new { error = "no_email" });

    var email = vkUser.Email.Trim();
    var user = await userManager.FindByLoginAsync("VKID", vkUser.UserId)
        ?? await userManager.FindByEmailAsync(email);
    if (user is null)
    {
        user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true
        };
        var createResult = await userManager.CreateAsync(user);
        if (!createResult.Succeeded)
        {
            logger.LogError("Could not create VK ID user {Email}: {Errors}", email,
                string.Join("; ", createResult.Errors.Select(error => error.Description)));
            return Results.BadRequest(new { error = "user_create_failed" });
        }
    }

    if (await userManager.FindByLoginAsync("VKID", vkUser.UserId) is null)
    {
        var loginResult = await userManager.AddLoginAsync(user, new UserLoginInfo("VKID", vkUser.UserId, "VK ID"));
        if (!loginResult.Succeeded)
        {
            logger.LogError("Could not link VK ID {VkUserId} to local user {UserId}: {Errors}", vkUser.UserId, user.Id,
                string.Join("; ", loginResult.Errors.Select(error => error.Description)));
            return Results.BadRequest(new { error = "vk_auth_failed" });
        }
    }

    var profile = await db.UserProfiles.SingleOrDefaultAsync(item => item.UserId == user.Id);
    if (profile is null)
    {
        profile = new UserProfile
        {
            UserId = user.Id,
            FullName = vkUser.FullName,
            AvatarUrl = vkUser.AvatarUrl ?? "/images/avatars/default.svg",
            University = "ДГТУ",
            Faculty = "",
            Course = 1,
            IsVerifiedStudent = false,
            SkillsJson = "[]",
            Bio = ""
        };
        db.UserProfiles.Add(profile);
    }

    if (string.IsNullOrWhiteSpace(profile.VkUrl))
        profile.VkUrl = vkUser.ProfileUrl;
    await db.SaveChangesAsync();

    if (user.IsBanned)
    {
        var ticket = appealTickets.Create(user.Id);
        return Results.Ok(new { redirectUrl = $"/blocked?ticket={Uri.EscapeDataString(ticket)}" });
    }

    var adminEmail = configuration["Admin:Email"];
    if (!string.IsNullOrWhiteSpace(adminEmail)
        && string.Equals(user.Email, adminEmail, StringComparison.OrdinalIgnoreCase)
        && !await userManager.IsInRoleAsync(user, "Admin"))
    {
        var roleResult = await userManager.AddToRoleAsync(user, "Admin");
        if (!roleResult.Succeeded)
        {
            logger.LogError("Could not assign the Admin role to user {UserId}: {Errors}", user.Id,
                string.Join("; ", roleResult.Errors.Select(error => error.Description)));
            return Results.Problem(statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    await signInManager.SignInAsync(user, isPersistent: true);
    var isAdmin = await userManager.IsInRoleAsync(user, "Admin");
    var isVerifiedStudent = await db.UserProfiles
        .AnyAsync(item => item.UserId == user.Id && item.IsVerifiedStudent);
    var redirectUrl = isAdmin ? "/ggdt" : isVerifiedStudent ? "/profile" : "/student-verification";
    return Results.Ok(new { redirectUrl });
}).AllowAnonymous();

app.MapPost("/auth/logout", async (SignInManager<ApplicationUser> signInManager) =>
{
    await signInManager.SignOutAsync();
    return Results.Redirect("/");
}).AllowAnonymous();

app.MapGet("/api/img", async (string? url, IHttpClientFactory clients, CancellationToken cancellationToken) =>
{
    if (!Uri.TryCreate(url, UriKind.Absolute, out var imageUri) || imageUri.Scheme != Uri.UriSchemeHttps)
        return Results.BadRequest();
    var host = imageUri.Host.ToLowerInvariant();
    if (!(host == "donstu.ru" || host.EndsWith(".donstu.ru")))
        return Results.BadRequest("Недопустимый источник изображения.");
    try
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, imageUri);
        request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (compatible; DEGA.TEAM/1.0)");
        request.Headers.Referrer = new Uri("https://news.donstu.ru/");
        using var response = await clients.CreateClient("university-feed").SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode) return Results.StatusCode((int)response.StatusCode);
        var mediaType = response.Content.Headers.ContentType?.MediaType ?? "image/jpeg";
        if (!mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) return Results.BadRequest();
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return Results.File(bytes, mediaType, enableRangeProcessing: false);
    }
    catch (HttpRequestException) { return Results.StatusCode(StatusCodes.Status502BadGateway); }
}).AllowAnonymous();

app.MapGet("/api/push/public-key", (VapidKeyStore keyStore) =>
{
    var keys = keyStore.Get();
    return Results.Ok(new { configured = true, publicKey = keys.PublicKey, message = (string?)null });
}).AllowAnonymous();

app.MapPost("/api/push/subscriptions", async (
    HttpContext httpContext,
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    PushSubscriptionRequest request) =>
{
    var user = await userManager.GetUserAsync(httpContext.User);
    if (user is null) return Results.Unauthorized();
    if (string.IsNullOrWhiteSpace(request.Endpoint) || string.IsNullOrWhiteSpace(request.P256dh) || string.IsNullOrWhiteSpace(request.Auth))
        return Results.BadRequest("Invalid push subscription.");

    var subscription = await db.PushSubscriptions.FirstOrDefaultAsync(x => x.UserId == user.Id && x.Endpoint == request.Endpoint);
    if (subscription is null)
        db.PushSubscriptions.Add(new PushSubscription { UserId = user.Id, Endpoint = request.Endpoint, P256dh = request.P256dh, Auth = request.Auth });
    else
    {
        subscription.P256dh = request.P256dh;
        subscription.Auth = request.Auth;
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { publicKey = httpContext.RequestServices.GetRequiredService<IConfiguration>()["Push:PublicKey"] });
}).RequireAuthorization();

app.MapPost("/api/push/unsubscribe", async (
    HttpContext httpContext,
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    PushUnsubscribeRequest request) =>
{
    var user = await userManager.GetUserAsync(httpContext.User);
    if (user is null) return Results.Unauthorized();
    if (string.IsNullOrWhiteSpace(request.Endpoint)) return Results.BadRequest();
    var subscriptions = await db.PushSubscriptions.Where(x => x.UserId == user.Id && x.Endpoint == request.Endpoint).ToListAsync();
    db.PushSubscriptions.RemoveRange(subscriptions);
    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

app.MapGet("/admin/complaints/{complaintId:int}/evidence/{evidenceId:int}", async (
    int complaintId,
    int evidenceId,
    ApplicationDbContext db,
    HttpContext context) =>
{
    var evidence = await db.UserComplaintEvidence
        .AsNoTracking()
        .Where(item => item.Id == evidenceId && item.ComplaintId == complaintId)
        .Select(item => new { item.Data, item.ContentType })
        .FirstOrDefaultAsync();
    if (evidence is null) return Results.NotFound();

    context.Response.Headers.XContentTypeOptions = "nosniff";
    return Results.File(evidence.Data, evidence.ContentType, enableRangeProcessing: true);
}).RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" });

app.MapGet("/admin/student-verifications/{requestId:int}/image", async (
    int requestId,
    ApplicationDbContext db,
    HttpContext context) =>
{
    var image = await db.StudentVerificationRequests
        .AsNoTracking()
        .Where(request => request.Id == requestId)
        .Select(request => new { request.ImageData, request.ImageContentType })
        .FirstOrDefaultAsync();
    if (image is null) return Results.NotFound();

    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.CacheControl = "private, no-store";
    return Results.File(image.ImageData, image.ImageContentType, enableRangeProcessing: false);
}).RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" });

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AllowAnonymous();
app.Run();

public sealed record PushUnsubscribeRequest(string Endpoint);
