namespace AtlassianAdminPortal.Auth;

/// <summary>Claim types and role names used across the portal.</summary>
public static class PortalClaims
{
    public const string Group = "urn:atlassian:group";
    public const string CloudId = "urn:atlassian:cloudid";
    public const string SiteName = "urn:atlassian:sitename";
    public const string SiteUrl = "urn:atlassian:siteurl";
    public const string AccountId = "urn:atlassian:accountid";
}

public static class PortalRoles
{
    /// <summary>Sees the admin tabs (tokens/keys, admins, sandboxes, diagnostics).</summary>
    public const string Admin = "PortalAdmin";

    /// <summary>Can browse projects and submit Jira requests.</summary>
    public const string Requester = "Requester";
}
