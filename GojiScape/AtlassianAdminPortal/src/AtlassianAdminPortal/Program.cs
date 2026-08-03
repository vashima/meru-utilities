using System.Globalization;
using System.Security.Claims;
using AtlassianAdminPortal.Auth;
using AtlassianAdminPortal.Options;
using AtlassianAdminPortal.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;

// Content root = the executable's folder so the app behaves identically under
// the Windows Service Control Manager (whose working directory is System32).
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});

// DemoMode: fake sign-in + sample data in every tab. Perfect for working on the
// UI/concept before any Atlassian configuration exists.
// An explicit "DemoMode" setting always wins; when the setting is absent, demo
// turns ON automatically whenever no OAuth ClientId is configured - so a fresh
// checkout can never crash into a half-configured Atlassian sign-in.
var demoMode = builder.Configuration["DemoMode"] is null
    ? string.IsNullOrWhiteSpace(builder.Configuration["Atlassian:OAuth:ClientId"])
    : builder.Configuration.GetValue<bool>("DemoMode");

// ---- Windows Service hosting (no-op when run from a console) ---------------
builder.Host.UseWindowsService(options =>
{
    options.ServiceName = "AtlassianAdminPortal";
});

// ---- Options ----------------------------------------------------------------
builder.Services.Configure<AtlassianOptions>(
    builder.Configuration.GetSection(AtlassianOptions.SectionName));
builder.Services.Configure<PortalAuthorizationOptions>(
    builder.Configuration.GetSection(PortalAuthorizationOptions.SectionName));
builder.Services.Configure<List<RequestTypeOptions>>(
    builder.Configuration.GetSection("RequestTypes"));
builder.Services.Configure<List<SandboxOptions>>(
    builder.Configuration.GetSection("Sandboxes"));
builder.Services.AddSingleton(new PortalRuntimeInfo { DemoMode = demoMode });

// ---- Data Protection: keep auth cookies valid across service restarts -------
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (string.IsNullOrWhiteSpace(keysPath))
{
    // Windows (incl. the VM service): C:\ProgramData\AtlassianAdminPortal\keys
    // macOS/Linux dev machines: a per-user folder that needs no elevated rights.
    keysPath = OperatingSystem.IsWindows()
        ? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "AtlassianAdminPortal", "keys")
        : Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AtlassianAdminPortal", "keys");
}
Directory.CreateDirectory(keysPath);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
    .SetApplicationName("AtlassianAdminPortal");

// ---- AuthN + AuthZ ------------------------------------------------------------
if (demoMode)
{
    // Plain cookie auth; /signin below issues a simulated Atlassian identity.
    builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
        .AddCookie(options =>
        {
            options.Cookie.Name = ".AtlassianAdminPortal.Auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.LoginPath = "/signin";
            options.AccessDeniedPath = "/AccessDenied";
            options.ExpireTimeSpan = TimeSpan.FromHours(10);
            options.SlidingExpiration = true;
        });
}
else
{
    // Real Atlassian OAuth sign-in + group inheritance.
    builder.Services.AddAtlassianPortalAuth(builder.Configuration);
}

builder.Services.AddAuthorization(options =>
{
    // Everything requires sign-in unless a page explicitly allows anonymous.
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();

    options.AddPolicy(PortalRoles.Admin, policy => policy.RequireRole(PortalRoles.Admin));
    options.AddPolicy(PortalRoles.Requester, policy => policy.RequireRole(PortalRoles.Requester));
});

// ---- HTTP clients & services -------------------------------------------------
builder.Services.AddHttpClient("atlassian-auth", client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
});

if (demoMode)
{
    builder.Services.AddSingleton<IJiraUserClient, DemoJiraUserClient>();
    builder.Services.AddSingleton<IOrgAdminClient, DemoOrgAdminClient>();
}
else
{
    builder.Services.AddHttpClient<JiraUserClient>(client =>
    {
        client.Timeout = TimeSpan.FromSeconds(30);
    });
    builder.Services.AddHttpClient<OrgAdminClient>(client =>
    {
        client.Timeout = TimeSpan.FromSeconds(60);
    });
    builder.Services.AddTransient<IJiraUserClient>(sp => sp.GetRequiredService<JiraUserClient>());
    builder.Services.AddTransient<IOrgAdminClient>(sp => sp.GetRequiredService<OrgAdminClient>());
}

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<SandboxAuditService>();

// ---- Razor Pages --------------------------------------------------------------
builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/Admin", PortalRoles.Admin);
    options.Conventions.AuthorizeFolder("/Requests", PortalRoles.Requester);
    options.Conventions.AuthorizePage("/Projects", PortalRoles.Requester);
    options.Conventions.AllowAnonymousToPage("/AuthError");
    options.Conventions.AllowAnonymousToPage("/SignedOut");
    options.Conventions.AllowAnonymousToPage("/AccessDenied");
    options.Conventions.AllowAnonymousToPage("/Error");
});

var app = builder.Build();

// One honest line at startup so there's never any doubt what's running from where.
app.Logger.LogInformation(
    "Atlassian Admin Portal starting. DemoMode: {DemoMode}. Environment: {Environment}. ContentRoot: {ContentRoot}",
    demoMode, app.Environment.EnvironmentName, app.Environment.ContentRootPath);

app.UseExceptionHandler("/Error");
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

// ---- Sign-in entry point -------------------------------------------------------
if (demoMode)
{
    // Simulated sign-in: a demo admin with sample groups, no Atlassian round-trip.
    app.MapGet("/signin", async (HttpContext http, string? returnUrl) =>
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, "demo-account"),
            new(PortalClaims.AccountId, "demo-account"),
            new(ClaimTypes.Name, "Demo Admin"),
            new(ClaimTypes.Email, "demo.admin@demo.example"),
            new(PortalClaims.CloudId, "demo-cloud-id"),
            new(PortalClaims.SiteName, "Demo Site"),
            new(PortalClaims.SiteUrl, "https://demo-site.atlassian.net"),
            new(PortalClaims.Group, "org-admins"),
            new(PortalClaims.Group, "portal-admins"),
            new(PortalClaims.Group, "jira-software-users"),
            new(ClaimTypes.Role, PortalRoles.Admin),
            new(ClaimTypes.Role, PortalRoles.Requester)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

        var properties = new AuthenticationProperties();
        properties.StoreTokens(new[]
        {
            new AuthenticationToken { Name = "access_token", Value = "demo-access-token" },
            new AuthenticationToken
            {
                Name = "expires_at",
                Value = DateTimeOffset.UtcNow.AddYears(1).ToString("o", CultureInfo.InvariantCulture)
            }
        });

        await http.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            properties);

        var target = string.IsNullOrWhiteSpace(returnUrl) || !returnUrl.StartsWith('/')
            ? "/"
            : returnUrl;
        return Results.Redirect(target);
    }).AllowAnonymous();
}
else
{
    // Cookie scheme redirects here; we bounce to Atlassian OAuth.
    app.MapGet("/signin", (string? returnUrl) =>
        Results.Challenge(
            new AuthenticationProperties
            {
                RedirectUri = string.IsNullOrWhiteSpace(returnUrl) || !returnUrl.StartsWith('/')
                    ? "/"
                    : returnUrl
            },
            new[] { AtlassianAuthExtensions.SchemeName }))
        .AllowAnonymous();
}

app.MapGet("/healthz", () => Results.Text("OK")).AllowAnonymous();

app.MapRazorPages();

app.Run();
