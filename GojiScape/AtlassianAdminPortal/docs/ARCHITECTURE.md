# Atlassian Admin Portal — Architecture

**What it is:** an ASP.NET Core (.NET 10 LTS) web app that runs as a Windows Service on a Windows Server VM. Users on the LAN open it in Edge/Chrome. It signs users in with their Atlassian Cloud account (OAuth 2.0), inherits their Atlassian group memberships to decide what they can see, and gives admins operational tabs (token/key statuses, admins & levels, sandbox refreshes, projects) plus a Jira-only request portal for everyone else.

## Stack decisions (and why)

| Decision | Choice | Rationale |
|---|---|---|
| Framework | ASP.NET Core **Razor Pages**, .NET 10 (LTS, supported to Nov 2028) | Pure server-rendered HTML — works in default Edge/Chrome on locked-down machines. No WebSockets (Blazor Server needs them), no JS build chain, no CDN references; all assets served by the app itself. |
| Dependencies | **Zero third-party NuGet packages.** Only `Microsoft.Extensions.Hosting.WindowsServices` (official MS package for Windows Service hosting) | Locked-down environments often restrict package feeds. Everything else (OAuth handler, cookies, JSON) is in the shared framework. |
| Hosting | Kestrel self-hosted, `UseWindowsService()`, HTTPS on a configurable port | Copy publish folder → `sc.exe create` → done. No IIS dependency. Self-contained publish means the VM needs **no .NET runtime installed**. |
| UI | Hand-written CSS (`wwwroot/css/site.css`), near-zero JavaScript | Nothing fetched from the internet by the browser except Atlassian's login page during OAuth. |

## Identity & permission inheritance

1. User hits the portal → redirected to **auth.atlassian.com** (OAuth 2.0 authorization-code flow, scopes: `read:jira-user read:jira-work write:jira-work offline_access`).
2. On callback the app calls `GET https://api.atlassian.com/oauth/token/accessible-resources` to resolve the configured site's **cloudId**, then `GET /ex/jira/{cloudId}/rest/api/3/myself?expand=groups` to read the user's **Atlassian groups** (only needs "access Jira" permission — users can always read their own groups).
3. Groups are mapped to portal roles from config:
   - `Authorization:AdminGroups` (e.g. `org-admins`, `site-admins`) → **PortalAdmin** role → admin tabs.
   - `Authorization:RequesterGroups` (default `*` = any authenticated site user) → **Requester** role → request portal + projects.
4. Identity lives in an encrypted auth cookie; access tokens are refreshed silently with the rotating refresh token (Atlassian access tokens last ~1 h). Group membership is re-read on each token refresh, so permission changes in Atlassian propagate without re-login.

Result: *nothing is provisioned in the portal itself* — remove someone from the Atlassian group and their portal access follows.

## Two credential planes

| Plane | Credential | Used for |
|---|---|---|
| **User context** | The signed-in user's OAuth access token | Project browsing and Jira issue creation — so Jira permissions are enforced as *that user* and the reporter is set correctly. |
| **Org-admin context** | An **org API key** (admin.atlassian.com → Settings → API keys), stored server-side only | Admin tabs: token/key inventory, org users & admin roles. Never exposed to browsers; pages behind it require the PortalAdmin role. |

## Feature → API mapping (verified July 2026)

| Tab | API | Endpoints |
|---|---|---|
| **Tokens/Keys** | API Access REST API, base `https://api.atlassian.com/admin/api-access/v1` (Bearer = org API key) | `GET /orgs/{orgId}/api-tokens` (+`/count`) — user API tokens with `createdAt`, `expiresAt`, `lastActiveAt`; `GET /orgs/{orgId}/api-keys` (+`/count`) — admin API keys incl. `scopes`; revoke endpoints exist if you later want kill buttons. Portal computes status: Active / Expiring soon (≤30 d) / Expired. |
| **Admins** | Organizations REST API **v2** (v1 user/group APIs were sunset June 30 2026) | `GET /admin/v2/orgs/{orgId}/directories/{directoryId}/users` + per-user `GET .../users/{accountId}/role-assignments` → org admin / user-access admin / product admin levels. Fetched per visible page, cached 10 min. |
| **Sandboxes** | **No public REST API exists for sandbox create/refresh** (confirmed against the Cloud Admin changelog through July 2026 — nothing shipped). | Tab lists configured sandboxes, an **Initiate refresh** action writes an audit record (who/when/why), optionally auto-creates a tracking Jira issue, and deep-links the admin straight to `admin.atlassian.com/o/{orgId}/sandbox` to execute. If Atlassian ships the API, `SandboxService` is the one seam to swap. |
| **Projects** | Jira platform REST v3 via `https://api.atlassian.com/ex/jira/{cloudId}` (user token) | `GET /rest/api/3/project/search` — paginated, searchable; shows exactly the projects the signed-in user may browse. |
| **Request portal** | Jira platform REST v3 (user token) | Config-defined request types (project, issue type, field template) render as forms; submit → `POST /rest/api/3/issue` (description built as ADF). Jira Software only — no JSM endpoints anywhere. |
| **Diagnostics** (admin) | All of the above | One page that live-tests each integration and shows raw first-page JSON — for fast setup and for adapting if Atlassian evolves response shapes. |

## Project layout

```
AtlassianAdminPortal.sln
src/AtlassianAdminPortal/
  Program.cs                  — hosting, auth pipeline, DI, Kestrel/Windows Service
  Options/PortalOptions.cs    — typed config (Atlassian, Authorization, RequestTypes, Sandboxes)
  Auth/                       — OAuth wiring, group→role claims, silent token refresh
  Services/                   — JiraUserClient, OrgAdminClient, SandboxAuditService, ADF builder
  Pages/                      — Index, Projects, Requests/*, Admin/{Tokens,Admins,Sandboxes,Diagnostics}
  wwwroot/css/site.css        — self-hosted styling, no CDN
docs/                         — DEPLOYMENT.md (VM + Atlassian setup), this file
scripts/install-service.ps1   — publish → service install → firewall rule
```

## Security posture

- All pages require authentication (fallback policy); admin tabs additionally require the PortalAdmin role. CSRF antiforgery on every POST. Cookies: HttpOnly, Secure, SameSite=Lax.
- Data Protection keys persisted to `%ProgramData%\AtlassianAdminPortal\keys` so sessions survive service restarts.
- Secrets (`OAuth ClientSecret`, `OrgApiKey`) live in `appsettings.Production.json` on the VM (ACL it to the service account) — never in source control.
- Outbound HTTPS needed from the VM to `auth.atlassian.com` and `api.atlassian.com` only. Browsers on the LAN need `auth.atlassian.com` for login.

## Demo mode

`"DemoMode": true` (default in the Development profile, i.e. plain `dotnet run`) swaps the two
Atlassian clients for sample-data implementations behind `IJiraUserClient`/`IOrgAdminClient` and
replaces the OAuth challenge with a simulated "Demo Admin" sign-in. Every tab renders with
realistic fake data and a banner marks the mode — built for iterating on UI/concept before any
Atlassian configuration exists. Production config ships with it off.

## Known constraints

- Sandbox refresh is a guided/audited action, not fully automatic (no public Atlassian API — see above).
- The Admins tab needs the org **directoryId** (visible in admin.atlassian.com URLs; Diagnostics page validates it).
- "Projects" shows the *user's* view of Jira. An org-wide project inventory would need a service-account Jira token — noted as a possible v2.
