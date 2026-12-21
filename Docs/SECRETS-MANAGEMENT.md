# Configuration & Secrets Guide

> Reference for environment variables, secrets, and configuration across FikaFinans.
>
> **Status: partly deployed (2026-12-20).** The storage account, the Function App and the Static
> Web App exist, and the Function App's app settings and the GitHub Actions secrets and variables
> below are set. The first deploy from GitHub Actions ran on 2026-12-20.

## Instructions for AI Agents

**CRITICAL:** When editing this document, AI assistants MUST verify before saving:

- [ ] No real Azure resource names — use `<your-...>` placeholders
- [ ] No real endpoint URLs — use `<your-...>` placeholders
- [ ] No API keys, tokens, or secrets in plain text

## FikaFinans WPF Configuration

The WPF app keeps its settings in JSON files under the user profile. Secrets such as
the Foundry key and the backend key are stored there as **plain text**. Don't copy that
folder anywhere shared.

The YieldRaccoon backend needs no key: you sign in with Microsoft Entra ID on
Settings → NAV Sync, and the tokens are kept in Azure.Identity's DPAPI-encrypted cache.
See [yieldraccoon-backend-auth.md](yieldraccoon-backend-auth.md).

Every file, key and default is listed in [data-locations.md](data-locations.md), the
source of truth. It isn't repeated here.

### Authentication

Azure access uses **DefaultAzureCredential**, so no API key is needed.

The recommended approach for local development is **Azure CLI**:

```bash
# Install Azure CLI (one-time)
winget install Microsoft.AzureCLI

# Log in with your Azure account
az login
```

After `az login`, DefaultAzureCredential picks up your credentials automatically.

> **Troubleshooting:** If you get `CredentialUnavailableException`, no valid credential was found.
> The most common fixes:
>
> 1. **Install Azure CLI** and run `az login`. This is the most reliable method.
> 2. **Re-authenticate in Visual Studio**: Tools → Options → Azure Services Authentication → re-authenticate
> 3. **Check your account**: the Azure account must have access to the resource

## Azure Functions App Settings (Production)

Set in Azure Portal → Function App → **Environment variables**, or locally in
`FikaFinans.FunctionApp/local.settings.json` (gitignored).

