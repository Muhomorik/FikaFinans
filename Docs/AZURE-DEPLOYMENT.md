# Azure Deployment Guide

Guide for deploying FikaFinans resources to Azure.

> **Status: partly deployed.** The Storage Account and its `pipeline-start` queue exist
> (2026-12-07); the `IsinProgress` and `NavSyncSnapshot` tables, and the Function App, too
> (2026-12-12); the Static Web App (2026-12-20). The first deploy of the Function App and the
> frontend ran from GitHub Actions on 2026-12-20. Sections marked **TODO** get filled in as each
> resource is actually created.

## Instructions for AI Agents

**CRITICAL:** When editing this document, AI assistants MUST verify before saving:

- [ ] No real Azure resource names — use `<your-...>` placeholders
- [ ] No real endpoint URLs — use `<your-...>` placeholders
- [ ] No API keys, tokens, or secrets in plain text

## Resource Group and Cost Management

All resources live in one dedicated resource group: `<your-resource-group>`. The storage account
was created elsewhere first and moved in on 2026-12-12. A move keeps the data and URLs but drops
role assignments made directly on the moved resource, so re-add those afterwards.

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
> Tables `IsinProgress` and `NavSyncSnapshot` created 2026-12-12.
> The Function App's roles come when the Function App is deployed.

One account holds everything the backend stores: the pipeline queues, the `IsinProgress` and `NavSyncSnapshot` tables,
and the Functions runtime's own housekeeping blobs. A queue can't exist on its own in Azure. It
always lives inside a storage account.

