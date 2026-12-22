using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Dega.Team.WebApp.Services;

public sealed class BanAppealTicketService
{
    private readonly ITimeLimitedDataProtector _protector;

    public BanAppealTicketService(IDataProtectionProvider dataProtectionProvider)
    {
        _protector = dataProtectionProvider
            .CreateProtector("Dega.Team.BanAppeal.v1")
            .ToTimeLimitedDataProtector();
    }

    public string Create(string userId) =>
        _protector.Protect(userId, TimeSpan.FromMinutes(30));

    public bool TryGetUserId(string? ticket, out string userId)
    {
        userId = string.Empty;
        if (string.IsNullOrWhiteSpace(ticket))
            return false;

        try
        {
            userId = _protector.Unprotect(ticket, out _);
            return !string.IsNullOrWhiteSpace(userId);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
