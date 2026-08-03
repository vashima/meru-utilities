using System.Security.Claims;
using AtlassianAdminPortal.Auth;
using AtlassianAdminPortal.Options;
using AtlassianAdminPortal.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace AtlassianAdminPortal.Pages.Admin;

public class SandboxesModel : PageModel
{
    private readonly List<SandboxOptions> _sandboxes;
    private readonly AtlassianOptions _atlassian;
    private readonly SandboxAuditService _audit;
    private readonly IJiraUserClient _jira;
    private readonly ILogger<SandboxesModel> _logger;

    public SandboxesModel(
        IOptions<List<SandboxOptions>> sandboxes,
        IOptions<AtlassianOptions> atlassian,
        SandboxAuditService audit,
        IJiraUserClient jira,
        ILogger<SandboxesModel> logger)
    {
        _sandboxes = sandboxes.Value;
        _atlassian = atlassian.Value;
        _audit = audit;
        _jira = jira;
        _logger = logger;
    }

    public List<SandboxOptions> Sandboxes => _sandboxes;
    public string SandboxAdminUrl => _atlassian.SandboxAdminUrl;
    public List<SandboxAuditEntry> RecentActivity { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken ct)
    {
        RecentActivity = await _audit.GetRecentAsync(25, ct);
    }

    public async Task<IActionResult> OnPostInitiateAsync(
        string sandboxName, string? note, bool createTicket, CancellationToken ct)
    {
        var sandbox = _sandboxes.FirstOrDefault(s =>
            string.Equals(s.Name, sandboxName, StringComparison.OrdinalIgnoreCase));
        if (sandbox is null)
        {
            TempData["Flash"] = $"Unknown sandbox '{sandboxName}'.";
            TempData["FlashKind"] = "error";
            return RedirectToPage();
        }

        var userName = User.Identity?.Name ?? "unknown";
        var userEmail = User.FindFirstValue(ClaimTypes.Email) ?? "";
        string? issueKey = null;
        string? ticketError = null;

        if (createTicket && !string.IsNullOrWhiteSpace(sandbox.TrackingProjectKey))
        {
            var accessToken = await HttpContext.GetTokenAsync("access_token");
            var cloudId = User.FindFirstValue(PortalClaims.CloudId);
            if (accessToken is not null && cloudId is not null)
            {
                var description =
                    $"Sandbox refresh initiated from the Atlassian Admin Portal.\n\n" +
                    $"Sandbox: {sandbox.Name} ({sandbox.Url})\n\n" +
                    $"Initiated by: {userName} ({userEmail})\n\n" +
                    (string.IsNullOrWhiteSpace(note) ? "" : $"Note: {note}");

                var result = await _jira.CreateIssueAsync(
                    accessToken, cloudId,
                    sandbox.TrackingProjectKey, sandbox.TrackingIssueTypeName,
                    $"Sandbox refresh: {sandbox.Name} ({DateTime.Now:yyyy-MM-dd})",
                    description,
                    new[] { "sandbox-refresh", "admin-portal" },
                    ct);

                if (result.Success) issueKey = result.IssueKey;
                else ticketError = result.Error;
            }
            else
            {
                ticketError = "No Atlassian session token available for ticket creation.";
            }
        }

        await _audit.RecordAsync(new SandboxAuditEntry
        {
            TimestampUtc = DateTimeOffset.UtcNow,
            User = userName,
            Email = userEmail,
            Sandbox = sandbox.Name,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            IssueKey = issueKey
        }, ct);

        _logger.LogInformation("Sandbox refresh initiated: {Sandbox} by {User}.", sandbox.Name, userName);

        var flash = $"Refresh initiation for '{sandbox.Name}' recorded.";
        if (issueKey is not null) flash += $" Tracking issue {issueKey} created.";
        if (ticketError is not null) flash += $" (Tracking issue failed: {ticketError})";
        flash += " Now execute the refresh in admin.atlassian.com (button above).";

        TempData["Flash"] = flash;
        TempData["FlashKind"] = ticketError is null ? "ok" : "warn";
        return RedirectToPage();
    }
}
