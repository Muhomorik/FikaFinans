# Azure Deployment Guide

Guide for deploying FikaFinans resources to Azure.

> **Status: partly deployed.** The Storage Account and its `pipeline-start` queue exist
> (2026-12-07). Sections marked **TODO** get filled in as each resource is actually created.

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

> **Status: created (2026-12-07).** Account, your own role and the `pipeline-start` queue exist.
> The Function App's roles come when the Function App is deployed.

One account holds everything the backend stores: the pipeline queues, the `IsinProgress` table,
and the Functions runtime's own housekeeping blobs. A queue can't exist on its own in Azure. It
always lives inside a storage account.

```mermaid
flowchart LR
  subgraph sa["&lt;your-storage-account&gt; (StorageV2, Standard LRS)"]
    q["Queues<br/>pipeline-start"]
    t["Tables<br/>IsinProgress"]
    b["Blobs<br/>Functions runtime"]
  end
  you["You (portal, az login)"] -->|Queue Data Contributor| q
  fa["Function App<br/>managed identity"] -.->|later| q
  fa -.->|later| t
  fa -.->|later| b
```

### Naming

Prefix `st` from the Cloud Adoption Framework abbreviations, then workload, environment, region
and instance. Storage account names allow only lowercase letters and digits, 3–24 characters, no
dashes, and must be unique across all of Azure. Pattern: `st<workload>prod<region><year>`.

### Cost

Pay-per-use, no monthly floor. At this volume, a few hundred small messages a day and one small
table, it rounds to **cents per month**. What would make it cost more, and is turned off:

| Setting | Why it's off |
| --- | --- |
| Geo-redundant storage (GRS), the portal's default | about twice the storage price; LRS is enough for a hobby project |
| Microsoft Defender for Storage | about $10/month **per storage account** |
| Soft delete for blobs, containers, file shares | the Functions runtime overwrites its blobs constantly; soft delete would keep and bill every overwritten copy for 7 days |
| Private endpoints | billed per hour; access is already limited by Entra ID + RBAC |

### Create it (Portal)

**Storage accounts → + Create**, then tab by tab:

| Tab | Setting | Value |
| --- | --- | --- |
| Basics | Resource group | `<your-resource-group>` |
| | Storage account name | `<your-storage-account>` |
| | Region | Sweden Central |
| | Primary service | Other (tables and queues). Guidance only, it doesn't restrict anything |
| | Performance | Standard |
| | Redundancy | **Locally-redundant storage (LRS)**. Change it, the default is GRS |
| Advanced | Hierarchical namespace, NFS v3, SFTP | off |
| | Allow cross-tenant replication | off |
| | Access tier | Hot |
| | Azure Files | defaults |
| Networking | Public network access | Enable, from all networks |
| | Private endpoint | none |
| | Routing preference | Microsoft network routing |
| Data protection | Every checkbox | **off**, including the three soft-delete boxes that are on by default |
| Security | Require secure transfer | on |
| | Allow anonymous access on containers | off |
| | **Enable storage account key access** | **off**, so access is keyless |
| | **Default to Microsoft Entra authorization in the Azure portal** | **on** |
| | Minimum TLS version | 1.2 |
| | Enable Defender for Storage | **off** |
| Encryption | Encryption type | Microsoft-managed keys |
| | Infrastructure encryption | off |
| Tags | optional | `project = fikafinans`, `env = prod` |

The account still shows two access keys under **Security + networking → Access keys**. With key
access off they can't be used. Don't copy them anywhere. Nothing about this account belongs in a
password manager.

### Storage — Security (Managed Identity + RBAC)

Data access is keyless: there's no storage key or connection string anywhere. Every request comes
from an Entra identity that holds a **data** role on the account.

Owner of the subscription is not enough: Owner manages the account but can't read or write its
data. Even you need a data role before the portal shows any queue contents.

