# Deployment Guide — Atlassian Admin Portal

Target: a Windows Server VM on your network; users browse to it with Edge/Chrome.
The app runs as a Windows Service, self-hosted on Kestrel. Published **self-contained**,
so the VM does **not** need any .NET runtime installed.

---

## 0. Local test drive first (no Atlassian setup)

On any machine with the .NET 10 SDK: `cd src\AtlassianAdminPortal` → `dotnet run` →
open http://localhost:5080. Development ships with `"DemoMode": true`: sign-in is simulated
and every tab shows sample data, so you can validate the UI/concept before any of the
setup below. To test **real** sign-in locally, set `"DemoMode": false` in
`appsettings.Development.json`, do § 1a with callback `http://localhost:5080/signin-atlassian`,
and drop the ClientId/Secret + SiteUrl into that same file.

---

## 1. What you set up on the Atlassian side (one time)

### 1a. OAuth app (user sign-in)
1. Go to https://developer.atlassian.com/console/myapps → **Create** → **OAuth 2.0 integration**.
2. **Permissions** → add the **Jira API** → add scopes:
   `read:jira-user`, `read:jira-work`, `write:jira-work` (classic scopes).
3. **Authorization** → set the callback URL to your portal's address + callback path, e.g.
   `https://portal.yourdomain.local:8443/signin-atlassian`
   (or `http://SERVERNAME:8080/signin-atlassian` during a pilot). **It must match exactly.**
4. Copy the **Client ID** and **Secret** into config (below).

> `offline_access` (refresh tokens) is requested automatically by the app at sign-in;
> you don't add it in the console.

### 1b. Org API key (admin tabs)
1. admin.atlassian.com → your organization → **Settings → API keys** → create a key.
2. Copy the key into `Atlassian:OrgApiKey`. Note the expiry Atlassian assigns — the
   portal's own Tokens & Keys tab will show it once running.

### 1c. IDs you need
- **OrgId** — the GUID in admin.atlassian.com URLs: `admin.atlassian.com/o/{orgId}/...`
- **DirectoryId** — used by the Organizations v2 user APIs (Admins tab). It appears in
  admin.atlassian.com URLs / API examples for your directory. If unsure, deploy without it
  first: the **Diagnostics** tab tells you exactly which call fails, and everything else works.

### 1d. Groups for portal roles
Decide which Atlassian group(s) mean "portal admin" (e.g. `org-admins`, or a purpose-made
`portal-admins` group) and put them in `Authorization:AdminGroups`. Everyone else who can
sign in to the site gets requester access when `RequesterGroups` is `["*"]`, or restrict it
to specific groups.

---

## 2. Network requirements

| From | To | Port | Why |
|---|---|---|---|
| VM | `auth.atlassian.com`, `api.atlassian.com` | 443 outbound | OAuth + all API calls |
| User desktops | the VM | your chosen port (8080/8443) | the portal itself |
| User desktops | `auth.atlassian.com` | 443 | the Atlassian login page |

No inbound access from the internet is needed anywhere.

---

## 3. Build & install

On any machine with the **.NET 10 SDK** (or the VM itself):

```powershell
git clone <your-repo> ; cd AtlassianAdminPortal
# Publish + install + firewall + start, all in one (elevated PowerShell on the VM):
.\scripts\install-service.ps1
```

Or manually:

```powershell
dotnet publish src\AtlassianAdminPortal\AtlassianAdminPortal.csproj `
    -c Release -r win-x64 --self-contained true -o C:\Services\AtlassianAdminPortal
sc.exe create AtlassianAdminPortal binPath= "C:\Services\AtlassianAdminPortal\AtlassianAdminPortal.exe" start= auto
sc.exe failure AtlassianAdminPortal reset= 86400 actions= restart/5000/restart/15000/restart/60000
New-NetFirewallRule -DisplayName "AtlassianAdminPortal" -Direction Inbound -Action Allow -Protocol TCP -LocalPort 8080
sc.exe start AtlassianAdminPortal
```

### 3a. Configuration (secrets stay on the VM)
Create `C:\Services\AtlassianAdminPortal\appsettings.Production.json` — it overrides
`appsettings.json` and is **not** in source control:

```json
{
  "Atlassian": {
    "SiteUrl": "https://yourcompany.atlassian.net",
    "OrgId": "xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx",
    "DirectoryId": "xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx",
    "OrgApiKey": "<org api key>",
    "OAuth": {
      "ClientId": "<oauth client id>",
      "ClientSecret": "<oauth client secret>"
    }
  },
  "Authorization": {
    "AdminGroups": [ "org-admins", "portal-admins" ],
    "RequesterGroups": [ "*" ]
  }
}
```

Lock it down: `icacls` the file so only Administrators and the service account can read it.
The service runs as LocalSystem by default; a dedicated low-privilege account is better —
grant it read on the install folder and write on `C:\ProgramData\AtlassianAdminPortal` and
the install folder's `App_Data` (sandbox audit log).

Restart after config changes: `Restart-Service AtlassianAdminPortal`.

### 3b. HTTPS (recommended once past the pilot)
Get a cert your desktops trust (internal CA is ideal) as a PFX, then in
`appsettings.Production.json`:

```json
{
  "Kestrel": {
    "Endpoints": {
      "Https": {
        "Url": "https://0.0.0.0:8443",
        "Certificate": { "Path": "C:\\Services\\certs\\portal.pfx", "Password": "<pfx password>" }
      }
    }
  }
}
```

Kestrel can also read from the Windows cert store:

```json
"Certificate": { "Subject": "portal.yourdomain.local", "Store": "My", "Location": "LocalMachine" }
```

Update the OAuth app's callback URL to the HTTPS address, open the new firewall port,
and remove the HTTP endpoint when you're done.

---

## 4. First run checklist

1. Browse to the portal → you're bounced to Atlassian → sign in → consent → you land on the dashboard.
2. Dashboard shows your groups; an `AdminGroups` member sees the admin tabs.
3. Open **Diagnostics** (admin) — every row should be PASS; failures name the exact setting to fix.
4. **Tokens & Keys / Admins** populate from your org.
5. Submit a test request → issue appears in the target Jira project, reported by you.

## 5. Troubleshooting

| Symptom | Likely cause |
|---|---|
| Atlassian error page at sign-in ("invalid redirect_uri") | Callback URL on the OAuth app doesn't exactly match the portal address + `/signin-atlassian`. |
| "no access to <site>" error after sign-in | The account isn't a user of the configured `SiteUrl`. |
| "none of your groups are permitted" | `Authorization` groups don't match any of the user's Atlassian groups (names are matched case-insensitively). |
| Tokens/Admins tabs error 401/403 | Org API key wrong, expired, or lacks org admin scope. |
| Admins tab 404/400 | Wrong `DirectoryId` — check Diagnostics. |
| Service won't start | Check Windows Event Viewer → Application log (the app logs there as a service). |
| Sign-in loops on a plain-HTTP pilot | Use the server's hostname (not localhost from another machine) and confirm the callback URL matches the address in the browser. |

Logs: **Event Viewer → Windows Logs → Application**, source `AtlassianAdminPortal` (or `.NET Runtime`).
Health endpoint for monitoring: `GET /healthz` (anonymous, returns `OK`).

## 6. Updating

```powershell
Stop-Service AtlassianAdminPortal
# re-publish / copy new binaries over the install dir (config + App_Data are preserved)
Start-Service AtlassianAdminPortal
```
