namespace AtlassianAdminPortal.Services;

/// <summary>
/// Sample-data Jira client used when "DemoMode": true. Lets anyone view and
/// click through the portal with no Atlassian tenant configured.
/// </summary>
public class DemoJiraUserClient : IJiraUserClient
{
    private static int _issueCounter = 100;

    private static readonly List<ProjectRow> DemoProjects = new()
    {
        new() { Key = "HD",    Name = "Help Desk",            TypeKey = "software", Style = "classic",     Lead = "Derrick Wellard" },
        new() { Key = "ITOPS",   Name = "IT Operations",             TypeKey = "software", Style = "classic",     Lead = "Witch" },
        new() { Key = "BSA",  Name = "Business Systems Losers",   TypeKey = "software", Style = "next-gen",    Lead = "NULL" },
        new() { Key = "SEC",   Name = "Security",               TypeKey = "software", Style = "classic",     Lead = "Bruce Black" },
        new() { Key = "ATL",  Name = "Atlassian Engineers",       TypeKey = "software", Style = "next-gen",    Lead = "Mitch & Manda" }

    };
    

    public Task<ProjectPage> SearchProjectsAsync(
        string accessToken, string cloudId, string? query, int startAt, int maxResults,
        CancellationToken ct = default)
    {
        var filtered = string.IsNullOrWhiteSpace(query)
            ? DemoProjects
            : DemoProjects.Where(p =>
                    p.Name.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    p.Key.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();

        var pageItems = filtered.Skip(startAt).Take(maxResults).ToList();
        return Task.FromResult(new ProjectPage
        {
            Projects = pageItems,
            Total = filtered.Count,
            StartAt = startAt,
            MaxResults = maxResults,
            IsLast = startAt + pageItems.Count >= filtered.Count
        });
    }

    public Task<CreateIssueResult> CreateIssueAsync(
        string accessToken, string cloudId,
        string projectKey, string issueTypeName, string summary,
        string? descriptionText, IReadOnlyCollection<string> labels,
        CancellationToken ct = default)
    {
        var number = Interlocked.Increment(ref _issueCounter);
        var key = $"{(string.IsNullOrWhiteSpace(projectKey) ? "DEMO" : projectKey.ToUpperInvariant())}-{number}";
        return Task.FromResult(new CreateIssueResult(true, key, null));
    }
}

/// <summary>Sample-data Cloud Admin client used when "DemoMode": true.</summary>
public class DemoOrgAdminClient : IOrgAdminClient
{
    public bool IsConfigured => true;

    private static DateTimeOffset Now => DateTimeOffset.UtcNow;

    private static readonly Lazy<List<ApiTokenRow>> Tokens = new(() => new List<ApiTokenRow>
    {
        new() { Id = "t1", Label = "ci-build-agent",      UserName = "Sam Cole",     UserEmail = "sam.cole@demo.example",     CreatedAt = Now.AddDays(-400), ExpiresAt = Now.AddDays(-12),  LastActiveAt = Now.AddDays(-13) },
        new() { Id = "t2", Label = "powershell-scripts",  UserName = "Dana Rivers",  UserEmail = "dana.rivers@demo.example",  CreatedAt = Now.AddDays(-200), ExpiresAt = Now.AddDays(9),    LastActiveAt = Now.AddHours(-6) },
        new() { Id = "t3", Label = "jira-sync-service",   UserName = "Riley Chen",   UserEmail = "riley.chen@demo.example",   CreatedAt = Now.AddDays(-90),  ExpiresAt = Now.AddDays(21),   LastActiveAt = Now.AddHours(-1) },
        new() { Id = "t4", Label = "reporting-extract",   UserName = "Jordan Lake",  UserEmail = "jordan.lake@demo.example",  CreatedAt = Now.AddDays(-45),  ExpiresAt = Now.AddDays(320),  LastActiveAt = Now.AddDays(-2) },
        new() { Id = "t5", Label = "personal laptop",     UserName = "Casey Fox",    UserEmail = "casey.fox@demo.example",    CreatedAt = Now.AddDays(-700), ExpiresAt = Now.AddDays(-350), LastActiveAt = Now.AddDays(-360) },
        new() { Id = "t6", Label = "grafana-datasource",  UserName = "Alex Ortiz",   UserEmail = "alex.ortiz@demo.example",   CreatedAt = Now.AddDays(-30),  ExpiresAt = Now.AddDays(335),  LastActiveAt = Now.AddMinutes(-20) },
        new() { Id = "t7", Label = "old-integration",     UserName = "Morgan Tate",  UserEmail = "morgan.tate@demo.example",  CreatedAt = Now.AddDays(-500), ExpiresAt = null,              LastActiveAt = null },
        new() { Id = "t8", Label = "backup-verifier",     UserName = "Devon Reed",   UserEmail = "devon.reed@demo.example",   CreatedAt = Now.AddDays(-15),  ExpiresAt = Now.AddDays(28),   LastActiveAt = Now.AddDays(-1) },
    });

