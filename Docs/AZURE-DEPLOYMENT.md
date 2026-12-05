# Azure Deployment Guide

Guide for deploying FikaFinans resources to Azure.

> **Status: not deployed yet.** This is a placeholder. Sections marked **TODO** get
> filled in as each resource is actually created.

## Instructions for AI Agents

**CRITICAL:** When editing this document, AI assistants MUST verify before saving:

- [ ] No real Azure resource names — use `<your-...>` placeholders
- [ ] No real endpoint URLs — use `<your-...>` placeholders
- [ ] No API keys, tokens, or secrets in plain text

## Resource Group and Cost Management

All resources will live in a dedicated resource group: `<your-resource-group>`

**TODO:** budget alert (threshold, alert percentages) and an estimated monthly cost table.

## Microsoft Foundry (Azure AI Foundry)

> In the Azure Portal, search for **"Microsoft Foundry"** (rebranded from Azure AI Foundry).

**TODO:** resource setup, project, model deployments.

### Authentication and Endpoints

FikaFinans uses **DefaultAzureCredential**, so no API keys are needed for Foundry or Storage.

- **Locally**: Azure CLI (`az login`)
- **Azure Functions**: System-assigned Managed Identity

| Value | Where to find it |
| --- | --- |
| Project endpoint | Foundry portal → project overview → "Microsoft Foundry project endpoint": `https://<your-ai-resource>.services.ai.azure.com/api/projects/<your-project>` |

### Foundry — Security (Managed Identity + RBAC)

**TODO:** roles the Function App's managed identity needs on `<your-ai-resource>`.

## Storage Account

Azure Tables for the pipeline's per-fund state.

**TODO:** create steps (Portal + CLI), region, redundancy, cost.

### Storage — Security (Managed Identity + RBAC)

Table data access is keyless: there's no storage key or connection string anywhere.

- The Function App gets a **system-assigned managed identity**.
- The identity needs the **Storage Table Data Contributor** role on `<your-storage-account>`.
- The Function App reads the table endpoint from the `AzureTables__ServiceUri` app setting:
  `https://<your-storage-account>.table.core.windows.net`
- Locally it signs in with your `az login`.

### Tables

| Table | Purpose |
| --- | --- |
| `IsinProgress` | Per-fund pipeline state, same rows and columns as `fikafinans.db`'s `IsinProgress` table |

Only `IsinProgress` is in Azure so far. See [data-locations.md](data-locations.md#function-app).

## Function App (FikaFinans.FunctionApp)

**TODO:** hosting plan, runtime (.NET isolated), create steps, cost.

App settings are listed in
[SECRETS-MANAGEMENT.md](SECRETS-MANAGEMENT.md#azure-functions-app-settings-production).

## CI/CD (GitHub Actions)

**TODO:** workflows, branch protection, publish profile setup.

See [SECRETS-MANAGEMENT.md](SECRETS-MANAGEMENT.md#github-actions-secrets-cicd) for required secrets.

## Existing Services (Shared Backend)

These services are already deployed and shared with [SemanticKernel-FundDocsQnA](https://github.com/Muhomorik/SemanticKernel-FundDocsQnA-dotnet-nextjs):

- **Azure App Service F1** (free tier) -- Backend API
- **Azure Static Web Apps** -- Frontend
- **Azure Key Vault** -- Secrets
- **Application Insights** -- Monitoring

## Additional Resources

- [Microsoft Foundry Documentation](https://learn.microsoft.com/azure/ai-foundry/)
- [Azure Functions Documentation](https://learn.microsoft.com/azure/azure-functions/)
- [Azure Tables + Managed Identity](https://learn.microsoft.com/azure/storage/tables/authorize-access-azure-active-directory)
- [Application Insights Overview](https://learn.microsoft.com/azure/azure-monitor/app/app-insights-overview)
