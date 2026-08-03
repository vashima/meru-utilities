using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using AtlassianAdminPortal.Auth;
using AtlassianAdminPortal.Options;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace AtlassianAdminPortal.Services;

/// <summary>
/// Atlassian Cloud Admin API calls made with the ORG API KEY (server-side secret).
/// Powers the admin tabs: token/key inventory and org users + admin levels.
/// Base: https://api.atlassian.com - API Access API (v1) and Organizations API (v2;
/// the v1 user/group APIs were sunset June 30, 2026).
/// </summary>
public class OrgAdminClient : IOrgAdminClient
{
    private const string ApiBase = "https://api.atlassian.com";
    private const int PageCap = 10; // safety cap when accumulating pages

    private readonly HttpClient _http;
    private readonly AtlassianOptions _options;
    private readonly IMemoryCache _cache;
    private readonly ILogger<OrgAdminClient> _logger;

    public OrgAdminClient(
        HttpClient http,
        IOptions<AtlassianOptions> options,
        IMemoryCache cache,
        ILogger<OrgAdminClient> logger)
    {
        _http = http;
        _options = options.Value;
        _cache = cache;
        _logger = logger;
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_options.OrgApiKey) &&
        !string.IsNullOrWhiteSpace(_options.OrgId);

    // ---------------------------------------------------------------- plumbing

    private async Task<JsonDocument> GetJsonAsync(string url, CancellationToken ct)
    {
        var (status, body) = await GetRawAsync(url, ct);
        if (status is < 200 or >= 300)
        {
            throw new HttpRequestException(
                $"Admin API call failed: GET {url} -> {status}. {AtlassianBackchannel.Truncate(body, 400)}");
        }
        return JsonDocument.Parse(body);
    }

    /// <summary>Raw call used by Diagnostics; never throws on non-2xx.</summary>
    public async Task<(int Status, string Body)> GetRawAsync(string url, CancellationToken ct)
    {
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            url = ApiBase + url;
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.OrgApiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await _http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        return ((int)response.StatusCode, body);
    }

