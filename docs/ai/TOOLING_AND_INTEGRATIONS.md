# Tooling and integrations

Audited 2026-10-24 in the Codex desktop session. Availability is host/session-specific; repository files cannot grant account credentials or override sandbox policy. No global settings, installations or external accounts were changed. Human authorization for assigned-feature publication is independent of server/account permissions; Codex never merges, enables auto-merge or pushes to main.

## Observed capabilities

| Capability / purpose | Availability / configured state | Credentials / approval / scope | Verification |
| --- | --- | --- | --- |
| Codex CLI / desktop engineering | CLI 0.163.0-alpha.11.1; active desktop session | Existing account; no login changes; ordinary scoped local actions authorized | `codex --version`, `codex --help` executed |
| IDE integration | Supported product surface, local IDE attachment not verified | User installation/account; no configuration changed | Open extension and verify workspace/instruction summary if used |
| Project instructions | Root and backend/web/mobile AGENTS created | Non-secret repository files; no global configuration | Validator + instruction-chain review; start a new session in intended scope |
| Local skills | Sixteen `.agents/skills/*/SKILL.md` files | Repository-local; no external credentials | Bundled quick_validate plus project validator; new-session discovery still needs client confirmation |
| Delegation/custom agents | CLI `multi_agent` stable=true; current tools expose spawn/message/wait | Explicit request/applicable instruction; disjoint ownership; no automatic agent launch | `codex features list`, `codex agents --help` executed; no delegated worker launched |
| MCP | CLI supports list/get/add/login; app connectors exposed | Existing host/account configuration, not repository setup; adding servers/accounts requires authorization | `codex mcp --help` executed; no raw config/credential dump or global mutation |
| GitHub access | Connector authenticated as Ahmad501-ai; repository pull/push/triage/maintain/admin flags true and collaborator permission admin; main remains 221cb79 and unprotected | Assigned-feature commits, feature pushes, meaningful related comments and PRs to main are authorized; merges/auto-merge/direct main pushes permanently forbidden | Repository/login/collaborator/main GETs succeeded. Actual write results are recorded in PR handoff; reported account permissions do not prove every App operation |
| Documentation | Local docs + web official pages accessible | Local reads need no credential; external search session-provided | Opened official skill/instruction/subagent/MCP pages below; shell manual helper failed DNS |
| Search / code / Git | rg, Git, Python available; isolated worktree created | Local scoped writes; protected metadata may need sandbox approval | status/log/worktree/dependency/source inspection executed |
| Node / npm | v24.18.0 / 11.16.0 | Local checks no credentials; dependency fetch needs allowed network | Version commands and AI checks executed |
| .NET / EF | SDK 10.0.112; repo pins 10.0.402/latestPatch, EF manifest 10.0.13 | No SDK/global tool changes; NuGet access needed for restore | `dotnet --list-sdks`; baseline build blocked by SDK mismatch |
| Flutter / Dart | Executables on PATH; exact installed versions unverified | SDK cache outside workspace is read-only here | `flutter --version` failed updating cache; chained Dart command did not run |
| PostgreSQL | psql executable present; server/version/permissions not probed | DB secrets stay in local secret stores; disposable DB selection required | No connection, migration or data command executed |
| PowerShell / Docker | Not installed on PATH | Optional global installation needs authorization | Executable lookup only; existing PowerShell script was inspected |
| gh / shell Git authentication | gh auth status reports no logged-in GitHub host; no Git credential helper configured; SSH agent inaccessible in sandbox | No credential extraction/login/global changes; use the existing authenticated connector for scoped publication | gh auth status and helper/agent checks executed; conventional shell push is unavailable |

## Verified supported formats

- [Official AGENTS discovery](https://learn.chatgpt.com/docs/agent-configuration/agents-md): nested instructions apply from root toward working directory; read affected scoped files explicitly when working from root. Local files must be checked again in a new client session.
- [Official skill format/discovery](https://learn.chatgpt.com/docs/build-skills): `.agents/skills` with YAML-frontmatter name/description and Markdown instructions. GOALS.md and PLANS.md are linked workflow documents, not special runtime configuration.
- [Official subagent options](https://learn.chatgpt.com/docs/agent-configuration/subagents): current documentation uses `.codex/agents/<role>.toml` with `name`, `description`, optional `model`/`model_reasoning_effort`, and `developer_instructions`; `[agents]` supports concurrency settings. These options are documented, but no role files/parser invocation were installed/tested here. Recheck version before adopting them; the roles table is not runtime configuration.
- [Official MCP configuration](https://learn.chatgpt.com/docs/extend/mcp?surface=cli): trusted projects may use `.codex/config.toml` and `[mcp_servers.<name>]` with transport URL or command/args. Secrets belong outside version control. No `.codex/config.toml` is necessary for this setup, so none was added.

## Optional documentation MCP (not installed)

The [official OpenAI Docs MCP](https://developers.openai.com/learn/docs-mcp) is an optional read-only documentation source. If the team chooses it, verify its current endpoint/configuration and connectivity first, then consider a non-secret trusted-project declaration rather than changing global configuration. Keep server installation/account/global changes approval-controlled. This setup works with local docs and official browsing; it does not claim the docs server is connected.

Reverify tools on each developer's machine. A checked-in validator/skill is not evidence that a client has reloaded it, that all integrations are authenticated, or that product test suites have run.