```mermaid
flowchart LR
  subgraph sa["&lt;your-storage-account&gt; (StorageV2, Standard LRS)"]
    q["Queues<br/>pipeline-start"]
    t["Tables<br/>IsinProgress<br/>NavSyncSnapshot"]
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

This repo commits only the naming rules; the real names live in your password manager. Names
aren't secrets (Microsoft Learn: resource names "aren't considered customer data"), and access
is keyless, so this is hygiene, not a security control.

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
access off they can't be used. Don't copy them anywhere: there's no secret to keep. The real
resource names go in your password manager, next to the other private details (see
[Naming](#naming)).

### Storage — Security (Managed Identity + RBAC)

Data access is keyless: there's no storage key or connection string anywhere. Every request comes
from an Entra identity that holds a **data** role on the account.

Owner of the subscription is not enough: Owner manages the account but can't read or write its
data. Even you need a data role before the portal shows any queue contents.

| Who | Role on `<your-storage-account>` | Status |
| --- | --- | --- |
| You, for the portal and `az login` locally | Storage Queue Data Contributor | ✅ assigned |
| You, to see table rows | Storage Table Data Contributor | ✅ assigned |
| Function App managed identity: timer sends to `pipeline-start`, Step 1 trigger reads it | Storage Queue Data Contributor | ✅ assigned |
| Function App managed identity: `IsinProgress`, `NavSyncSnapshot` | Storage Table Data Contributor | ✅ assigned |
| Function App managed identity: runtime storage and the deployment container | Storage Blob Data Owner | ✅ assigned |

YieldRaccoon needs **no** role here. FikaFinans pulls from YR's `GET /api/fund-nav/latest` and
writes to the queue itself.

Assign a role: storage account → **Access control (IAM)** → **+ Add → Add role assignment** → pick
the role (under *Job function roles*) → **Members** → **+ Select members** → **Review + assign**.
It can take a few minutes to apply. Until it does, the portal shows a permission error.
After a resource-group move, re-adding a role can fail with "already exists" for a few minutes:
the old assignment still points at the old resource ID until Azure removes it. Wait and retry.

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

| Table | Purpose | Status |
| --- | --- | --- |
| `IsinProgress` | Per-fund pipeline state, same rows and columns as `fikafinans.db`'s `IsinProgress` table | ✅ created 2026-12-12 |
| `NavSyncSnapshot` | The NAV check timer's copy of YR's latest NAV date per fund. The NAV Sync page reads it, so YR (F1, ~60 s cold start) is called only by the timer | ✅ created 2026-12-12 |

Both start empty; the code reads "no rows" as no funds processed yet and no YR check yet. The code
does not create tables, so make each one by hand, names exactly as the code's `TableName` constants:
storage account → **Data storage → Tables → + Table**. See [data-locations.md](data-locations.md#function-app) and
[pipeline-data.md](pipeline-data.md#the-nav-sync-snapshot--navsyncsnapshot).

## Function App (FikaFinans.FunctionApp)

> **Status: created (2026-12-12)**, in its own resource group, with a user-assigned identity
> named by the rule below. The storage account was moved into the same group afterwards
> (2026-12-12). Roles, scale cap and app settings done the same day; the first deploy is next. Steps below, checked against Microsoft Learn
> on 2026-12-12.

### Plan and cost

**Flex Consumption**, Linux. It's Microsoft's recommended serverless plan and runs .NET 10
isolated; the legacy Linux Consumption plan can't run .NET 10 at all. In *on demand* mode you pay
only while code runs, after a monthly free grant of GB-seconds and executions, and the app scales
to zero. One timer run a day plus some page loads stays inside the free grant, so expect **~$0**.

What would cost money, and stays off:

| Setting | Why it's off |
| --- | --- |
| Always ready instances | billed every second, whether code runs or not, and turn off the free grant for those instances |
| Instance size above 512 MB | billed per GB-second; 512 MB is plenty for a timer and a small API |
| A second storage account for deployments | the existing account can hold the deployment container |

### Naming

Same rule as the storage account: the Cloud Adoption Framework prefix first, then workload,
environment and region, then year and version at the end. These names allow dashes.

| Resource | Prefix | Pattern |
| --- | --- | --- |
| Function App | `func` | `func-<workload>-prod-<region>-<year>-<version>` |
| User-assigned managed identity | `id` | `id-<workload>-prod-<region>-<year>-<version>` |
| Application Insights, if a new one | `appi` | `appi-<workload>-prod-<region>-<year>-<version>` |

The Function App name is also its host name, `<your-function-app>.azurewebsites.net`, so it must be
unique across all of Azure. The Flex Consumption plan behind it is created and named by the
portal. The wizard may name the identity itself too; if it lets you, use the pattern.

### Scale cap

**Settings → Scale and concurrency → On demand maximum instance count = 2** (default 100). A 512 MB
instance serves 4 HTTP requests at once, so 2 instances give 8. The cap applies per function group, so the timer has its own. It costs
nothing in normal use, since billing counts only execution time, but it bounds the worst case,
such as someone flooding the anonymous API, to about twice one instance busy nonstop instead of
100 times. HTTP concurrency stays system-assigned, always ready stays empty.

### One identity for everything

Creating the app with **Managed identity** authentication makes a **user-assigned** managed
identity. The Functions runtime uses it for its own storage and the deployment container. Our code
uses the same identity for the tables, the queue and YieldRaccoon, so every role below goes to
this one identity.

`DefaultAzureCredential` only picks a user-assigned identity when the app setting
`AZURE_CLIENT_ID` holds its client ID. Without it, every table, queue and YR call fails to get
a token.

### Create it (Portal)

**Create a resource → Function App → Create → Flex Consumption → Select**, then tab by tab:

| Tab | Setting | Value |
| --- | --- | --- |
| Basics | Resource group | `<your-resource-group>` |
| | Function App name | `<your-function-app>`, see [Naming](#naming-1) |
| | Region | Sweden Central, same as the storage account |
| | Runtime stack / Version | .NET / **10 (isolated worker)** |
| | Instance size | **512 MB** |
| Storage | Storage account | the existing `<your-storage-account>` |
| Networking | Public access | on, no virtual network |
| Monitoring | Application Insights | the existing one the Foundry project created; authentication **Secrets** (the connection string can only send telemetry, and it's what `Program.cs` checks for) |
| Authentication | Host storage, deployment storage | **Managed identity**; the identity is new, named `id-<workload>-prod-<region>-<year>-<version>` |
| Durable Functions | Durable Task Scheduler | off; the pipeline chains steps through queues |
| Deployment | Continuous deployment / Basic authentication | **Disable** / **Disable**. We deploy only from our own GitHub Actions workflow with OIDC, not a publish profile; see [CI/CD](#cicd-github-actions) |
| Tags | | `project = fikafinans`, `env = prod` |

After **Create**: *Function App* → **Settings → Identity → User assigned**, open the identity and
note its **Client ID** and **Object (principal) ID**.

### Roles for the identity

| Role or grant | On | For | Status |
| --- | --- | --- | --- |
| Storage Blob Data Owner | `<your-storage-account>` | runtime storage and the deployment container; the portal assigns it during create | ✅ |
| Storage Queue Data Contributor | `<your-storage-account>` | `pipeline-start` | ✅ |
| Storage Table Data Contributor | `<your-storage-account>` | `IsinProgress`, `NavSyncSnapshot` | ✅ |
| `Funds.Read` app role | YieldRaccoon backend API | `GET /api/fund-nav/latest`; CLI only, see [yieldraccoon-backend-auth.md](yieldraccoon-backend-auth.md#one-time-setup) with the **Object (principal) ID** above | ✅ granted 2026-12-12; tokens are cached up to 24 h, so do it before the first deploy |

### App settings

**Settings → Environment variables → App settings**. The full list, with descriptions, is in
[SECRETS-MANAGEMENT.md](SECRETS-MANAGEMENT.md#azure-functions-app-settings-production). Besides
those, add `AZURE_CLIENT_ID` = the identity's client ID. The portal sets `AzureWebJobsStorage__*`
and the deployment settings itself.

### When the NAV check runs

The `NavCheck` timer runs **daily, one hour after** YieldRaccoon's own daily job, so YR's data for
the day is complete. YR's jobs are Windows Task Scheduler tasks on the home PC, folder
`\YieldRaccoon\`, in **Swedish local time** (CET in winter, CEST in summer):

| YR task | Schedule (Swedish time) | Command |
| --- | --- | --- |
| `YieldRaccoon-AutoStart` | daily, 19:00 | `YieldRaccoon.Wpf.exe --auto-list` |
| `YieldRaccoon-WeeklyStatsExport` | weekly, Thursday 21:00 | `YieldRaccoon.Wpf.exe --auto-weekly-stats` |

The Function App's cron is always **UTC**: on Flex Consumption, `WEBSITE_TIME_ZONE` and `TZ` aren't
supported and can break SSL and metrics
([Microsoft Learn](https://learn.microsoft.com/azure/azure-functions/functions-bindings-timer#usage)).
One UTC value can't track daylight saving, so pick the one that keeps **at least** one hour in
both seasons: `NavSync__CheckSchedule` = `0 0 19 * * *` (19:00 UTC).

| Season | YR job | `NavCheck` | Gap |
| --- | --- | --- | --- |
| Winter (CET, UTC+1) | 19:00 | 20:00 | 1 h |
| Summer (CEST, UTC+2) | 19:00 | 21:00 | 2 h |

`0 0 18 * * *` would give 20:00 in summer but 19:00 in winter, the same moment as YR's job. An hour
later YR (App Service F1) has usually gone idle, so each run includes one ~60 s cold start, within
the 100 s HTTP timeout. If YR's 19:00 task moves, move this setting with it. Funds publish NAVs on
trading days only, so `0 0 19 * * 1-5` (Mon–Fri) also works; daily matches YR's own daily job.

### Deploy and check

1. Merge a PR to `main` (or **Actions → Deploy Function App → Run workflow**); see
   [CI/CD](#cicd-github-actions). No deploys by hand from the machine.
2. *Function App* → **Overview → Functions** should list `NavCheck` and the HTTP functions.
3. Run `NavCheck` once by hand, from **NavCheck → Code + Test → Test/Run**, or
   `POST https://<your-function-app>.azurewebsites.net/admin/functions/NavCheck` with the master
   key and body `{}`.
