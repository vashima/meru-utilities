namespace AtlassianAdminPortal.Options;

/// <summary>Root Atlassian connectivity settings ("Atlassian" section).</summary>
public class AtlassianOptions
{
    public const string SectionName = "Atlassian";

    /// <summary>Your Jira site, e.g. https://yourcompany.atlassian.net (no trailing slash).</summary>
    public string SiteUrl { get; set; } = "";

    /// <summary>Organization ID from admin.atlassian.com (the GUID in the URL: /o/{orgId}/...).</summary>
    public string OrgId { get; set; } = "";

    /// <summary>
    /// Directory ID for the Organizations v2 directory APIs (Admins tab).
    /// Find it in admin.atlassian.com URLs or via the Diagnostics page hints.
    /// </summary>
    public string DirectoryId { get; set; } = "";

    /// <summary>
    /// Org API key created in admin.atlassian.com > Settings > API keys.
    /// Server-side secret - required only for the admin tabs.
    /// </summary>
    public string OrgApiKey { get; set; } = "";

    public OAuthAppOptions OAuth { get; set; } = new();

    public string SandboxAdminUrl =>
        string.IsNullOrWhiteSpace(OrgId)
            ? "https://admin.atlassian.com"
            : $"https://admin.atlassian.com/o/{OrgId}/sandbox";
}

/// <summary>OAuth 2.0 (3LO) app registered at developer.atlassian.com.</summary>
public class OAuthAppOptions
{
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";

    /// <summary>Must match the callback configured on the Atlassian app exactly.</summary>
    public string CallbackPath { get; set; } = "/signin-atlassian";
}

/// <summary>Group-to-role mapping ("Authorization" section).</summary>
public class PortalAuthorizationOptions
{
    public const string SectionName = "Authorization";

    /// <summary>Atlassian group names whose members get the PortalAdmin role.</summary>
    public List<string> AdminGroups { get; set; } = new();

    /// <summary>
    /// Atlassian group names allowed to use the request portal.
    /// A single "*" entry means: every user who can sign in to the site.
    /// </summary>
    public List<string> RequesterGroups { get; set; } = new() { "*" };
}

/// <summary>A configured request form ("RequestTypes" section, list).</summary>
public class RequestTypeOptions
{
    /// <summary>Stable key used in URLs, e.g. "access-request".</summary>
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";

    /// <summary>Jira project key the issue is created in, e.g. "IT".</summary>
    public string ProjectKey { get; set; } = "";

    /// <summary>Issue type name, e.g. "Task" (must exist in the project).</summary>
    public string IssueTypeName { get; set; } = "Task";

    /// <summary>Labels always applied to issues created from this form.</summary>
    public List<string> Labels { get; set; } = new();

    /// <summary>Optional prefix prepended to the summary, e.g. "[Access] ".</summary>
    public string SummaryPrefix { get; set; } = "";

    /// <summary>Show the free-text labels input on the form.</summary>
    public bool AllowUserLabels { get; set; } = false;
}

/// <summary>
/// Runtime flags resolved once at startup. DemoMode = fake sign-in + sample data
/// in every tab, so the UI can be viewed and iterated with zero Atlassian config.
/// </summary>
public class PortalRuntimeInfo
{
    public bool DemoMode { get; init; }
}

/// <summary>A sandbox tracked by the portal ("Sandboxes" section, list).</summary>
public class SandboxOptions
{
    public string Name { get; set; } = "";

    /// <summary>Sandbox product URL, e.g. https://yourcompany-sandbox.atlassian.net.</summary>
    public string Url { get; set; } = "";

    /// <summary>
    /// Optional: Jira project key to create a tracking issue in when a refresh is initiated.
    /// Leave empty to skip ticket creation.
    /// </summary>
    public string TrackingProjectKey { get; set; } = "";

    /// <summary>Issue type for the tracking issue.</summary>
    public string TrackingIssueTypeName { get; set; } = "Task";
}
