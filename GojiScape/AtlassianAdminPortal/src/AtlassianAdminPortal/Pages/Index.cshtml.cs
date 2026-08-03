using System.Globalization;
using System.Security.Claims;
using AtlassianAdminPortal.Auth;
using AtlassianAdminPortal.Options;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace AtlassianAdminPortal.Pages;

public class IndexModel : PageModel
{
    private readonly AtlassianOptions _atlassian;
    private readonly List<RequestTypeOptions> _requestTypes;
    private readonly List<SandboxOptions> _sandboxes;

    public IndexModel(
        IOptions<AtlassianOptions> atlassian,
        IOptions<List<RequestTypeOptions>> requestTypes,
        IOptions<List<SandboxOptions>> sandboxes)
    {
        _atlassian = atlassian.Value;
        _requestTypes = requestTypes.Value;
        _sandboxes = sandboxes.Value;
    }

    public string UserName { get; private set; } = "";
    public string Email { get; private set; } = "";
    public string SiteName { get; private set; } = "";
    public string SiteUrl { get; private set; } = "";
    public List<string> Groups { get; private set; } = new();
    public List<string> Roles { get; private set; } = new();
    public DateTimeOffset? SessionTokenExpires { get; private set; }

    public bool OrgKeyConfigured => !string.IsNullOrWhiteSpace(_atlassian.OrgApiKey);
    public bool DirectoryConfigured => !string.IsNullOrWhiteSpace(_atlassian.DirectoryId);
    public int RequestTypeCount => _requestTypes.Count;
    public int SandboxCount => _sandboxes.Count;

    public async Task OnGetAsync()
    {
        UserName = User.Identity?.Name ?? "";
        Email = User.FindFirstValue(ClaimTypes.Email) ?? "";
        SiteName = User.FindFirstValue(PortalClaims.SiteName) ?? "";
        SiteUrl = User.FindFirstValue(PortalClaims.SiteUrl) ?? _atlassian.SiteUrl;
        Groups = User.FindAll(PortalClaims.Group).Select(c => c.Value).OrderBy(g => g).ToList();
        Roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();

        var expiresAt = await HttpContext.GetTokenAsync("expires_at");
        if (DateTimeOffset.TryParse(expiresAt, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var parsed))
        {
            SessionTokenExpires = parsed;
        }
    }
}