4. Check the `NavSyncSnapshot` rows and the messages in `pipeline-start` in the storage browser.
   Clear the queue afterwards if no Step 1 trigger exists yet.

## Static Web App (frontend)

> **Status: created (2026-12-20)**, in `<your-resource-group>`, empty until the first deploy from
> GitHub Actions. Checked against Microsoft Learn on 2026-12-20.

The Next.js app is a static export (`output: "export"` in `frontend/next.config.ts`), so `next
build` writes plain files to `frontend/out/` and no Node server runs in Azure. Routing and headers
are in `frontend/staticwebapp.config.json`.

### Plan and cost

**Free** plan, $0: 100 GB bandwidth a month, 250 MB per app, free TLS, global distribution. The
catch: linking our own Function App under the site's `/api` route ("bring your own functions")
needs the **Standard** plan, about $9 a month
([Microsoft Learn](https://learn.microsoft.com/azure/static-web-apps/apis-overview)). So on Free
the browser calls the Function App directly at `https://<your-function-app>.azurewebsites.net`,
baked in at build time through `NEXT_PUBLIC_API_URL`, and the Function App's **CORS** must allow
the Static Web App's URL.

### Naming

| Resource | Prefix | Pattern |
| --- | --- | --- |
| Static Web App | `stapp` | `stapp-<workload>-prod-<region>-<year>-<version>` |

The content is served globally; the region in the name is the one picked for API and staging
environments (West Europe, the only European choice). Azure gives the site a random default host
name, `https://<your-static-web-app>.azurestaticapps.net`.

### Create it (Portal)

**Create a resource → Static Web App → Create**:

| Tab | Setting | Value |
| --- | --- | --- |
| Basics | Resource group | `<your-resource-group>` |
| | Name | `<your-static-web-app>`, see [Naming](#naming-2) |
| | Plan type | **Free** |
| | Source | **Other**: our own GitHub Actions workflow deploys, so Azure doesn't commit a generated workflow into the repo |
| Deployment configuration | Deployment authorization policy | **Deployment token**, stored as a GitHub secret |
| Advanced | Region for Azure Functions API and staging environments | West Europe |
| | Enterprise-grade edge | off (paid add-on) |
| Tags | | `project = fikafinans`, `env = prod` |

After **Create**: **Overview → Manage deployment token**, copy it into the GitHub secret
`AZURE_STATIC_WEB_APPS_API_TOKEN` (see
[SECRETS-MANAGEMENT.md](SECRETS-MANAGEMENT.md#github-actions-secrets-cicd)). Note the site URL for
the Function App's CORS. Anyone with the token can overwrite the site; if it leaks, reset it on
the same page. CORS on the Function App: ✅ 2026-12-20, see [CORS](#cors).

## CI/CD (GitHub Actions)

> **Status: live since 2026-12-20.** Workflows, deploy identity with OIDC, GitHub secrets and
> variables, the Function App's CORS and the [`main` ruleset](#protect-main-ruleset) are done. The
> first PR passed both checks on Linux, and its merge deployed the Function App and the frontend.

Nothing is deployed by hand. Every change goes through a pull request to `main`: the PR runs the
checks, and the merge runs the deploys.

| Workflow | Runs on | What it does |
| --- | --- | --- |
| [`pr-checks.yml`](../.github/workflows/pr-checks.yml) | every PR to `main`, or by hand | **Backend - Build & Test** and **Frontend - Lint & Test** (lint, typecheck, test, build). No path filter: both are required checks, and a required check that never starts blocks the merge |
| [`deploy-functionapp.yml`](../.github/workflows/deploy-functionapp.yml) | merge to `main` touching the backend projects, or by hand | build, test, `dotnet publish`, OIDC login, deploy to the Function App |
| [`deploy-frontend.yml`](../.github/workflows/deploy-frontend.yml) | merge to `main` touching `frontend/**`, or by hand | test, `next build` with `NEXT_PUBLIC_API_URL`, copy `staticwebapp.config.json` into `out/`, upload to the Static Web App |

"By hand" means **Actions → the workflow → Run workflow**, for example to redeploy without a code
change.

### Build on Linux

The runners are Ubuntu, and the WPF projects (`net10.0-windows`) can't build there.
[`FikaFinans.Ci.slnf`](../FikaFinans.Ci.slnf) is a solution filter with everything except
`FikaFinans.Wpf` and `FikaFinans.Wpf.Tests`; CI restores, builds and tests that. When you add a
project that should be built in CI, add it to the filter too. Tests run with
`--filter "TestCategory!=Integration"` (live Foundry agents); Azurite tests ignore themselves when
Azurite isn't running, and token-burning tests are `[Explicit]`.

The frontend is built in the workflow (Node 22) and only uploaded to the Static Web App
(`skip_app_build`), so Azure's own builder doesn't pick the Node version.

### Function App deploy: OIDC, no publish profile

Basic authentication is off on the Function App, so a publish profile can't deploy. The workflow
signs in with `azure/login` using OpenID Connect: GitHub issues a short-lived token, and Azure
trusts it through a federated credential. No password is stored anywhere
([Microsoft Learn](https://learn.microsoft.com/azure/azure-functions/functions-how-to-github-actions)).

| What | Value |
| --- | --- |
| Identity | its own user-assigned identity, `id-<workload>-github-prod-<region>-<year>-<version>`; not the Function App's runtime identity, so deploy rights and data rights stay apart |
| Role | **Website Contributor** on the Function App only |
| Federated credential | named `github-<workload>-main`; issuer `https://token.actions.githubusercontent.com`, audience `api://AzureADTokenExchange`, **immutable** subject `repo:<owner>@<owner-id>/<repo>@<repo-id>:ref:refs/heads/main`. Only workflows running on `main` of this exact repository get in |

**Immutable subject.** The old GitHub subject, `repo:<owner>/<repo>:...`, is built from names. If
the repo is renamed or deleted, another repo could take the name and match the credential. The
immutable format adds the numeric owner and repository IDs, which are never reused
([Microsoft Learn](https://learn.microsoft.com/entra/workload-id/workload-identities-github-immutable-subjects)).
The portal's GitHub scenario asks for both IDs; get them from
`https://api.github.com/repos/<owner>/<repo>`: **Repository ID** is the top-level `id`,
**Organization ID** is `owner.id`.

GitHub sends the immutable format only for repositories created, renamed or transferred after
2026-07-15. Ours is older, so it had to opt in: **GitHub → repo Settings → Actions → OIDC → tick
"Use immutable subject claim" → Save subject claim** (keep "Use default template"). The
**Default subject claim prefix** shown there must then equal the start of the Azure credential's
subject. If they differ, `azure/login` fails with "no matching federated identity record".

With OIDC, `Azure/functions-action` needs no `publish-profile` and no `sku` input.

### CORS

On the Free plan the browser calls the Function App from the Static Web App's origin, so
**Function App → API → CORS → Allowed Origins** lists `https://<your-static-web-app>.azurestaticapps.net`
(no trailing slash) next to `https://portal.azure.com`, which the portal's Test/Run needs. **Access-Control-Allow-Credentials**
stays off: no cookies are sent. Check with
`az functionapp cors show --name <your-function-app> --resource-group <your-resource-group>`.

### GitHub repository settings

| Where | Setting |
| --- | --- |
| Settings → Actions → General | **Require actions to be pinned to a full-length commit SHA** on (recommended; everything is pinned already) |
| Settings → Actions → General | Workflow permissions: **Read repository contents and packages**; workflows ask for more (`id-token: write`) only where needed |
| Settings → Actions → General | Fork pull requests: approval required for first-time contributors |
| Settings → Actions → OIDC | **Use immutable subject claim** on, see above |

### Protect `main` (ruleset)

`main` only changes through a pull request, and only the repo owner can merge. GitHub doesn't let
you approve your own PR, so a solo owner can't meet "1 approval" the normal way. Instead the rule
requires an approval that nobody else can give, and the owner skips it with the admin bypass.

**Settings → Rules → Rulesets → New branch ruleset**:

| Setting | Value |
| --- | --- |
| Name | `protect-main` |
| Enforcement status | **Active** |
| Bypass list | **Repository admin**, mode **Allow for pull requests only** (no direct pushes, even for the owner) |
| Target branches | **Include default branch** |
| Restrict updates | on: only the bypass list can update `main` |
| Restrict deletions | on |
| Block force pushes | on |
| Require a pull request before merging | on: **1** required approval, dismiss stale approvals on new commits, require approval of the most recent push, require conversation resolution |
| Require status checks to pass | on: **Backend - Build & Test** and **Frontend - Lint & Test** (source GitHub Actions); "up to date before merging" off |

A check only shows up in the picker after it has run once, so open the first PR before adding the
status checks.

**Merging:** when the checks are green, the PR still says the approval is missing. Tick
**Merge without waiting for requirements to be met (bypass rules)** and merge. Nobody else has
the bypass, so nobody else can merge, push, rebase or force-push to `main`. That includes
Dependabot PRs: you merge those the same way.

### Pinned actions and Dependabot

Every `uses:` is pinned to a full commit SHA, with the version as a comment, for example
`azure/login@<sha> # v3`. A tag like `v1` can be moved to other code; a SHA can't. That matters
most where a step holds the Static Web App token or the Azure OIDC token.

Pinned SHAs never update on their own. [`.github/dependabot.yml`](../.github/dependabot.yml)
checks the actions monthly and opens **one grouped PR** with the new SHAs; the PR checks run on it,
and you decide whether to merge. If a run warns that an action's Node version is deprecated and no
Dependabot PR is open, bump the SHA by hand:
`git ls-remote https://github.com/<owner>/<action> refs/tags/<tag> "refs/tags/<tag>^{}"` (the
last line is the commit).

See [SECRETS-MANAGEMENT.md](SECRETS-MANAGEMENT.md#github-actions-secrets-cicd) for the secrets and
variables the workflows read.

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