    private static readonly Lazy<List<ApiKeyRow>> Keys = new(() => new List<ApiKeyRow>
    {
        new() { Id = "k1", Label = "admin-portal (this app)", CreatedBy = "Mitch",       CreatedAt = Now.AddDays(-20),  ExpiresAt = Now.AddDays(345), LastActiveAt = Now.AddMinutes(-2), Scopes = { "org:admin" } },
        new() { Id = "k2", Label = "scim-provisioning",       CreatedBy = "Dana Rivers", CreatedAt = Now.AddDays(-300), ExpiresAt = Now.AddDays(18),  LastActiveAt = Now.AddHours(-3),   Scopes = { "org:admin", "directory:manage" } },
        new() { Id = "k3", Label = "audit-log-export",        CreatedBy = "Alex Ortiz",  CreatedAt = Now.AddDays(-380), ExpiresAt = Now.AddDays(-15), LastActiveAt = Now.AddDays(-16),   Scopes = { "org:audit" } },
    });

    private static readonly Lazy<List<OrgUserRow>> Users = new(() => new List<OrgUserRow>
    {
        new() { AccountId = "u1",  Name = "Mitch Cutler",        Email = "mitch@enlightenedrealm.com",        AccountStatus = "active" },
        new() { AccountId = "u2",  Name = "Amanda Stroud",  Email = "stroamanda@gmail.com",  AccountStatus = "active" },
        new() { AccountId = "u3",  Name = "Sam Cole",     Email = "sam.cole@demo.example",     AccountStatus = "active" },
        new() { AccountId = "u4",  Name = "Claire Horton",   Email = "chorton@iccu.com",   AccountStatus = "active" },
        new() { AccountId = "u5",  Name = "Sab",   Email = "sab@sab.com",   AccountStatus = "active" },
        new() { AccountId = "u6",  Name = "Jordan Lake",  Email = "jordan.lake@demo.example",  AccountStatus = "active" },
        new() { AccountId = "u7",  Name = "Casey Fox",    Email = "casey.fox@demo.example",    AccountStatus = "suspended" },
        new() { AccountId = "u8",  Name = "Morgan Tate",  Email = "morgan.tate@demo.example",  AccountStatus = "active" },
        new() { AccountId = "u9",  Name = "Quinn Adler",  Email = "quinn.adler@demo.example",  AccountStatus = "active" },
        new() { AccountId = "u10", Name = "Devon Reed",   Email = "devon.reed@demo.example",   AccountStatus = "active" },
    });

    private static readonly Dictionary<string, List<string>> RoleMap = new()
    {
        ["u1"] = new List<string> { "Org admin", "Ultra Lord", "Dumbass" },
        ["u2"] = new List<string> { "Org admin", "Ultra Lord", "Pretty cool lady" },
        ["u5"] = new List<string> { "User access admin" },
        ["u4"] = new List<string> { "Product admin" },
    };

    public Task<PagedResult<ApiTokenRow>> GetUserApiTokensAsync(CancellationToken ct) =>
        Task.FromResult(new PagedResult<ApiTokenRow> { Items = Tokens.Value });

    public Task<PagedResult<ApiKeyRow>> GetAdminApiKeysAsync(CancellationToken ct) =>
        Task.FromResult(new PagedResult<ApiKeyRow> { Items = Keys.Value });

    public Task<int?> GetUserApiTokenCountAsync(CancellationToken ct) =>
        Task.FromResult<int?>(Tokens.Value.Count);

    public Task<int?> GetAdminApiKeyCountAsync(CancellationToken ct) =>
        Task.FromResult<int?>(Keys.Value.Count);

    public Task<PagedResult<OrgUserRow>> GetDirectoryUsersPageAsync(
        string? cursor, int limit, CancellationToken ct) =>
        Task.FromResult(new PagedResult<OrgUserRow> { Items = Users.Value });

    public Task<List<string>> GetUserRoleAssignmentsAsync(string accountId, CancellationToken ct) =>
        Task.FromResult(RoleMap.TryGetValue(accountId, out var roles)
            ? new List<string>(roles)
            : new List<string>());

    public Task<string?> GetOrgNameAsync(CancellationToken ct) =>
        Task.FromResult<string?>("Enlightened Realm, Inc.");

    public Task<(int Status, string Body)> GetRawAsync(string url, CancellationToken ct) =>
        Task.FromResult((200, "{ \"demo\": true, \"note\": \"Sample response - DemoMode is on.\" }"));
}
