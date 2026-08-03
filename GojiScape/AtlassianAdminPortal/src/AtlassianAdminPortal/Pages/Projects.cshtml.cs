using System.Security.Claims;
using AtlassianAdminPortal.Auth;
using AtlassianAdminPortal.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AtlassianAdminPortal.Pages;

public class ProjectsModel : PageModel
{
    private const int PageSize = 25;

    private readonly IJiraUserClient _jira;
    private readonly ILogger<ProjectsModel> _logger;

    public ProjectsModel(IJiraUserClient jira, ILogger<ProjectsModel> logger)
    {
        _jira = jira;
        _logger = logger;
    }

    [BindProperty(SupportsGet = true)]
    public string? Q { get; set; }

    [BindProperty(SupportsGet = true)]
    public int StartAt { get; set; }

    public ProjectPage PageData { get; private set; } = new();
    public string? ErrorMessage { get; private set; }
    public string SiteUrl { get; private set; } = "";

    public int PrevStart => Math.Max(0, StartAt - PageSize);
    public int NextStart => StartAt + PageSize;

    public async Task OnGetAsync(CancellationToken ct)
    {
        SiteUrl = User.FindFirstValue(PortalClaims.SiteUrl) ?? "";
        if (StartAt < 0) StartAt = 0;

        var accessToken = await HttpContext.GetTokenAsync("access_token");
        var cloudId = User.FindFirstValue(PortalClaims.CloudId);
        if (accessToken is null || cloudId is null)
        {
            ErrorMessage = "Your Atlassian session is incomplete. Sign out and back in.";
            return;
        }

        try
        {
            PageData = await _jira.SearchProjectsAsync(accessToken, cloudId, Q, StartAt, PageSize, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Project search failed.");
            ErrorMessage = ex.Message;
        }
    }
}
