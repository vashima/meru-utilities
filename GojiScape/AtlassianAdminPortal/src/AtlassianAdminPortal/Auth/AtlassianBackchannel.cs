using System.Net.Http.Headers;
using System.Text.Json;

namespace AtlassianAdminPortal.Auth;

/// <summary>
/// Small helpers for server-to-Atlassian calls made during sign-in and
/// silent token refresh (identity, accessible resources, group membership).
/// </summary>
public static class AtlassianBackchannel
{
    public const string TokenEndpoint = "https://auth.atlassian.com/oauth/token";
    public const string AuthorizationEndpoint = "https://auth.atlassian.com/authorize";
    public const string MeEndpoint = "https://api.atlassian.com/me";
    public const string AccessibleResourcesEndpoint = "https://api.atlassian.com/oauth/token/accessible-resources";

    public static async Task<JsonDocument> GetJsonAsync(
        HttpClient client, string url, string accessToken, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await client.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Atlassian call failed: GET {url} -> {(int)response.StatusCode} {response.ReasonPhrase}. Body: {Truncate(body, 500)}");
        }
        return JsonDocument.Parse(body);
    }

    /// <summary>
    /// Resolves the cloudId of the configured site from the token's accessible resources.
    /// Returns null when the user has no access to that site.
    /// </summary>
    public static async Task<(string CloudId, string Name, string Url)?> FindSiteAsync(
        HttpClient client, string configuredSiteUrl, string accessToken, CancellationToken ct)
    {
        using var doc = await GetJsonAsync(client, AccessibleResourcesEndpoint, accessToken, ct);
        var wanted = NormalizeUrl(configuredSiteUrl);

        foreach (var resource in doc.RootElement.EnumerateArray())
        {
            var url = resource.TryGetProperty("url", out var u) ? u.GetString() : null;
            var id = resource.TryGetProperty("id", out var i) ? i.GetString() : null;
            var name = resource.TryGetProperty("name", out var n) ? n.GetString() : null;
            if (url is null || id is null) continue;

            if (string.Equals(NormalizeUrl(url), wanted, StringComparison.OrdinalIgnoreCase))
            {
                return (id, name ?? url, url);
            }
        }
        return null;
    }

    /// <summary>Reads the signed-in user's own Jira group names (myself?expand=groups).</summary>
    public static async Task<List<string>> FetchGroupsAsync(
        HttpClient client, string cloudId, string accessToken, CancellationToken ct)
    {
        var url = $"https://api.atlassian.com/ex/jira/{cloudId}/rest/api/3/myself?expand=groups";
        using var doc = await GetJsonAsync(client, url, accessToken, ct);

        var groups = new List<string>();
        if (doc.RootElement.TryGetProperty("groups", out var groupsEl) &&
            groupsEl.TryGetProperty("items", out var items) &&
            items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
            {
                if (item.TryGetProperty("name", out var nameEl))
                {
                    var name = nameEl.GetString();
                    if (!string.IsNullOrWhiteSpace(name)) groups.Add(name);
                }
            }
        }
        return groups;
    }

    public static string NormalizeUrl(string url) => (url ?? "").Trim().TrimEnd('/');

    public static string Truncate(string value, int max) =>
        value.Length <= max ? value : value.Substring(0, max) + "...";
}
