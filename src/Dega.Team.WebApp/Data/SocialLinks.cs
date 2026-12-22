namespace Dega.Team.WebApp.Data;

public static class SocialLinks
{
    private static readonly HashSet<string> VkHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "vk.com",
        "www.vk.com",
        "m.vk.com",
        "vk.ru",
        "www.vk.ru"
    };

    private static readonly HashSet<string> TelegramHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "t.me",
        "telegram.me",
        "www.telegram.me"
    };

    private static readonly HashSet<string> TeamChatHosts = new(VkHosts
        .Concat(TelegramHosts)
        .Append("vk.me"), StringComparer.OrdinalIgnoreCase);

    public static bool TryNormalizeVk(string? value, out string normalizedUrl) =>
        TryNormalize(value, VkHosts, out normalizedUrl);

    public static bool TryNormalizeTelegram(string? value, out string normalizedUrl) =>
        TryNormalize(value, TelegramHosts, out normalizedUrl);

    public static bool TryNormalizeTeamChat(string? value, out string normalizedUrl) =>
        TryNormalize(value, TeamChatHosts, out normalizedUrl);

    public static bool IsTelegramLink(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && TelegramHosts.Contains(uri.IdnHost);

    private static bool TryNormalize(string? value, HashSet<string> allowedHosts, out string normalizedUrl)
    {
        normalizedUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(value)) return true;

        var candidate = value.Trim();
        if (!candidate.Contains("://", StringComparison.Ordinal))
            candidate = $"https://{candidate}";

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !uri.IsDefaultPort ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !allowedHosts.Contains(uri.IdnHost) ||
            uri.AbsolutePath == "/")
        {
            return false;
        }

        normalizedUrl = uri.GetLeftPart(UriPartial.Path) + uri.Query + uri.Fragment;
        return true;
    }
}
