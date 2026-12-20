# Where FikaFinans keeps its data

Every file and setting the app reads or writes, by where it sits on disk, for both hosts.
Use it to find a value, back up, or reset to defaults by deleting a file.

What the pipeline tables hold, column by column, is on [pipeline-data.md](./pipeline-data.md).

## At a glance

| Where | What | Kind |
| --- | --- | --- |
| `%LOCALAPPDATA%\FikaFinans\` | `settings.json`, `navsync.json`, `yieldraccoon.json`, `yieldraccoon-auth.json`, `foundry-files.json` | settings: edited in the Settings window |
| `Documents\FikaFinans\` | `fikafinans.db`, `inputs\`, `stepOutputs\`, `Agents\`, `exports\` | data: written by runs and the bank |
| Next to the exe | `logs\pipeline.log`, `appsettings.json` | logs and startup configuration |
| Anywhere (path in `yieldraccoon.json`) | YieldRaccoon's own database | external, **read-only** |
| Function App | App Settings / `local.settings.json` | settings only; the app writes no files |

The `Documents\FikaFinans\` paths are defaults: each one is overridable in Settings.

## Settings — `%LOCALAPPDATA%\FikaFinans\`

Small JSON files, camelCase, rewritten whole on save. Apply on restart.

| File | Holds | Store | Missing file |
| --- | --- | --- | --- |
| `settings.json` | database provider and path, models and Foundry, folders, schedules, sync, pipeline flags (`AppSettings`) | `JsonAppSettingsStore` | written with defaults |
| `navsync.json` | `companyFilter`: which company's funds NAV Sync and the pipeline look at | `JsonNavSyncSettingsStore` | written with `Schroder` |
| `yieldraccoon.json` | where YieldRaccoon data is read from, one section per source: `sqlite.yieldRaccoonDbPath`; `backend.baseUrl`, `backend.tenantId`, `backend.apiClientId`, `backend.clientAppId` (Entra IDs, not secrets) | `JsonYieldRaccoonSettingsStore` | written empty, so the source reports "not set" |
| `yieldraccoon-auth.json` | which account signed in to the YieldRaccoon backend (`AuthenticationRecord`, not a secret); see [yieldraccoon-backend-auth.md](./yieldraccoon-backend-auth.md) | `YieldRaccoonInteractiveSignIn` | not signed in; written by **Sign in…**, deleted by **Sign out** |
| `foundry-files.json` | the Foundry file uploads the app already made | `FoundryFileStore` | recreated as files are uploaded |

`navsync.json` and `yieldraccoon.json` are both edited on **Settings → NAV Sync**, in two separate groups. The active YieldRaccoon source is shown there but set in code.

**The filter and the source are separate on purpose.** `navsync.json` says *which* funds; `yieldraccoon.json` says *where* their data comes from. Neither file mentions the other's values.

How missing or broken data is handled:

| Case | `navsync.json` | `yieldraccoon.json` |
| --- | --- | --- |
| Value missing, or `null` | `Schroder` | empty |
| `"companyFilter": ""` | all companies | — |
| File unreadable | defaults, one error logged | defaults, one error logged |

<details>
<summary><b>Migration from <code>settings.json</code></b>: one time, when a split file is first created</summary>

Before the split, both values lived in `settings.json` under `navSync`. When `navsync.json` or `yieldraccoon.json` doesn't exist yet, its store reads the old value once:

| Old key | Moves to | Blank old value |
| --- | --- | --- |
| `navSync.companyFilter` | `navsync.json` → `companyFilter` | `Schroder`, since blank was the old first-run default |
| `navSync.yieldRaccoonDbPath` | `yieldraccoon.json` → `sqlite.yieldRaccoonDbPath` | empty |

The `navSync` section disappears from `settings.json` the next time Settings saves it. Once a split file exists, the old section is never read again.

</details>

Secrets such as the Foundry key and the backend key are stored as plain text in these files. They're under the user's profile, so don't copy the folder anywhere shared.

The YieldRaccoon backend needs no key: it signs in with Entra ID. Its tokens are in Azure.Identity's token cache `FikaFinans.YieldRaccoon`, encrypted with Windows DPAPI, not in these files.

## Data — `Documents\FikaFinans\`

| Path | Holds | Written by | Override in Settings |
| --- | --- | --- | --- |
| `fikafinans.db` | the bank, plus the pipeline tables `IsinProgress`, `MacroContexts`, `NavSnapshots` | the bank, steps 1–10 | Database → location; provider `InMemory` keeps nothing |
| `inputs\` | YieldRaccoon CSVs, `positions.csv`, `portfolio_structure.md`, the step configs `config-02/04/09/10-*.json`, the `analytics-*.json` files | you, and the YieldRaccoon export | Folders → YieldRaccoon CSV inputs (analytics: Folders → Analytics JSON) |
| `stepOutputs\` | per-step JSON files `NN-<step>-<week>-<runId>.json`, and `NN-error-…` | steps, only when `pipeline.writeDiskJsonArtifacts` is on | Folders → Step outputs |
| `Agents\03-macroanalyst\Prompts\` | step 3's prompts; defaults are extracted when missing | the app, then you | not configurable |
| `exports\positions-YYYY-Www.csv` | weekly positions export | the bank tab | not configurable |

The pipeline's per-fund state lives in `fikafinans.db`. `stepOutputs\` is only a debugging copy.

## Next to the exe

| Path | Holds |
| --- | --- |
| `logs\pipeline.log` | the signal-driven steps and what feeds them, **wiped on every start** |
| `appsettings.json` | optional startup configuration, merged with the project's user secrets |

## External, read-only — YieldRaccoon's database

The app never writes to it. Its path is `yieldraccoon.json` → `sqlite.yieldRaccoonDbPath`, and it is read by:

- `YieldRaccoonSqliteNavProvider`: the latest NAV date per fund, for NAV Sync
- `YieldRaccoonSqliteMetadataProvider`, `SummaryProvider`, `SnapshotProvider`: step 1's fund data

When the path is empty, all four return no funds. The NAV Sync tab then shows "YieldRaccoon DB not set".

## Function App

The Function App reads settings from **App Settings** in Azure, or `local.settings.json` locally (gitignored). It writes no files.

| Setting | Same as WPF's | Missing |
| --- | --- | --- |
| `NavSync__CompanyFilter` | `navsync.json` → `companyFilter` | `Schroder`; set it empty for all companies |
| `YieldRaccoon__Backend__BaseUrl` | `yieldraccoon.json` → `backend.baseUrl` | the backend source reports "not set" |
| `YieldRaccoon__Backend__ApiClientId` | `yieldraccoon.json` → `backend.apiClientId` | no token scope: every backend read fails with "API client ID is not set" |
| `AzureTables__ServiceUri` | none, WPF keeps its pipeline tables in `fikafinans.db` | the first pipeline-table read fails with an error naming this setting |
| `PipelineQueues__queueServiceUri` | none, WPF signals in process | publishing to `pipeline-start` fails with an error naming this setting, and so does every API call that builds the NAV change detector, the NAV Sync page included. `https://<your-storage-account>.queue.core.windows.net` |
| `NavSync__CheckSchedule` | none, WPF checks when you press the button | the `NavCheck` timer has no schedule and doesn't run. NCRONTAB in **UTC**: `0 0 19 * * *`, daily, at least one hour after YR's 19:00 Swedish-time job (see [AZURE-DEPLOYMENT.md](./AZURE-DEPLOYMENT.md#when-the-nav-check-runs)) |

The Function App signs in to the YieldRaccoon backend with its managed identity, so it needs neither a tenant ID nor a client app ID. See [yieldraccoon-backend-auth.md](./yieldraccoon-backend-auth.md).

Its per-fund pipeline state lives in the Azure table `IsinProgress`, at `https://<your-storage-account>.table.core.windows.net`. Rows and columns match `fikafinans.db`'s `IsinProgress` table.

The table `NavSyncSnapshot`, in the same account, holds what the NAV check timer last read from YieldRaccoon. The NAV Sync page reads it instead of calling YR. WPF has no such table. See [pipeline-data.md](./pipeline-data.md#the-nav-sync-snapshot--navsyncsnapshot).

Access is keyless: there's no storage key or connection string anywhere.
In Azure the Function App signs in with its managed identity, which needs the **Storage Table Data Contributor** role on the storage account.
Locally it uses your `az login`.

Only `IsinProgress` and `NavSyncSnapshot` are in Azure so far; the other pipeline tables aren't.

## Which host reads what

Each host fixes its backends as constants: WPF in `App.xaml.cs`, the Function App in `Program.cs`.

| Backend | WPF | Function App |
| --- | --- | --- |
| `PipelineStore`: pipeline tables | `Sqlite`: `fikafinans.db` | `AzureDataTables`: table `IsinProgress` |
| `YieldRaccoonSource`: fund and NAV data | `Sqlite`: YieldRaccoon's database | `Backend`: HTTP, `GET /api/fund-nav/latest`. Planned: only the NAV check timer calls it, everything else reads `NavSyncSnapshot` |
| `NavDetectionSource`: what NAV change detection and the NAV Sync page read | `YieldRaccoon`: live, as above | `NavSyncSnapshot`: the table the NAV check timer saved |
| `YieldRaccoonBackendCaller`: who calls the backend | `User`: the signed-in user | `App`: the managed identity |
| `MessageBus`: signals | `Rx`: in process, nothing stored | `QueueStorage`: queue `pipeline-start`, one Base64 JSON message per fund |

## Related

- [pipeline-data.md](./pipeline-data.md): the pipeline tables and the step configuration
- [yieldraccoon-backend-auth.md](./yieldraccoon-backend-auth.md): how each host signs in to the YieldRaccoon backend
- [storage-schema.md](./storage-schema.md): the bank tables and the storage contract
