# Claude Code tooling

The Claude Code plugins, MCP servers and skills used to build FikaFinans.

## Instructions for AI Agents

**CRITICAL:** When editing this document, AI assistants MUST verify before saving:

- [ ] No real Azure resource names — use `<your-...>` placeholders
- [ ] No real endpoint URLs — use `<your-...>` placeholders
- [ ] No API keys, tokens, or secrets in plain text

Plugins are installed at **user scope**, so they are not recorded anywhere in this
repo. This document is the only record. Update it when a plugin is added or removed.

## Setup for a new developer

Cloning the repo gives you the MCP servers, skills and permissions. Plugins must be
installed by hand on each machine. Allow about 15 minutes.

### 1. Install the prerequisites

| Tool | Why | Check |
| --- | --- | --- |
| [Claude Code](https://docs.claude.com/en/docs/claude-code/setup) | The agent itself | `claude --version` |
| [Node.js 18+](https://nodejs.org/) | Several MCP servers run through `npx` | `node --version` |
| [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli-windows) | Sign-in for the Azure plugin and `DefaultAzureCredential` | `az --version` |
| [Git for Windows](https://git-scm.com/download/win) | Git Bash is the shell Claude uses here | `git --version` |

### 2. Sign in

```bash
claude          # first run opens a browser to sign in to your Claude account
az login        # pick the subscription that holds <your-resource-group>
```

### 3. Install the plugins

Run these from a terminal. Inside a terminal `claude` session, `/plugin install <name>`
works too, but `/plugin` does not work in the VS Code panel. If a menu asks
for a scope, choose **Install for you (user scope)**. Project scope would write the
plugin into the repo's `.claude/settings.json`.

```bash
claude plugin install azure@claude-plugins-official
claude plugin install claude-security@claude-plugins-official
claude plugin install security-guidance@claude-plugins-official
claude plugin install feature-dev@claude-plugins-official
claude plugin install frontend-design@claude-plugins-official
claude plugin install claude-md-management@claude-plugins-official
claude plugin install skill-creator@claude-plugins-official
```

If `azure` is not found, use Microsoft's own marketplace:

```bash
claude plugin marketplace add microsoft/azure-skills
claude plugin install azure@azure-skills
```

### 4. Open the repo and check

1. Start Claude Code in the repo root (`claude` in a terminal, or the IDE extension).
2. The project MCP servers from `.mcp.json` start on their own:
   `.claude/settings.json` sets `enableAllProjectMcpServers`.
3. Run `/mcp`. You should see `microsoft-learn`, `dxdocs`, `next-devtools`, `shadcn`,
   and the Azure and Foundry servers from the plugin, all connected. The `npx`
   servers can take a minute on first start while they download.
4. Run `/skills`. You should see the project skills and the plugin skills.

If a server fails, run `node --version` and `az account show` first. Those two cover
most failures.

## Where each kind of tooling lives

| Kind | Scope | Where it is configured | In git? |
| --- | --- | --- | --- |
| Plugins | User | `~/.claude/plugins/installed_plugins.json` | No, listed below |
| MCP servers | Project | [`.mcp.json`](../.mcp.json) | Yes |
| Skills | Project | [`.claude/skills/`](../.claude/skills/) | Yes |
| Permissions | Project | [`.claude/settings.json`](../.claude/settings.json) | Yes |

## Plugins

All from the `claude-plugins-official` marketplace, user scope.

| Plugin | Purpose | Main commands |
| --- | --- | --- |
| `azure` | Microsoft's Azure Skills: Azure guidance plus the Azure MCP Server (live resources) and Foundry MCP | Ask about Azure resources, `/skills`, `/mcp` |
| `claude-security` | Scans code for vulnerabilities, triages findings, writes patch files | `/claude-security` |
| `security-guidance` | Security reminders while editing code | Runs automatically |
| `feature-dev` | Guided feature work with explorer, architect and reviewer agents | `/feature-dev` |
| `frontend-design` | Visual design guidance for the Next.js frontend | Loads when doing UI work |
| `claude-md-management` | Audits and updates `CLAUDE.md` | `/revise-claude-md` |
| `skill-creator` | Creates and evaluates skills in `.claude/skills/` | Loads when creating skills |

`/security-review` (review the current branch's changes) is built into Claude Code
and needs no plugin.

To install them, see [Setup for a new developer](#setup-for-a-new-developer).

### Azure plugin

- **Safety:** the MCP tools can create, change and delete live resources. Approve
  read-only calls (list, show, get) freely. Read every write before approving, and
  never choose "always allow" for writes.
- Docs: [Install Azure Skills](https://learn.microsoft.com/azure/developer/azure-skills/install),
  [microsoft/azure-skills](https://github.com/microsoft/azure-skills).

## MCP servers

Defined in [`.mcp.json`](../.mcp.json) and enabled in `.claude/settings.json`.

| Server | Purpose |
| --- | --- |
| `microsoft-learn` | Microsoft Learn docs search and code samples. Used to check MAF and Foundry APIs, which change faster than Claude's training data |
| `dxdocs` | DevExpress documentation (WPF and MVVM) |
| `next-devtools` | Next.js docs and dev-server tools |
| `shadcn` | shadcn/ui component registry |

## Project skills

In [`.claude/skills/`](../.claude/skills/), committed with the repo.

| Skill | Purpose |
| --- | --- |
| `dotnet-domain-driven-design` | DDD layering, aggregates, value objects |
| `dotnet-unit-testing-nunit` | NUnit + AutoFixture + AutoMoq conventions |
| `dotnet-wpf-mvvm` | MVVM with DevExpress MVVM, Autofac and Rx.NET |
| `wpf-fluent-design` | Fluent styling for MahApps.Metro views |
| `dotnet-reactive-patterns` | Rx.NET patterns |
| `dotnet-nlog-logging` / `dotnet-extensions-logging` | Logging conventions |
| `dotnet-documentation` | XML docs, `DebuggerDisplay`, Mermaid diagrams |
| `vercel-*`, `web-design-guidelines`, `deploy-to-vercel` | Frontend and React guidance |
