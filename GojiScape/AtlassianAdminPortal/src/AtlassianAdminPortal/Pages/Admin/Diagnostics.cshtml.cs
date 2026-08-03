using System.Security.Claims;
using System.Text.Json;
using AtlassianAdminPortal.Auth;
using AtlassianAdminPortal.Options;
using AtlassianAdminPortal.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace AtlassianAdminPortal.Pages.Admin;

/// <summary>
/// Live-tests every Atlassian integration the portal uses and shows raw response
/// samples, so configuration problems (wrong org id, directory id, key scopes)
/// are diagnosed in seconds instead of by log-spelunking.
/// </summary>
public class DiagnosticsModel : PageModel
{
    private const int RawSampleLength = 1500;

    private readonly IOrgAdminClient _orgClient;
    private readonly AtlassianOptions _options;
    private readonly PortalRuntimeInfo _runtime;
    private readonly IHttpClientFactory _httpClientFactory;

    public DiagnosticsModel(
        IOrgAdminClient orgClient,
        IOptions<AtlassianOptions> options,
        PortalRuntimeInfo runtime,
        IHttpClientFactory httpClientFactory)
    {
        _orgClient = orgClient;
        _options = options.Value;
        _runtime = runtime;
        _httpClientFactory = httpClientFactory;
    }

    public List<DiagnosticResult> Results { get; } = new();

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (_runtime.DemoMode)
        {
            Results.Add(new DiagnosticResult
            {
                Check = "Demo mode",
                Ok = true,
                Message = "DemoMode is ON - every tab shows sample data and sign-in is simulated. " +
                          "Set \"DemoMode\": false and fill in the Atlassian section to test live integrations; " +
                          "this page then runs real checks against every API."
            });
            return;
        }

