namespace AtlassianAdminPortal.Services;

public enum CredentialStatus { Active, ExpiringSoon, Expired, Blocked, Unknown }

public static class CredentialStatusRules
{
    public static readonly TimeSpan ExpiringSoonWindow = TimeSpan.FromDays(30);

    public static CredentialStatus Compute(DateTimeOffset? expiresAt, string? explicitStatus)
    {
        if (!string.IsNullOrWhiteSpace(explicitStatus) &&
            explicitStatus.Contains("block", StringComparison.OrdinalIgnoreCase))
        {
            return CredentialStatus.Blocked;
        }
        if (expiresAt is null) return CredentialStatus.Unknown;
        var now = DateTimeOffset.UtcNow;
        if (expiresAt <= now) return CredentialStatus.Expired;
        if (expiresAt <= now + ExpiringSoonWindow) return CredentialStatus.ExpiringSoon;
        return CredentialStatus.Active;
    }
}

/// <summary>A user API token (Tokens tab).</summary>
public class ApiTokenRow
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string UserName { get; set; } = "";
    public string UserEmail { get; set; } = "";
    public DateTimeOffset? CreatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? LastActiveAt { get; set; }
    public string? RawStatus { get; set; }
    public CredentialStatus Status => CredentialStatusRules.Compute(ExpiresAt, RawStatus);
}

/// <summary>An admin API key (Tokens tab, second table).</summary>
public class ApiKeyRow
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset? CreatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? LastActiveAt { get; set; }
    public List<string> Scopes { get; set; } = new();
    public string? RawStatus { get; set; }
    public CredentialStatus Status => CredentialStatusRules.Compute(ExpiresAt, RawStatus);
}

/// <summary>An organization directory user (Admins tab).</summary>
public class OrgUserRow
{
    public string AccountId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string AccountStatus { get; set; } = "";
    public List<string> Roles { get; set; } = new();
    public bool RolesLoaded { get; set; }
    public bool IsAdmin => Roles.Any(r =>
        r.Contains("admin", StringComparison.OrdinalIgnoreCase));
}

public class PagedResult<T>
{
    public List<T> Items { get; set; } = new();
    public string? NextCursor { get; set; }
    public bool Truncated { get; set; }
}

/// <summary>A Jira project visible to the signed-in user (Projects tab).</summary>
public class ProjectRow
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string TypeKey { get; set; } = "";
    public string Style { get; set; } = "";
    public string Lead { get; set; } = "";
}

public class ProjectPage
{
    public List<ProjectRow> Projects { get; set; } = new();
    public int Total { get; set; }
    public int StartAt { get; set; }
    public int MaxResults { get; set; }
    public bool IsLast { get; set; } = true;
}

public record CreateIssueResult(bool Success, string? IssueKey, string? Error);

/// <summary>One line of the admin Diagnostics page.</summary>
public class DiagnosticResult
{
    public string Check { get; set; } = "";
    public bool? Ok { get; set; }          // null = skipped
    public string Message { get; set; } = "";
    public string? RawSample { get; set; } // truncated JSON for shape inspection
}

public class SandboxAuditEntry
{
    public DateTimeOffset TimestampUtc { get; set; }
    public string User { get; set; } = "";
    public string Email { get; set; } = "";
    public string Sandbox { get; set; } = "";
    public string? Note { get; set; }
    public string? IssueKey { get; set; }
}
