using System.Text.RegularExpressions;

namespace Dega.Team.WebApp.Integrations.University;

public static class VapidKeyValidation
{
    public static bool IsValidPublicKey(string? value) => TryDecode(value, out var bytes) &&
        bytes.Length == 65 && bytes[0] == 4;

    public static bool IsValidPrivateKey(string? value) => TryDecode(value, out var bytes) &&
        bytes.Length == 32;

    private static bool TryDecode(string? value, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrWhiteSpace(value)) return false;
        var normalized = Regex.Replace(value.Trim().Trim('\"', '\''), @"\s+", "")
            .Replace("-", "+").Replace("_", "/");
        normalized = normalized.TrimEnd('=');
        if (normalized.Length == 0 || normalized.Length % 4 == 1 ||
            !Regex.IsMatch(normalized, @"^[A-Za-z0-9+/]+$")) return false;
        try
        {
            bytes = Convert.FromBase64String(normalized + new string('=', (4 - normalized.Length % 4) % 4));
            return true;
        }
        catch (FormatException) { return false; }
    }
}