        CheckConfig();
        await CheckOrgKeyAsync(ct);
        await CheckRawAsync("API Access: user API tokens",
            $"/admin/api-access/v1/orgs/{_options.OrgId}/api-tokens", ct);
        await CheckRawAsync("API Access: admin API keys",
            $"/admin/api-access/v1/orgs/{_options.OrgId}/api-keys", ct);
        var firstAccountId = await CheckDirectoryUsersAsync(ct);
        await CheckRoleAssignmentsAsync(firstAccountId, ct);
        await CheckUserContextAsync(ct);
    }

    private void CheckConfig()
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(_options.SiteUrl)) missing.Add("Atlassian:SiteUrl");
        if (string.IsNullOrWhiteSpace(_options.OAuth.ClientId)) missing.Add("Atlassian:OAuth:ClientId");
        if (string.IsNullOrWhiteSpace(_options.OAuth.ClientSecret)) missing.Add("Atlassian:OAuth:ClientSecret");
        if (string.IsNullOrWhiteSpace(_options.OrgId)) missing.Add("Atlassian:OrgId");
        if (string.IsNullOrWhiteSpace(_options.OrgApiKey)) missing.Add("Atlassian:OrgApiKey");
        if (string.IsNullOrWhiteSpace(_options.DirectoryId)) missing.Add("Atlassian:DirectoryId");

        Results.Add(new DiagnosticResult
        {
            Check = "Configuration",
            Ok = missing.Count == 0,
            Message = missing.Count == 0
                ? "All required settings present."
                : "Missing: " + string.Join(", ", missing)
        });
    }

    private async Task CheckOrgKeyAsync(CancellationToken ct)
    {
        if (!_orgClient.IsConfigured)
        {
            Results.Add(new DiagnosticResult
            {
                Check = "Org API key",
                Ok = null,
                Message = "Skipped - OrgId/OrgApiKey not configured."
            });
            return;
        }
        try
        {
            var name = await _orgClient.GetOrgNameAsync(ct);
            Results.Add(new DiagnosticResult
            {
                Check = "Org API key",
                Ok = true,
                Message = $"Key accepted. Organization: {name ?? "(name not in response)"}"
            });
        }
        catch (Exception ex)
        {
            Results.Add(new DiagnosticResult
            {
                Check = "Org API key",
                Ok = false,
                Message = ex.Message
            });
        }
    }

    private async Task CheckRawAsync(string check, string url, CancellationToken ct)
    {
        if (!_orgClient.IsConfigured)
        {
            Results.Add(new DiagnosticResult { Check = check, Ok = null, Message = "Skipped - org key not configured." });
            return;
        }
        try
        {
            var (status, body) = await _orgClient.GetRawAsync(url, ct);
            Results.Add(new DiagnosticResult
            {
                Check = check,
                Ok = status is >= 200 and < 300,
                Message = $"HTTP {status} from GET {url}",
                RawSample = AtlassianBackchannel.Truncate(body, RawSampleLength)
            });
        }
        catch (Exception ex)
        {
            Results.Add(new DiagnosticResult { Check = check, Ok = false, Message = ex.Message });
        }
    }

    private async Task<string?> CheckDirectoryUsersAsync(CancellationToken ct)
    {
        var check = "Organizations v2: directory users";
        if (!_orgClient.IsConfigured || string.IsNullOrWhiteSpace(_options.DirectoryId))
        {
            Results.Add(new DiagnosticResult
            {
                Check = check,
                Ok = null,
                Message = "Skipped - org key or DirectoryId not configured."
            });
            return null;
        }

        var url = $"/admin/v2/orgs/{_options.OrgId}/directories/{_options.DirectoryId}/users?limit=3";
        try
        {
            var (status, body) = await _orgClient.GetRawAsync(url, ct);
            string? accountId = null;
            var ok = status is >= 200 and < 300;
            var message = $"HTTP {status} from GET {url}";

            if (ok)
            {
                using var doc = JsonDocument.Parse(body);
                var first = JsonHelpers.GetItems(doc.RootElement).FirstOrDefault();
                if (first.ValueKind == JsonValueKind.Object)
                {
                    accountId = JsonHelpers.GetString(first, "accountId", "account_id", "id");
                }
            }
            else if (status is 404 or 400)
            {
                message += " - likely a wrong DirectoryId.";
            }

            Results.Add(new DiagnosticResult
            {
                Check = check,
                Ok = ok,
                Message = message,
                RawSample = AtlassianBackchannel.Truncate(body, RawSampleLength)
            });
            return accountId;
        }
        catch (Exception ex)
        {
            Results.Add(new DiagnosticResult { Check = check, Ok = false, Message = ex.Message });
            return null;
        }
    }

    private async Task CheckRoleAssignmentsAsync(string? accountId, CancellationToken ct)
    {
        var check = "Organizations v2: role assignments";
        if (accountId is null)
        {
            Results.Add(new DiagnosticResult
            {
                Check = check,
                Ok = null,
                Message = "Skipped - no user available from the previous check."
            });
            return;
        }
        await CheckRawAsync(check,
            $"/admin/v2/orgs/{_options.OrgId}/directories/{_options.DirectoryId}/users/{accountId}/role-assignments",
            ct);
    }

    private async Task CheckUserContextAsync(CancellationToken ct)
    {
        var check = "Your OAuth session (Jira user context)";
        try
        {
            var accessToken = await HttpContext.GetTokenAsync("access_token");
            var cloudId = User.FindFirstValue(PortalClaims.CloudId);
            if (accessToken is null || cloudId is null)
            {
                Results.Add(new DiagnosticResult
                {
                    Check = check,
                    Ok = false,
                    Message = "No access token / cloudId in the session. Sign out and back in."
                });
                return;
            }

            var client = _httpClientFactory.CreateClient("atlassian-auth");
            var groups = await AtlassianBackchannel.FetchGroupsAsync(client, cloudId, accessToken, ct);

            using var projects = await AtlassianBackchannel.GetJsonAsync(client,
                $"https://api.atlassian.com/ex/jira/{cloudId}/rest/api/3/project/search?maxResults=1",
                accessToken, ct);
            var total = JsonHelpers.FindCount(projects.RootElement) ?? 0;

            Results.Add(new DiagnosticResult
            {
                Check = check,
                Ok = true,
                Message = $"Token valid. cloudId {cloudId}; {groups.Count} group(s); {total} browsable project(s)."
            });
        }
        catch (Exception ex)
        {
            Results.Add(new DiagnosticResult { Check = check, Ok = false, Message = ex.Message });
        }
    }
}
