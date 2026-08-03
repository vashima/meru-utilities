using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using AtlassianAdminPortal.Options;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace AtlassianAdminPortal.Auth;

/// <summary>
/// Runs on every authenticated request. When the Atlassian access token is close
/// to expiry it is silently refreshed (rotating refresh token), and the user's
/// groups are re-read so permission changes in Atlassian propagate without re-login.
/// </summary>
public class AtlassianCookieEvents : CookieAuthenticationEvents
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> RefreshLocks = new();
    private static readonly TimeSpan RefreshWindow = TimeSpan.FromMinutes(10);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AtlassianOptions _atlassian;
    private readonly PortalAuthorizationOptions _authz;
    private readonly ILogger<AtlassianCookieEvents> _logger;

    public AtlassianCookieEvents(
        IHttpClientFactory httpClientFactory,
        IOptions<AtlassianOptions> atlassian,
        IOptions<PortalAuthorizationOptions> authz,
        ILogger<AtlassianCookieEvents> logger)
    {
        _httpClientFactory = httpClientFactory;
        _atlassian = atlassian.Value;
        _authz = authz.Value;
        _logger = logger;
    }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var properties = context.Properties;
        var expiresAtText = properties.GetTokenValue("expires_at");
        var refreshToken = properties.GetTokenValue("refresh_token");

        // No expiry recorded -> nothing sensible to do; keep the session.
        if (string.IsNullOrEmpty(expiresAtText) ||
            !DateTimeOffset.TryParse(expiresAtText, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var expiresAt))
        {
            return;
        }

        var timeLeft = expiresAt - DateTimeOffset.UtcNow;
        if (timeLeft > RefreshWindow)
        {
            return; // access token still fresh
        }

        if (string.IsNullOrEmpty(refreshToken))
        {
            if (timeLeft <= TimeSpan.Zero)
            {
                _logger.LogInformation("Access token expired and no refresh token present; forcing re-login.");
                context.RejectPrincipal();
            }
            return;
        }

        var accountId = context.Principal?.FindFirstValue(PortalClaims.AccountId) ?? "anonymous";
        var gate = RefreshLocks.GetOrAdd(accountId, _ => new SemaphoreSlim(1, 1));

        await gate.WaitAsync(context.HttpContext.RequestAborted);
        try
        {
            await RefreshAsync(context, refreshToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Silent Atlassian token refresh failed.");
            if (expiresAt <= DateTimeOffset.UtcNow)
            {
                context.RejectPrincipal(); // token dead and refresh failed -> re-login
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task RefreshAsync(CookieValidatePrincipalContext context, string refreshToken)
    {
        var ct = context.HttpContext.RequestAborted;
        var client = _httpClientFactory.CreateClient("atlassian-auth");

        var payload = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = _atlassian.OAuth.ClientId,
            ["client_secret"] = _atlassian.OAuth.ClientSecret,
            ["refresh_token"] = refreshToken
        });

        using var response = await client.PostAsync(
            AtlassianBackchannel.TokenEndpoint,
            new StringContent(payload, Encoding.UTF8, "application/json"),
            ct);

        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Refresh token exchange failed: {Status} {Body}",
                (int)response.StatusCode, AtlassianBackchannel.Truncate(body, 300));
            context.RejectPrincipal();
            return;
        }

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        var newAccessToken = root.TryGetProperty("access_token", out var at) ? at.GetString() : null;
        if (string.IsNullOrEmpty(newAccessToken))
        {
            context.RejectPrincipal();
            return;
        }

        context.Properties.UpdateTokenValue("access_token", newAccessToken);

        if (root.TryGetProperty("refresh_token", out var rt) && rt.GetString() is { Length: > 0 } newRefresh)
        {
            context.Properties.UpdateTokenValue("refresh_token", newRefresh);
        }

        var expiresIn = root.TryGetProperty("expires_in", out var ei) && ei.TryGetInt32(out var seconds)
            ? seconds : 3600;
        context.Properties.UpdateTokenValue("expires_at",
            DateTimeOffset.UtcNow.AddSeconds(expiresIn).ToString("o", CultureInfo.InvariantCulture));

        // Re-inherit permissions: groups may have changed since sign-in.
        try
        {
            var cloudId = context.Principal?.FindFirstValue(PortalClaims.CloudId);
            if (!string.IsNullOrEmpty(cloudId) && context.Principal?.Identity is ClaimsIdentity identity)
            {
                var groups = await AtlassianBackchannel.FetchGroupsAsync(client, cloudId, newAccessToken, ct);
                var roles = AtlassianClaimsBuilder.ApplyGroupsAndRoles(identity, groups, _authz);
                if (roles.Count == 0)
                {
                    _logger.LogInformation("User no longer belongs to any permitted group; signing out.");
                    context.RejectPrincipal();
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            // Keep the session on transient group-read failures; roles from sign-in still apply.
            _logger.LogWarning(ex, "Could not re-read Atlassian groups during token refresh.");
        }

        context.ShouldRenew = true; // persist updated tokens/claims into the cookie
        _logger.LogDebug("Atlassian access token refreshed.");
    }
}
