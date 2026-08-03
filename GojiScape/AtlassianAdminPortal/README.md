# Atlassian Admin Portal

An intermediate Atlassian admin portal: a C# (ASP.NET Core, .NET 10 LTS) web app that runs as a
**Windows Service** on a Windows Server VM. Users on the network open it in Edge/Chrome, sign in
with their **Atlassian Cloud account**, and the portal **inherits their Atlassian group
memberships** to decide what they can do — nothing is provisioned in the portal itself.

| Tab | Who | What it does |
|---|---|---|
| Dashboard | everyone signed in | Your identity, groups, roles, config health |
| Projects | requesters + admins | Live Jira project list, using *your* Jira permissions |
| Requests | requesters + admins | Form-based **Jira** ticket creation (never JSM) — configurable request types |
| Tokens & Keys | admins | Status of all user API tokens + admin API keys (active / expiring ≤30d / expired) |
| Admins | admins | Org directory users and their admin levels (org admin, user access admin, ...) |
| Sandboxes | admins | Initiate sandbox refreshes: audit trail + optional tracking ticket + deep link to execute (Atlassian has no public refresh API — see docs/ARCHITECTURE.md) |
| Diagnostics | admins | Live-tests every Atlassian integration and shows raw responses |

## Design constraints honored

- **Locked-down friendly**: server-rendered Razor Pages, no CDN references, no JavaScript
  framework, no WebSockets; everything the browser loads comes from the portal itself.
- **Zero third-party dependencies**: the only NuGet package is Microsoft's
  `Microsoft.Extensions.Hosting.WindowsServices`. OAuth, cookies, and JSON are all in-box.
- **Self-contained publish**: the VM needs no .NET runtime installed.
- Two credential planes: users act with **their own OAuth token** (Jira browsing/requests);
  the server's **org API key** powers the admin tabs and never reaches the browser.

## Try it in 5 minutes — demo mode, zero Atlassian config

Demo mode fakes the sign-in (you become "Demo Admin") and fills every tab with sample
data, so you can view the portal and iterate on the UI before doing any configuration.

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
   (`winget install Microsoft.DotNet.SDK.10`).
2. `cd src\AtlassianAdminPortal` then `dotnet run`
3. Open **http://localhost:5080** — you land on the dashboard already signed in; a purple
   banner reminds you it's demo data.

`dotnet run` uses the Development profile, which ships with `"DemoMode": true`. Edit
`wwwroot/css/site.css`, the `Pages/*.cshtml` views, or `appsettings.Development.json`
(request types, sandboxes) and just refresh/re-run — that's the whole UI iteration loop.

## Going live

1. Register the OAuth app + create an org API key — see **docs/DEPLOYMENT.md § 1**.
2. Build & install on the VM (elevated PowerShell): `.\scripts\install-service.ps1`
3. Put your settings in `appsettings.Production.json` next to the exe (`DemoMode` stays `false` outside Development).
4. Browse to `http://<server>:8080/`, sign in, open **Diagnostics**, fix anything red.

Full instructions, HTTPS setup, and troubleshooting: **docs/DEPLOYMENT.md**.
Architecture, API mapping, and security posture: **docs/ARCHITECTURE.md**.

## Repo layout

```
src/AtlassianAdminPortal/    the app (Razor Pages, net10.0)
docs/                        ARCHITECTURE.md, DEPLOYMENT.md
scripts/install-service.ps1  publish -> Windows Service -> firewall -> start
```

## Building without the script

```powershell
dotnet publish src/AtlassianAdminPortal/AtlassianAdminPortal.csproj -c Release -r win-x64 --self-contained true -o publish
```

> Targeting note: built for .NET 10 (LTS). If your toolchain is pinned to .NET 8/9, change
> `TargetFramework` in the csproj and the `Microsoft.Extensions.Hosting.WindowsServices`
> version to match — no code changes needed.