| Who | Role on `<your-storage-account>` | Status |
| --- | --- | --- |
| You, for the portal and `az login` locally | Storage Queue Data Contributor | ✅ assigned |
| You, to see table rows | Storage Table Data Contributor | when needed |
| Function App managed identity: timer sends to `pipeline-start`, Step 1 trigger reads it | Storage Queue Data Contributor | when the Function App is deployed |
| Function App managed identity: `IsinProgress` | Storage Table Data Contributor | when the Function App is deployed |
| Function App managed identity: runtime storage (`AzureWebJobsStorage__accountName`) | Storage Blob Data Owner | when the Function App is deployed |

YieldRaccoon needs **no** role here. FikaFinans pulls from YR's `GET /api/fund-nav/latest` and
writes to the queue itself.

Assign a role: storage account → **Access control (IAM)** → **+ Add → Add role assignment** → pick
the role (under *Job function roles*) → **Members** → **+ Select members** → **Review + assign**.
It can take a few minutes to apply. Until it does, the portal shows a permission error.

- The Function App reads the table endpoint from the `AzureTables__ServiceUri` app setting:
  `https://<your-storage-account>.table.core.windows.net`
- Locally it signs in with your `az login`.

### Queues

| Queue | Written by | Read by | Status |
| --- | --- | --- | --- |
| `pipeline-start` | FikaFinans NAV-change timer: pulls YR, dedups, publishes | Step 1 (Data Loader) queue trigger | ✅ created; publisher built (`QueueStorageNavSignalPublisher`), trigger not built |
| `step01-done` … `step08-done` | Step N Function | Step N+1 Function | create as each step moves to the cloud |
| `<queue>-poison` | Functions runtime, after 5 failed attempts | you, for triage | created **automatically**, don't create by hand |

Create one: storage account → **Data storage → Queues → + Queue**. Names: lowercase letters, digits
and dashes.

Message rules (from Microsoft Learn): any format, up to **64 KB** (48 KB if Base64-encoded),
XML-safe UTF-8. We send small camelCase JSON, one message per fund:
`{"isin":"SE0000000001","navDate":"2026-06-05T00:00:00+00:00","company":"Schroder"}`.
The Functions trigger deserializes it into a POCO (`NavChangeMessage`).

The publisher finds the queue service through the app setting `PipelineQueues__queueServiceUri`:
`https://<your-storage-account>.queue.core.windows.net`. A queue trigger reads the same setting as
its keyless connection when it says `Connection = "PipelineQueues"`, so one setting serves both.

> [!WARNING]
> The Functions queue trigger expects **Base64** messages by default (`host.json` →
> `extensions.queues.messageEncoding`, default `base64`). The SDK's `QueueClient` sends **without**
> encoding by default. Set `QueueMessageEncoding.Base64` on the sender, or `messageEncoding: none`
> in `host.json`. Otherwise every message lands in `pipeline-start-poison`. The portal's
> **+ Add message** has a matching "Encode the message body in Base64" checkbox.
>
> `QueueStorageNavSignalPublisher` Base64-encodes each message itself, on a `QueueClient` with the
> default encoding, so leave `host.json` at its default.

To test by hand: open the queue → **+ Add message** → some JSON → OK. The view should say
*Authentication method: Microsoft Entra user account*. Clear the queue afterwards so a fake message
isn't waiting for the real trigger.

### Tables

| Table | Purpose |
| --- | --- |
| `IsinProgress` | Per-fund pipeline state, same rows and columns as `fikafinans.db`'s `IsinProgress` table |
| `NavSyncSnapshot` (planned) | The NAV check timer's copy of YR's latest NAV date per fund. The NAV Sync page reads it, so YR (F1, ~60 s cold start) is called only by the timer |

Only `IsinProgress` is in Azure so far. The code does not create tables, so make each one by hand:
storage account → **Data storage → Tables → + Table**. See [data-locations.md](data-locations.md#function-app) and
[pipeline-data.md](pipeline-data.md#the-nav-sync-snapshot--navsyncsnapshot).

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
