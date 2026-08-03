namespace AtlassianAdminPortal.Services;

/// <summary>
/// Seam between pages and Atlassian. Real implementations call the live APIs;
/// Demo* implementations return sample data so the portal can be viewed and
/// UI-tested with zero Atlassian configuration (set "DemoMode": true).
/// </summary>
public interface IJiraUserClient
{
    Task<ProjectPage> SearchProjectsAsync(
        string accessToken, string cloudId, string? query, int startAt, int maxResults,
        CancellationToken ct = default);

    Task<CreateIssueResult> CreateIssueAsync(
        string accessToken, string cloudId,
        string projectKey, string issueTypeName, string summary,
        string? descriptionText, IReadOnlyCollection<string> labels,
        CancellationToken ct = default);
}

public interface IOrgAdminClient
{
    bool IsConfigured { get; }
    Task<(int Status, string Body)> GetRawAsync(string url, CancellationToken ct);
    Task<PagedResult<ApiTokenRow>> GetUserApiTokensAsync(CancellationToken ct);
    Task<PagedResult<ApiKeyRow>> GetAdminApiKeysAsync(CancellationToken ct);
    Task<int?> GetUserApiTokenCountAsync(CancellationToken ct);
    Task<int?> GetAdminApiKeyCountAsync(CancellationToken ct);
    Task<PagedResult<OrgUserRow>> GetDirectoryUsersPageAsync(string? cursor, int limit, CancellationToken ct);
    Task<List<string>> GetUserRoleAssignmentsAsync(string accountId, CancellationToken ct);
    Task<string?> GetOrgNameAsync(CancellationToken ct);
}
