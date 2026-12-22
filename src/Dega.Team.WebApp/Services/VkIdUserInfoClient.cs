using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dega.Team.WebApp.Services;

public sealed record VkIdLoginRequest(string AccessToken);

public sealed record VkIdUserProfile(string UserId, string? Email, string FullName, string? AvatarUrl)
{
    public string ProfileUrl => $"https://vk.com/id{Uri.EscapeDataString(UserId)}";
}

public sealed class VkIdUserInfoClient(HttpClient httpClient, IConfiguration configuration)
{
    public async Task<VkIdUserProfile> GetUserInfoAsync(string accessToken, CancellationToken cancellationToken)
    {
        var appId = configuration["Authentication:VKID:AppId"];
        if (!int.TryParse(appId, out _))
            throw new InvalidOperationException("VK ID app ID is not configured.");

        var requestUri = $"https://id.vk.ru/oauth2/user_info?client_id={Uri.EscapeDataString(appId)}";
        using var request = new HttpRequestMessage(HttpMethod.Post, requestUri)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["access_token"] = accessToken
            })
        };
        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"VK ID user info request failed with status {(int)response.StatusCode}.",
                null, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<VkIdUserInfoResponse>(cancellationToken);
        var user = result?.User ?? throw new JsonException("VK ID response did not contain a user.");
        var userId = user.UserId.ValueKind switch
        {
            JsonValueKind.String => user.UserId.GetString(),
            JsonValueKind.Number => user.UserId.GetRawText(),
            _ => null
        };
        if (string.IsNullOrWhiteSpace(userId))
            throw new JsonException("VK ID response did not contain a user ID.");

        var fullName = string.Join(' ', new[] { user.FirstName, user.LastName }
            .Where(name => !string.IsNullOrWhiteSpace(name)));
        return new VkIdUserProfile(
            userId,
            user.Email,
            string.IsNullOrWhiteSpace(fullName) ? "Студент ДГТУ" : fullName,
            user.AvatarUrl);
    }

    private sealed record VkIdUserInfoResponse([property: JsonPropertyName("user")] VkIdUserInfo? User);

    private sealed class VkIdUserInfo
    {
        [JsonPropertyName("user_id")]
        public JsonElement UserId { get; init; }

        [JsonPropertyName("email")]
        public string? Email { get; init; }

        [JsonPropertyName("first_name")]
        public string? FirstName { get; init; }

        [JsonPropertyName("last_name")]
        public string? LastName { get; init; }

        [JsonPropertyName("avatar")]
        public string? AvatarUrl { get; init; }
    }
}
