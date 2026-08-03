using AtlassianAdminPortal.Options;
using AtlassianAdminPortal.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace AtlassianAdminPortal.Pages.Admin;

public class AdminsModel : PageModel
{
    private const int PageSize = 50;
    private const int RoleLookupConcurrency = 6;

    private readonly IOrgAdminClient _client;
    private readonly AtlassianOptions _options;
    private readonly PortalRuntimeInfo _runtime;
    private readonly ILogger<AdminsModel> _logger;

    public AdminsModel(
        IOrgAdminClient client,
        IOptions<AtlassianOptions> options,
        PortalRuntimeInfo runtime,
        ILogger<AdminsModel> logger)
    {
        _client = client;
        _options = options.Value;
        _runtime = runtime;
        _logger = logger;
    }

    [BindProperty(SupportsGet = true)]
    public string? Cursor { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool AdminsOnly { get; set; } = true;

    public bool NotConfigured { get; private set; }
    public bool DirectoryMissing { get; private set; }
    public string? ErrorMessage { get; private set; }

    public List<OrgUserRow> Users { get; private set; } = new();
    public int PageUserCount { get; private set; }
    public string? NextCursor { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!_client.IsConfigured)
        {
            NotConfigured = true;
            return;
        }
        if (!_runtime.DemoMode && string.IsNullOrWhiteSpace(_options.DirectoryId))
        {
            DirectoryMissing = true;
            return;
        }

        try
        {
            var page = await _client.GetDirectoryUsersPageAsync(Cursor, PageSize, ct);
            NextCursor = page.NextCursor;
            PageUserCount = page.Items.Count;

            // Admin levels: one role-assignments call per user on this page (cached 10 min).
            using var gate = new SemaphoreSlim(RoleLookupConcurrency, RoleLookupConcurrency);
            var lookups = page.Items
                .Where(u => !string.IsNullOrEmpty(u.AccountId))
                .Select(async user =>
                {
                    await gate.WaitAsync(ct);
                    try
                    {
                        user.Roles = await _client.GetUserRoleAssignmentsAsync(user.AccountId, ct);
                        user.RolesLoaded = true;
                    }
                    finally
                    {
                        gate.Release();
                    }
                })
                .ToList();
            await Task.WhenAll(lookups);

            Users = AdminsOnly
                ? page.Items.Where(u => u.IsAdmin).ToList()
                : page.Items;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load org users.");
            ErrorMessage = ex.Message;
        }
    }
}
