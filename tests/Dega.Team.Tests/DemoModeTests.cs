using System.Security.Claims;
using Dega.Team.WebApp.Services;

namespace Dega.Team.Tests;

public sealed class DemoModeTests
{
    [Fact]
    public void Demo_principal_is_authenticated_but_is_not_an_admin_or_real_user()
    {
        var principal = DemoMode.CreatePrincipal();

        Assert.True(principal.Identity?.IsAuthenticated);
        Assert.True(DemoMode.IsDemo(principal));
        Assert.True(principal.IsInRole("Demo"));
        Assert.False(principal.IsInRole("Admin"));
        Assert.Equal("demo-read-only", principal.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.True(Guid.TryParseExact(DemoMode.GetSessionId(principal), "N", out _));
        Assert.NotEqual(
            DemoMode.GetSessionId(principal),
            DemoMode.GetSessionId(DemoMode.CreatePrincipal()));
    }
}
