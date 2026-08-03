using System.Security.Claims;
using AtlassianAdminPortal.Options;

namespace AtlassianAdminPortal.Auth;

/// <summary>
/// Turns Atlassian group membership into portal roles. This is the single place
/// where "inherits group/permissioning from the Atlassian site" is implemented.
/// </summary>
public static class AtlassianClaimsBuilder
{
    /// <summary>
    /// Replaces the identity's group and role claims based on current Atlassian groups.
    /// Returns the roles granted (empty = user is not permitted to use the portal).
    /// </summary>
    public static List<string> ApplyGroupsAndRoles(
        ClaimsIdentity identity, IReadOnlyCollection<string> groups, PortalAuthorizationOptions authz)
    {
        // Drop stale group/role claims (relevant on silent refresh).
        foreach (var claim in identity.FindAll(PortalClaims.Group).ToList())
            identity.RemoveClaim(claim);
        foreach (var claim in identity.FindAll(ClaimTypes.Role).ToList())
            identity.RemoveClaim(claim);

        foreach (var group in groups)
            identity.AddClaim(new Claim(PortalClaims.Group, group));

        var roles = ResolveRoles(groups, authz);
        foreach (var role in roles)
            identity.AddClaim(new Claim(ClaimTypes.Role, role));

        return roles;
    }

    public static List<string> ResolveRoles(
        IReadOnlyCollection<string> groups, PortalAuthorizationOptions authz)
    {
        var roles = new List<string>();

        var isAdmin = authz.AdminGroups
            .Any(g => groups.Contains(g, StringComparer.OrdinalIgnoreCase));

        var isRequester =
            authz.RequesterGroups.Contains("*") ||
            authz.RequesterGroups.Any(g => groups.Contains(g, StringComparer.OrdinalIgnoreCase));

        if (isAdmin)
        {
            roles.Add(PortalRoles.Admin);
            roles.Add(PortalRoles.Requester); // admins can always use the request portal
        }
        else if (isRequester)
        {
            roles.Add(PortalRoles.Requester);
        }

        return roles;
    }
}
