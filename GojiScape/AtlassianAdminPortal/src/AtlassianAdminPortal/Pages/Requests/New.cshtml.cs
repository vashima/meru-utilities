using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using AtlassianAdminPortal.Auth;
using AtlassianAdminPortal.Options;
using AtlassianAdminPortal.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace AtlassianAdminPortal.Pages.Requests;

public class NewModel : PageModel
{
    private readonly List<RequestTypeOptions> _requestTypes;
    private readonly IJiraUserClient _jira;
    private readonly ILogger<NewModel> _logger;

    public NewModel(
        IOptions<List<RequestTypeOptions>> requestTypes,
        IJiraUserClient jira,
        ILogger<NewModel> logger)
    {
        _requestTypes = requestTypes.Value;
        _jira = jira;
        _logger = logger;
    }

    [BindProperty(SupportsGet = true)]
    public string Type { get; set; } = "";

    [BindProperty]
    [Required(ErrorMessage = "Please give the request a short summary.")]
    [StringLength(240, ErrorMessage = "Keep the summary under 240 characters.")]
    public string Summary { get; set; } = "";

    [BindProperty]
    [StringLength(20000)]
    public string? Description { get; set; }

    [BindProperty]
    public string? LabelsCsv { get; set; }

    public RequestTypeOptions? RequestType { get; private set; }
    public string? CreatedIssueKey { get; private set; }
    public string? CreatedIssueUrl { get; private set; }
    public string? SubmitError { get; private set; }

    public IActionResult OnGet()
    {
        RequestType = Find(Type);
        if (RequestType is null)
        {
            return RedirectToPage("/Requests/Index");
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        RequestType = Find(Type);
        if (RequestType is null)
        {
            return RedirectToPage("/Requests/Index");
        }
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var accessToken = await HttpContext.GetTokenAsync("access_token");
        var cloudId = User.FindFirstValue(PortalClaims.CloudId);
        if (accessToken is null || cloudId is null)
        {
            SubmitError = "Your Atlassian session is incomplete. Sign out and back in.";
            return Page();
        }

        var labels = BuildLabels(RequestType);
        var result = await _jira.CreateIssueAsync(
            accessToken, cloudId,
            RequestType.ProjectKey,
            RequestType.IssueTypeName,
            RequestType.SummaryPrefix + Summary.Trim(),
            Description,
            labels,
            ct);

        if (!result.Success)
        {
            SubmitError = result.Error ?? "Jira rejected the request.";
            return Page();
        }

        CreatedIssueKey = result.IssueKey;
        var siteUrl = User.FindFirstValue(PortalClaims.SiteUrl) ?? "";
        if (siteUrl.Length > 0 && CreatedIssueKey is not null)
        {
            CreatedIssueUrl = $"{siteUrl}/browse/{CreatedIssueKey}";
        }

        _logger.LogInformation("Issue {Key} created via request type {Type} by {User}.",
            CreatedIssueKey, RequestType.Key, User.Identity?.Name);

        // Clear inputs so the success view offers a clean "raise another".
        ModelState.Clear();
        Summary = "";
        Description = null;
        LabelsCsv = null;
        return Page();
    }

    private RequestTypeOptions? Find(string key) =>
        _requestTypes.FirstOrDefault(t =>
            string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));

    private List<string> BuildLabels(RequestTypeOptions type)
    {
        var labels = new List<string>(type.Labels);
        if (type.AllowUserLabels && !string.IsNullOrWhiteSpace(LabelsCsv))
        {
            foreach (var raw in LabelsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                // Jira labels cannot contain spaces.
                var label = raw.Trim().Replace(' ', '-');
                if (label.Length > 0 && !labels.Contains(label, StringComparer.OrdinalIgnoreCase))
                {
                    labels.Add(label);
                }
            }
        }
        return labels;
    }
}