    /// <summary>Builds the URL for the page after <paramref name="currentUrl"/>.</summary>
    private static string? NextPageUrl(string currentUrl, string? next)
    {
        if (string.IsNullOrWhiteSpace(next)) return null;
        if (next.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return next;

        // "next" is a bare cursor token.
        var baseUrl = currentUrl.Contains("cursor=")
            ? currentUrl[..currentUrl.IndexOf("cursor=", StringComparison.Ordinal)].TrimEnd('&', '?')
            : currentUrl;
        var separator = baseUrl.Contains('?') ? "&" : "?";
        return baseUrl + separator + "cursor=" + Uri.EscapeDataString(next);
    }

    private async Task<PagedResult<JsonElement>> AccumulateAsync(
        string firstUrl, int maxPages, CancellationToken ct)
    {
        var result = new PagedResult<JsonElement>();
        var url = firstUrl;

        for (var page = 0; page < maxPages && url is not null; page++)
        {
            using var doc = await GetJsonAsync(url, ct);
            foreach (var item in JsonHelpers.GetItems(doc.RootElement))
            {
                result.Items.Add(item.Clone()); // Clone: survives document disposal
            }
            var next = JsonHelpers.GetNextLink(doc.RootElement);
            var nextUrl = NextPageUrl(url, next);
            if (nextUrl == url) break; // defensive: avoid loops
            url = nextUrl;
        }

        result.Truncated = url is not null;
        return result;
    }

    // ---------------------------------------------------------- tokens & keys

    public async Task<PagedResult<ApiTokenRow>> GetUserApiTokensAsync(CancellationToken ct)
    {
        var raw = await AccumulateAsync(
            $"/admin/api-access/v1/orgs/{_options.OrgId}/api-tokens", PageCap, ct);

        var result = new PagedResult<ApiTokenRow> { Truncated = raw.Truncated };
        foreach (var item in raw.Items)
        {
            var user = JsonHelpers.GetObject(item, "user", "account", "owner");
            result.Items.Add(new ApiTokenRow
            {
                Id = JsonHelpers.GetString(item, "id", "tokenId") ?? "",
                Label = JsonHelpers.GetString(item, "label", "name") ?? "(unlabeled)",
                UserName = user is null ? "" : JsonHelpers.GetString(user.Value, "name", "displayName") ?? "",
                UserEmail = user is null
                    ? JsonHelpers.GetString(item, "email") ?? ""
                    : JsonHelpers.GetString(user.Value, "email", "emailAddress") ?? "",
                CreatedAt = JsonHelpers.GetDate(item, "createdAt", "created", "createdDate"),
                ExpiresAt = JsonHelpers.GetDate(item, "expiresAt", "expiry", "expiryDate", "expires"),
                LastActiveAt = JsonHelpers.GetDate(item, "lastActiveAt", "lastActive", "lastAccessedAt", "lastUsed"),
                RawStatus = JsonHelpers.GetString(item, "status")
            });
        }
        return result;
    }

    public async Task<PagedResult<ApiKeyRow>> GetAdminApiKeysAsync(CancellationToken ct)
    {
        var raw = await AccumulateAsync(
            $"/admin/api-access/v1/orgs/{_options.OrgId}/api-keys", PageCap, ct);

        var result = new PagedResult<ApiKeyRow> { Truncated = raw.Truncated };
        foreach (var item in raw.Items)
        {
            var createdBy = JsonHelpers.GetObject(item, "createdBy", "creator", "owner");
            var row = new ApiKeyRow
            {
                Id = JsonHelpers.GetString(item, "id", "keyId") ?? "",
                Label = JsonHelpers.GetString(item, "label", "name") ?? "(unlabeled)",
                CreatedBy = createdBy is null
                    ? JsonHelpers.GetString(item, "createdBy") ?? ""
                    : JsonHelpers.GetString(createdBy.Value, "name", "displayName", "email") ?? "",
                CreatedAt = JsonHelpers.GetDate(item, "createdAt", "created", "createdDate"),
                ExpiresAt = JsonHelpers.GetDate(item, "expiresAt", "expiry", "expiryDate", "expires"),
                LastActiveAt = JsonHelpers.GetDate(item, "lastActiveAt", "lastActive", "lastAccessedAt", "lastUsed"),
                RawStatus = JsonHelpers.GetString(item, "status")
            };
            if (item.ValueKind == JsonValueKind.Object &&
                item.TryGetProperty("scopes", out var scopes) &&
                scopes.ValueKind == JsonValueKind.Array)
            {
                foreach (var scope in scopes.EnumerateArray())
                {
                    if (scope.ValueKind == JsonValueKind.String && scope.GetString() is { Length: > 0 } s)
                        row.Scopes.Add(s);
                }
            }
            result.Items.Add(row);
        }
        return result;
    }

    public async Task<int?> GetUserApiTokenCountAsync(CancellationToken ct)
    {
        try
        {
            using var doc = await GetJsonAsync(
                $"/admin/api-access/v1/orgs/{_options.OrgId}/api-tokens/count", ct);
            return JsonHelpers.FindCount(doc.RootElement);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Token count endpoint unavailable.");
            return null;
        }
    }

    public async Task<int?> GetAdminApiKeyCountAsync(CancellationToken ct)
    {
        try
        {
            using var doc = await GetJsonAsync(
                $"/admin/api-access/v1/orgs/{_options.OrgId}/api-keys/count", ct);
            return JsonHelpers.FindCount(doc.RootElement);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Key count endpoint unavailable.");
            return null;
        }
    }

    // ------------------------------------------------------------ org users

    /// <summary>One page of directory users (Organizations v2 API).</summary>
    public async Task<PagedResult<OrgUserRow>> GetDirectoryUsersPageAsync(
        string? cursor, int limit, CancellationToken ct)
    {
        var url = $"/admin/v2/orgs/{_options.OrgId}/directories/{_options.DirectoryId}/users?limit={limit}";
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            url += "&cursor=" + Uri.EscapeDataString(cursor);
        }

        using var doc = await GetJsonAsync(url, ct);
        var root = doc.RootElement;

        var result = new PagedResult<OrgUserRow>();
        foreach (var item in JsonHelpers.GetItems(root))
        {
            result.Items.Add(new OrgUserRow
            {
                AccountId = JsonHelpers.GetString(item, "accountId", "account_id", "id") ?? "",
                Name = JsonHelpers.GetString(item, "name", "displayName", "nickname") ?? "",
                Email = JsonHelpers.GetString(item, "email", "emailAddress") ?? "",
                AccountStatus = JsonHelpers.GetString(item, "status", "accountStatus", "account_status") ?? ""
            });
        }

        var next = JsonHelpers.GetNextLink(root);
        if (!string.IsNullOrWhiteSpace(next))
        {
            // Store a bare cursor so it can round-trip via the query string.
            result.NextCursor = next.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? ExtractCursorFromUrl(next) ?? next
                : next;
        }
        return result;
    }