| Setting | Description | Sensitive? |
| --- | --- | --- |
| `AzureWebJobsStorage` | Locally only: `UseDevelopmentStorage=true` (Azurite). Not set in Azure, which uses the keyless settings below | No — Azurite's well-known value |
| `AzureWebJobsStorage__blobServiceUri`, `__queueServiceUri`, `__tableServiceUri` | The Functions runtime's own storage (timer locks, deployment package): `https://<your-storage-account>.{blob,queue,table}.core.windows.net`. Set by the portal at creation | No — just URLs |
| `AzureWebJobsStorage__credential` | `managedidentity`: the runtime signs in to its storage keylessly. Set by the portal | No |
| `AzureWebJobsStorage__clientId` | Client ID of the user-assigned identity the runtime uses; same value as `AZURE_CLIENT_ID`. Set by the portal | No — an ID, not a secret |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | Where logs go; `Program.cs` turns the Azure Monitor exporter on only when it's set. Set by the portal (Monitoring tab, authentication **Secrets**) | Low — it can only send telemetry, not read it |
| `AZURE_CLIENT_ID` | Client ID of the Function App's user-assigned managed identity, so `DefaultAzureCredential` uses it for tables, queues and YieldRaccoon | No — an ID, not a secret |
| `AzureTables__ServiceUri` | Table endpoint for Managed Identity auth: `https://<your-storage-account>.table.core.windows.net` | No — just a URL |
| `PipelineQueues__queueServiceUri` | Queue endpoint for Managed Identity auth: `https://<your-storage-account>.queue.core.windows.net`. The NAV check timer sends to `pipeline-start` there; a queue trigger with `Connection = "PipelineQueues"` reads the same setting | No — just a URL |
| `NavSync__CompanyFilter` | Company filter for NAV Sync (empty = all companies). Not set in Azure: missing means `Schroder` | No |
| `NavSync__CheckSchedule` | When the `NavCheck` timer reads YieldRaccoon: NCRONTAB, always UTC on Flex Consumption: `0 0 19 * * *` (daily 19:00 UTC, at least one hour after YR's 19:00 Swedish-time job; see [AZURE-DEPLOYMENT.md](AZURE-DEPLOYMENT.md#when-the-nav-check-runs)) | No |
| `YieldRaccoon__Backend__BaseUrl` | YieldRaccoon backend URL: `https://<your-backend>` | No — just a URL |
| `YieldRaccoon__Backend__ApiClientId` | Application (client) ID of the YieldRaccoon backend's API registration: `<api-client-id>` | No — an ID, not a secret |

> **Managed Identity:** Table, queue and YieldRaccoon access use `DefaultAzureCredential` with the
> Function App's **user-assigned** managed identity, picked by `AZURE_CLIENT_ID`, so no keys or
> connection strings are needed.
> See [AZURE-DEPLOYMENT.md](AZURE-DEPLOYMENT.md#storage--security-managed-identity--rbac).
>
> The same identity signs in to the YieldRaccoon backend. It needs the backend API's
> `Funds.Read` app role, assigned once with the CLI. Steps in
> [yieldraccoon-backend-auth.md](yieldraccoon-backend-auth.md#function-app-managed-identity).

## GitHub Actions Secrets (CI/CD)

Stored in GitHub → Repository → Settings → Secrets and variables → Actions.

| Name | Kind | Used by | Description | Where to find it | Status |
| --- | --- | --- | --- | --- | --- |
| `AZURE_STATIC_WEB_APPS_API_TOKEN` | Secret | `deploy-frontend.yml` | Lets the workflow upload the site. **Sensitive**: anyone with it can overwrite the site | Static Web App → **Overview → Manage deployment token** (reset it there if it leaks) | ✅ 2026-12-20 |
| `NEXT_PUBLIC_API_URL` | Variable | `deploy-frontend.yml` | Function App URL the browser calls, `https://<your-function-app>.azurewebsites.net`, no `/api`, no trailing slash; baked into the public JS bundle, so not a secret | Function App → **Overview → Default domain** | ✅ 2026-12-20 |
| `AZURE_CLIENT_ID` | Secret | `deploy-functionapp.yml` | Client ID of the **deploy** identity (not the Function App's runtime identity) | the deploy identity → **Overview** | ✅ 2026-12-20 |
| `AZURE_TENANT_ID` | Secret | `deploy-functionapp.yml` | Entra tenant ID | the deploy identity → **Overview**, or `az account show` | ✅ 2026-12-20 |
| `AZURE_SUBSCRIPTION_ID` | Secret | `deploy-functionapp.yml` | Subscription that holds the Function App | `az account show` | ✅ 2026-12-20 |
| `AZURE_FUNCTIONAPP_NAME` | Variable | `deploy-functionapp.yml` | `<your-function-app>` | Function App → **Overview** | ✅ 2026-12-20 |

The three `AZURE_*_ID` values are IDs, not passwords: OIDC needs no stored secret. They're kept as
secrets only so they're masked in the run logs. See
[AZURE-DEPLOYMENT.md](AZURE-DEPLOYMENT.md#function-app-deploy-oidc-no-publish-profile).

## Security Best Practices

### Do

- Use Azure CLI (`az login`) for local development authentication
- Use User Secrets or the gitignored `local.settings.json` locally (never commit to Git)
- Use Azure Key Vault for production (secure, centralized)
- Use DefaultAzureCredential (no API keys in code)
- Grant least privilege access

### Don't

- Commit secrets to Git (check `.gitignore`)
- Hardcode endpoints or API keys in source code
- Share settings files or User Secrets between developers
- Log secret values

---

## Additional Resources

- [.NET User Secrets Documentation](https://learn.microsoft.com/aspnet/core/security/app-secrets)
- [DefaultAzureCredential Documentation](https://learn.microsoft.com/dotnet/api/azure.identity.defaultazurecredential)
- [DefaultAzureCredential Troubleshooting](https://aka.ms/azsdk/net/identity/defaultazurecredential/troubleshoot)
- [Azure CLI Installation](https://learn.microsoft.com/cli/azure/install-azure-cli)
- [Azure Key Vault Overview](https://learn.microsoft.com/azure/key-vault/general/overview)
