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
the Foundry key, the backend key and the YieldRaccoon backend key are stored there as
**plain text**. Don't copy that folder anywhere shared.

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
| `NavSync__CompanyFilter` | Company filter for NAV Sync (empty = all companies) | No |
| `YieldRaccoon__Backend__BaseUrl` | YieldRaccoon backend URL: `https://<your-backend>` | No — just a URL |
| `YieldRaccoon__Backend__ApiKey` | YieldRaccoon backend API key | **Yes — rotate if leaked** |

> **Managed Identity:** Table data access uses `DefaultAzureCredential` with the
> Function App's system-assigned managed identity, so no keys or connection strings are needed.
> See [AZURE-DEPLOYMENT.md](AZURE-DEPLOYMENT.md#storage--security-managed-identity--rbac).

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
