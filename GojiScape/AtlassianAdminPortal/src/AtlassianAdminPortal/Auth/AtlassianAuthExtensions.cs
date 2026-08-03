using System.Security.Claims;
using AtlassianAdminPortal.Options;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OAuth;

namespace AtlassianAdminPortal.Auth;

public static class AtlassianAuthExtensions
{
    public const string SchemeName = "Atlassian";

    /// <summary>
    /// Cookie sign-in + Atlassian OAuth 2.0 (3LO) challenge. On sign-in the user's
    /// Atlassian groups are read and mapped to portal roles (see AtlassianClaimsBuilder).
    /// </summary>
    public static IServiceCollection AddAtlassianPortalAuth(
        this IServiceCollection services, IConfiguration configuration)
    {
        var atlassian = configuration.GetSection(AtlassianOptions.SectionName).Get<AtlassianOptions>()
                        ?? new AtlassianOptions();
        var authz = configuration.GetSection(PortalAuthorizationOptions.SectionName)
                        .Get<PortalAuthorizationOptions>() ?? new PortalAuthorizationOptions();

        services.AddTransient<AtlassianCookieEvents>();

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = ".AtlassianAdminPortal.Auth";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                // SameAsRequest so a plain-HTTP pilot works; serve HTTPS in production.
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                options.LoginPath = "/signin";
                options.AccessDeniedPath = "/AccessDenied";
                options.ExpireTimeSpan = TimeSpan.FromHours(10);
                options.SlidingExpiration = true;
                options.EventsType = typeof(AtlassianCookieEvents);
            })
            .AddOAuth(SchemeName, options =>
            {
                options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                // Placeholders keep options validation from crashing the whole site when
                // OAuth isn't configured yet; an actual sign-in attempt will fail with a
                // readable error instead, and Diagnostics names the missing settings.
                options.ClientId = string.IsNullOrWhiteSpace(atlassian.OAuth.ClientId)
                    ? "not-configured" : atlassian.OAuth.ClientId;
                options.ClientSecret = string.IsNullOrWhiteSpace(atlassian.OAuth.ClientSecret)
                    ? "not-configured" : atlassian.OAuth.ClientSecret;
                options.CallbackPath = atlassian.OAuth.CallbackPath;

                options.AuthorizationEndpoint = AtlassianBackchannel.AuthorizationEndpoint;
                options.TokenEndpoint = AtlassianBackchannel.TokenEndpoint;
                options.UserInformationEndpoint = AtlassianBackchannel.MeEndpoint;

                // Rotating refresh tokens ship with offline_access.
                options.Scope.Clear();
                options.Scope.Add("read:jira-user");
                options.Scope.Add("read:jira-work");
                options.Scope.Add("write:jira-work");
                options.Scope.Add("offline_access");

                // Access/refresh tokens live in the encrypted auth cookie.
                options.SaveTokens = true;

                // Correlation cookie must survive the round-trip to auth.atlassian.com,
                // including plain-HTTP pilots (SameSite=None would be dropped without HTTPS).
                options.CorrelationCookie.SameSite = SameSiteMode.Lax;
                options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

                options.ClaimActions.MapJsonKey(ClaimTypes.NameIdentifier, "account_id");
                options.ClaimActions.MapJsonKey(PortalClaims.AccountId, "account_id");
                options.ClaimActions.MapJsonKey(ClaimTypes.Name, "name");
                options.ClaimActions.MapJsonKey(ClaimTypes.Email, "email");

                options.Events = new OAuthEvents
                {
                    // Atlassian requires audience=api.atlassian.com; prompt=consent
                    // guarantees a refresh token is issued.
                    OnRedirectToAuthorizationEndpoint = context =>
                    {
                        var separator = context.RedirectUri.Contains('?') ? "&" : "?";
                        context.Response.Redirect(
                            context.RedirectUri + separator + "audience=api.atlassian.com&prompt=consent");
                        return Task.CompletedTask;
                    },

                    OnCreatingTicket = async context =>
                    {
                        var ct = context.HttpContext.RequestAborted;
                        var accessToken = context.AccessToken
                            ?? throw new InvalidOperationException("No access token returned by Atlassian.");

                        // 1) Who is this? (account_id, name, email)
                        using (var me = await AtlassianBackchannel.GetJsonAsync(
                            context.Backchannel, AtlassianBackchannel.MeEndpoint, accessToken, ct))
                        {
                            context.RunClaimActions(me.RootElement);
                        }

                        // 2) Which of the user's sites is OUR site? -> cloudId
                        var site = await AtlassianBackchannel.FindSiteAsync(
                            context.Backchannel, atlassian.SiteUrl, accessToken, ct);
                        if (site is null)
                        {
                            context.Fail(
                                $"Your Atlassian account has no access to {atlassian.SiteUrl}. " +
                                "Ask an Atlassian admin to grant you Jira access on that site.");
                            return;
                        }

                        var identity = context.Identity!;
                        identity.AddClaim(new Claim(PortalClaims.CloudId, site.Value.CloudId));
                        identity.AddClaim(new Claim(PortalClaims.SiteName, site.Value.Name));
                        identity.AddClaim(new Claim(PortalClaims.SiteUrl, site.Value.Url));

                        // 3) Inherit permissions: read the user's groups on that site.
                        var groups = await AtlassianBackchannel.FetchGroupsAsync(
                            context.Backchannel, site.Value.CloudId, accessToken, ct);

                        var roles = AtlassianClaimsBuilder.ApplyGroupsAndRoles(identity, groups, authz);
                        if (roles.Count == 0)
                        {
                            context.Fail(
                                "You signed in to Atlassian successfully, but none of your Atlassian " +
                                "groups are permitted to use this portal. Contact your administrator.");
                        }
                    },

                    OnRemoteFailure = context =>
                    {
                        var message = context.Failure?.Message ?? "Sign-in was cancelled or failed.";
                        context.Response.Redirect("/AuthError?message=" + Uri.EscapeDataString(message));
                        context.HandleResponse();
                        return Task.CompletedTask;
                    }
                };
            });

        return services;
    }
}