    private static string? ExtractCursorFromUrl(string url)
    {
        var index = url.IndexOf("cursor=", StringComparison.OrdinalIgnoreCase);
        if (index < 0) return null;
        var value = url[(index + "cursor=".Length)..];
        var end = value.IndexOf('&');
        if (end >= 0) value = value[..end];
        return Uri.UnescapeDataString(value);
    }

    /// <summary>Admin role assignments for one user, cached 10 minutes.</summary>
    public async Task<List<string>> GetUserRoleAssignmentsAsync(string accountId, CancellationToken ct)
    {
        var cacheKey = "roles:" + accountId;
        if (_cache.TryGetValue(cacheKey, out List<string>? cached) && cached is not null)
        {
            return cached;
        }

        var roles = new List<string>();
        var url = $"/admin/v2/orgs/{_options.OrgId}/directories/{_options.DirectoryId}" +
                  $"/users/{accountId}/role-assignments";
        try
        {
            using var doc = await GetJsonAsync(url, ct);
            foreach (var item in JsonHelpers.GetItems(doc.RootElement))
            {
                var label = DescribeRoleAssignment(item);
                if (!string.IsNullOrWhiteSpace(label) && !roles.Contains(label))
                {
                    roles.Add(label);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Role assignment lookup failed for {AccountId}.", accountId);
            roles.Add("(lookup failed)");
        }

        _cache.Set(cacheKey, roles, TimeSpan.FromMinutes(10));
        return roles;
    }

    private static string DescribeRoleAssignment(JsonElement item)
    {
        if (item.ValueKind == JsonValueKind.String)
        {
            return PrettyRole(item.GetString() ?? "");
        }
        if (item.ValueKind != JsonValueKind.Object) return "";

        var nestedRole = JsonHelpers.GetObject(item, "role");
        var name =
            (nestedRole is null ? null : JsonHelpers.GetString(nestedRole.Value, "displayName", "name", "key", "id"))
            ?? JsonHelpers.GetString(item, "displayName", "name", "roleId", "role", "key", "id", "type")
            ?? "";
        return PrettyRole(name);
    }

    /// <summary>Maps Atlassian role identifiers to readable labels; unknown ids are prettified.</summary>
    public static string PrettyRole(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var key = raw.Trim().ToLowerInvariant().Replace('_', '-');
        // Strip ARI prefixes like "ari:cloud:platform::role/org-admin"
        var slash = key.LastIndexOf('/');
        if (slash >= 0 && slash < key.Length - 1) key = key[(slash + 1)..];

        return key switch
        {
            "org-admin" or "org-admins" => "Organization admin",
            "user-access-admin" => "User access admin",
            "product-admin" => "Product admin",
            "site-admin" or "site-admins" => "Site admin",
            "trusted-user" => "Trusted user",
            "basic-user" or "member" => "Member",
            _ => Prettify(key)
        };
    }

    private static string Prettify(string key)
    {
        var words = key.Replace('-', ' ').Replace('_', ' ').Trim();
        if (words.Length == 0) return key;
        return char.ToUpper(words[0], CultureInfo.InvariantCulture) + words[1..];
    }

    // ------------------------------------------------------------- org info

    /// <summary>Basic org lookup - used by Diagnostics to validate the org API key.</summary>
    public async Task<string?> GetOrgNameAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync($"/admin/v1/orgs/{_options.OrgId}", ct);
        var data = JsonHelpers.GetObject(doc.RootElement, "data") ?? doc.RootElement;
        var attributes = JsonHelpers.GetObject(data, "attributes");
        return (attributes is null ? null : JsonHelpers.GetString(attributes.Value, "name"))
               ?? JsonHelpers.GetString(data, "name");
    }
}
