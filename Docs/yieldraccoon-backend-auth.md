# Signing in to the YieldRaccoon backend

How FikaFinans gets a Microsoft Entra ID token for the YieldRaccoon backend's
`GET /api/fund-nav/latest`, in both hosts. Where each setting is stored is on
[data-locations.md](./data-locations.md).

The backend side (API registration, app role, how tokens are checked) is documented in the
backend repo: `docs/ENTRA-CLIENT-INTEGRATION.md` and `docs/BackendAuthOverview.md`.

## At a glance

Both hosts sign in to the tenant the backend's API is registered in. Neither stores a secret.

| | Function App | WPF |
| --- | --- | --- |
| Who is signed in | the app itself (managed identity) | you |
| How | automatic, nothing to click | **Sign in…** on Settings → NAV Sync, once |
| Credential | `DefaultAzureCredential` | `InteractiveBrowserCredential` (public client) |
| Scope | `api://<api-client-id>/.default` | `api://<api-client-id>/Funds.Read.Delegated` |
| Needs in Entra | the `Funds.Read` app role on the identity | a client app registration, authorized for the scope; your user holds `Funds.Read` |
| Settings | `BaseUrl`, `ApiClientId` | `baseUrl`, `tenantId`, `apiClientId`, `clientAppId` |

None of the IDs are secrets: they only say *where* to sign in. Keep them out of the
repo anyway. They live in `yieldraccoon.json` and the Function App's App Settings.

## Values you need

| Value | Placeholder | Where to find it |
| --- | --- | --- |
| Tenant ID | `<tenant-id>` | Entra ID → **Overview** → *Tenant ID*, or `az account show --query tenantId -o tsv` |
| API client ID | `<api-client-id>` | Entra ID → **App registrations** → the backend's API → *Application (client) ID* |
| Client app ID (WPF only) | `<client-app-id>` | Entra ID → **App registrations** → FikaFinans' own registration (below) → *Application (client) ID* |
| Backend base URL | `https://<your-backend>` | the backend App Service → **Overview** → *Default domain*; or `https://localhost:<port>` when it runs locally |

## Function App: managed identity

No sign-in step. Azure gives the Function App its own identity in the tenant, and
`DefaultAzureCredential` picks it up.

```mermaid
sequenceDiagram
    participant F as Function App
    participant MI as Managed identity endpoint
    participant B as YieldRaccoon backend
    F->>MI: token for api://<api-client-id>/.default
    MI-->>F: app-only token, roles: Funds.Read
    F->>B: GET /api/fund-nav/latest + Bearer token
    B-->>F: 200 { readAt, funds[] }
```

### One-time setup

