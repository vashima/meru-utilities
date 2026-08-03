using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AtlassianAdminPortal.Auth;

namespace AtlassianAdminPortal.Services;

/// <summary>
/// Jira platform REST v3 calls made AS THE SIGNED-IN USER (their OAuth token),
/// so Jira's own permissions apply and created issues are reported by the user.
/// </summary>
public class JiraUserClient : IJiraUserClient
{
    private readonly HttpClient _http;
    private readonly ILogger<JiraUserClient> _logger;

    public JiraUserClient(HttpClient http, ILogger<JiraUserClient> logger)
    {
        _http = http;
        _logger = logger;
    }

    private static string BaseUrl(string cloudId) =>
        $"https://api.atlassian.com/ex/jira/{cloudId}/rest/api/3";

    private static HttpRequestMessage NewRequest(HttpMethod method, string url, string accessToken)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    /// <summary>Paginated, searchable list of projects the user can browse.</summary>
    public async Task<ProjectPage> SearchProjectsAsync(
        string accessToken, string cloudId, string? query, int startAt, int maxResults,
        CancellationToken ct = default)
    {
        var url = $"{BaseUrl(cloudId)}/project/search?startAt={startAt}&maxResults={maxResults}" +
                  "&orderBy=key&expand=lead";
        if (!string.IsNullOrWhiteSpace(query))
        {
            url += "&query=" + Uri.EscapeDataString(query.Trim());
        }

        using var request = NewRequest(HttpMethod.Get, url, accessToken);
        using var response = await _http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Jira project search failed: {(int)response.StatusCode}. {AtlassianBackchannel.Truncate(body, 300)}");
        }

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        var page = new ProjectPage
        {
            StartAt = startAt,
            MaxResults = maxResults,
            Total = JsonHelpers.FindCount(root) ?? 0,
            IsLast = root.TryGetProperty("isLast", out var isLast) &&
                     isLast.ValueKind == JsonValueKind.True
        };

        foreach (var item in JsonHelpers.GetItems(root))
        {
            var lead = JsonHelpers.GetObject(item, "lead");
            page.Projects.Add(new ProjectRow
            {
                Key = JsonHelpers.GetString(item, "key") ?? "",
                Name = JsonHelpers.GetString(item, "name") ?? "",
                TypeKey = JsonHelpers.GetString(item, "projectTypeKey") ?? "",
                Style = JsonHelpers.GetString(item, "style") ?? "",
                Lead = lead is null ? "" : JsonHelpers.GetString(lead.Value, "displayName") ?? ""
            });
        }
        return page;
    }

    /// <summary>Creates a Jira issue (never JSM). Returns the new issue key or a readable error.</summary>
    public async Task<CreateIssueResult> CreateIssueAsync(
        string accessToken, string cloudId,
        string projectKey, string issueTypeName, string summary,
        string? descriptionText, IReadOnlyCollection<string> labels,
        CancellationToken ct = default)
    {
        var fields = new Dictionary<string, object>
        {
            ["project"] = new { key = projectKey },
            ["issuetype"] = new { name = issueTypeName },
            ["summary"] = summary
        };

        var description = Adf.FromPlainText(descriptionText);
        if (description is not null) fields["description"] = description;
        if (labels.Count > 0) fields["labels"] = labels;

        var payload = JsonSerializer.Serialize(new { fields });

        using var request = NewRequest(HttpMethod.Post, $"{BaseUrl(cloudId)}/issue", accessToken);
        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var response = await _http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (response.IsSuccessStatusCode)
        {
            using var doc = JsonDocument.Parse(body);
            var key = JsonHelpers.GetString(doc.RootElement, "key");
            return new CreateIssueResult(true, key, null);
        }

        _logger.LogWarning("Jira issue creation failed: {Status} {Body}",
            (int)response.StatusCode, AtlassianBackchannel.Truncate(body, 500));
        return new CreateIssueResult(false, null, ExtractJiraError(body, (int)response.StatusCode));
    }

    /// <summary>Turns Jira's error payload into something a human can act on.</summary>
    private static string ExtractJiraError(string body, int status)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var messages = new List<string>();

            if (doc.RootElement.TryGetProperty("errorMessages", out var arr) &&
                arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var m in arr.EnumerateArray())
                {
                    if (m.ValueKind == JsonValueKind.String && m.GetString() is { Length: > 0 } s)
                        messages.Add(s);
                }
            }
            if (doc.RootElement.TryGetProperty("errors", out var errors) &&
                errors.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in errors.EnumerateObject())
                {
                    messages.Add($"{prop.Name}: {prop.Value}");
                }
            }
            if (messages.Count > 0) return string.Join(" | ", messages);
        }
        catch
        {
            // fall through to generic message
        }
        return $"Jira returned HTTP {status}.";
    }
}
