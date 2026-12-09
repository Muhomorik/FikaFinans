# Configuration & Secrets Guide

> Reference for environment variables, secrets, and configuration across FikaFinans.

> **Status: not deployed yet.** This is a placeholder. Sections marked **TODO** get
> filled in as each resource is actually created.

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
| `AzureWebJobsStorage` | Storage for the Functions runtime (`UseDevelopmentStorage=true` locally) | Yes — set by Azure at creation |
| `AzureTables__ServiceUri` | Table endpoint for Managed Identity auth: `https://<your-storage-account>.table.core.windows.net` | No — just a URL |
| `PipelineQueues__queueServiceUri` | Queue endpoint for Managed Identity auth: `https://<your-storage-account>.queue.core.windows.net`. The NAV check timer sends to `pipeline-start` there; a queue trigger with `Connection = "PipelineQueues"` reads the same setting | No — just a URL |
| `NavSync__CompanyFilter` | Company filter for NAV Sync (empty = all companies) | No |
| `NavSync__CheckSchedule` | When the `NavCheck` timer reads YieldRaccoon: NCRONTAB in UTC, e.g. `0 30 6 * * *`; pick a time when YR is already awake | No |
| `YieldRaccoon__Backend__BaseUrl` | YieldRaccoon backend URL: `https://<your-backend>` | No — just a URL |
| `YieldRaccoon__Backend__ApiClientId` | Application (client) ID of the YieldRaccoon backend's API registration: `<api-client-id>` | No — an ID, not a secret |

> **Managed Identity:** Table data access uses `DefaultAzureCredential` with the
> Function App's system-assigned managed identity, so no keys or connection strings are needed.
> See [AZURE-DEPLOYMENT.md](AZURE-DEPLOYMENT.md#storage--security-managed-identity--rbac).
>
> The same identity signs in to the YieldRaccoon backend. It needs the backend API's
> `Funds.Read` app role, assigned once with the CLI. Steps in
> [yieldraccoon-backend-auth.md](yieldraccoon-backend-auth.md#function-app-managed-identity).

## GitHub Actions Secrets (CI/CD)

Stored in GitHub → Repository → Settings → Secrets and variables → Actions.

**TODO:** fill in once the deploy workflows exist.

| Secret | Description | Where to find it |
| --- | --- | --- |
| `<TBD>` | | |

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