1. *Function App* → **Settings → Identity → User assigned**: the identity made when the app was
   created with managed identity authentication (see
   [AZURE-DEPLOYMENT.md](AZURE-DEPLOYMENT.md#one-identity-for-everything)). Note its
   *Object (principal) ID*, and set its *Client ID* as the App Setting `AZURE_CLIENT_ID`.
2. Give that identity the `Funds.Read` app role. The portal can't do this for a managed
   identity: *Enterprise applications → Users and groups* offers only users and groups, and
   *Grant admin consent* needs an app registration, which a managed identity doesn't have
   ([Microsoft Learn](https://learn.microsoft.com/entra/identity/managed-identities-azure-resources/assign-app-role-managed-identity-azure-cli)).
   So it's one Microsoft Graph call. PowerShell, with the body in a file so the JSON quoting
   survives:

   ```powershell
   $apiAppId = "<api-client-id>"
   $miObjId  = "<managed-identity-object-id>"

   $apiSpId = az ad sp show --id $apiAppId --query id -o tsv
   $roleId  = az ad sp show --id $apiAppId --query "appRoles[?value=='Funds.Read'].id" -o tsv

   $bodyFile = Join-Path $env:TEMP "funds-read.json"
   @{ principalId = $miObjId; resourceId = $apiSpId; appRoleId = $roleId } |
     ConvertTo-Json | Set-Content -Path $bodyFile -Encoding utf8
   az rest --method POST `
     --uri "https://graph.microsoft.com/v1.0/servicePrincipals/$apiSpId/appRoleAssignedTo" `
     --headers "Content-Type=application/json" --body "@$bodyFile"
   Remove-Item $bodyFile
   ```

   The reply names the identity in `principalDisplayName`. Afterwards the portal does list it,
   under *Enterprise applications → (the API) → Users and groups*. The same in Git Bash:

   ```bash
   API_APP_ID="<api-client-id>"
   MI_OBJECT_ID="<managed-identity-object-id>"

   API_SP_ID=$(az ad sp show --id "$API_APP_ID" --query id -o tsv)
   ROLE_ID=$(az ad sp show --id "$API_APP_ID" --query "appRoles[?value=='Funds.Read'].id" -o tsv)

   az rest --method POST \
     --uri "https://graph.microsoft.com/v1.0/servicePrincipals/$API_SP_ID/appRoleAssignedTo" \
     --body "{\"principalId\":\"$MI_OBJECT_ID\",\"resourceId\":\"$API_SP_ID\",\"appRoleId\":\"$ROLE_ID\"}"
   ```

3. Set the App Settings `YieldRaccoon__Backend__BaseUrl` and `YieldRaccoon__Backend__ApiClientId`.

> [!NOTE]
> Managed identity tokens are cached for up to 24 hours, so a new role assignment can take
> that long to show up. Assign the role early.

### Running the Function App locally

Locally `DefaultAzureCredential` falls back to your `az login --tenant <tenant-id>`. The token is
then issued *to the Azure CLI* on your behalf, which only works if the backend's API
registration pre-authorizes the Azure CLI's client ID. Without that you get a consent error.
The WPF sign-in is the easier way to test against a local backend.

## WPF: sign in once in the browser

WPF is a *public client*: it signs you in as yourself and holds no secret.

```mermaid
sequenceDiagram
    actor U as You
    participant W as FikaFinans (WPF)
    participant E as Entra ID (login.microsoftonline.com/<tenant-id>)
    participant B as YieldRaccoon backend
    U->>W: Settings → NAV Sync → Sign in…
    W->>E: browser sign-in, scope Funds.Read.Delegated
    U->>E: sign in with your account
    E-->>W: token (scp: Funds.Read.Delegated, roles: Funds.Read)
    W->>W: save which account + encrypted token cache
    W->>B: GET /api/fund-nav/latest + Bearer token
    B-->>W: 200 { readAt, funds[] }
```

### One-time setup in Entra

1. **App registrations → New registration**: name it e.g. *FikaFinans desktop*. Under
   **Authentication**, add platform **Mobile and desktop applications** with redirect URI
   `http://localhost`. Add **no** secret or certificate. Its *Application (client) ID* is the
   **Client app ID**.
2. The backend's API → **Expose an API** → **Authorized client applications**: add the client
   app ID and tick `Funds.Read.Delegated`.
3. **Enterprise applications** → the backend's API → **Users and groups**: assign your user the
   `Funds.Read` role.

### In FikaFinans

1. Settings → NAV Sync → **YieldRaccoon source**: fill in the backend URL, Tenant ID, API client ID
   and Client app ID.
2. Click **Sign in…**. The browser opens at your tenant's sign-in page; sign in there.
3. The line under the buttons and the main window's status bar show *signed in as …*.
4. **Save** keeps the IDs. Sign in itself works with the values as typed, before saving.

After that, starts are silent: tokens refresh in the background. The browser only opens again
when you click **Sign in…**. Background reads never open it. When the sign-in has expired, they
fail with "Sign in on Settings → NAV Sync" and the status bar says *sign-in expired*.

### What is stored, and where

| What | Where | Secret? |
| --- | --- | --- |
| The IDs and base URL | `%LOCALAPPDATA%\FikaFinans\yieldraccoon.json` → `backend` | No |
| Which account signed in (`AuthenticationRecord`) | `%LOCALAPPDATA%\FikaFinans\yieldraccoon-auth.json` | No |
| Access and refresh tokens | Azure.Identity's token cache `FikaFinans.YieldRaccoon`, encrypted with Windows DPAPI | Yes, but encrypted and tied to your Windows account |

**Sign out** deletes `yieldraccoon-auth.json`. The encrypted cache, and the browser's own
Microsoft session, can remain, so the next **Sign in…** may go through without a password.

## Which source is active

Signing in doesn't change where data comes from. That is `YieldRaccoonSource`, set in code:
WPF reads YieldRaccoon's SQLite file, the Function App reads the backend. See
[data-locations.md](./data-locations.md#which-host-reads-what).

## Troubleshooting

Call `GET /api/entra/whoami` with the same token first. It shows the caller type, roles and
scopes the backend sees.

| Symptom | Cause | Fix |
| --- | --- | --- |
| `AADSTS50011` redirect URI mismatch (WPF) | `http://localhost` missing on the client registration | Step 1 of the WPF setup |
| `AADSTS65001` consent / not authorized (WPF) | the client app isn't authorized for `Funds.Read.Delegated` | Step 2 of the WPF setup |
| 401 from the backend | not signed in, wrong tenant or API client ID, or Entra not configured on the backend | check the IDs; sign in again |
| 403 from the backend | signed in, but without the `Funds.Read` role | WPF step 3, or the Function App role assignment; wait up to 24 h for a managed identity |
| 503 from the backend | the backend's fund database isn't configured | backend side |
| "Sign-in expired" in the status bar (WPF) | the refresh token is gone | **Sign in…** again |
