using System.Security.Claims;
using Microsoft.AspNetCore.Identity;

namespace Dega.Team.WebApp.Services;

public static class DemoMode
{
    public const string ClaimType = "dega:demo";
    public const string SessionIdClaimType = "dega:demo-session-id";

    public static bool IsDemo(ClaimsPrincipal user) =>
        user.HasClaim(ClaimType, "true");

    public static string? GetSessionId(ClaimsPrincipal user) =>
        user.FindFirstValue(SessionIdClaimType);

    public static ClaimsPrincipal CreatePrincipal()
    {
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, "demo-read-only"),
            new Claim(ClaimTypes.Name, "Демо-пользователь"),
            new Claim(ClaimTypes.Email, "demo@dega.team"),
            new Claim(ClaimTypes.Role, "Demo"),
            new Claim(ClaimType, "true"),
            new Claim(SessionIdClaimType, Guid.NewGuid().ToString("N"))
        ],
        IdentityConstants.ApplicationScheme);

        return new ClaimsPrincipal(identity);
    }
}
