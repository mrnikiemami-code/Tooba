# SKILL-MANIFEST

Scope: native Claude Code project Skills under `.claude/skills/`, for the six-worker delivery programme.
Every entry records what was actually installed, from where, under which licence and at which revision.
Nothing here is installed "because it appeared in a marketplace".

## Provenance policy

- Only `SKILL.md` files are adopted. No bundled script, installer, hook or executable is fetched or run.
- Every upstream is pinned to a revision. Updating means changing this manifest deliberately, not pulling `main`.
- A project rule always wins over generic upstream advice.
- No skill is installed that would replace an existing Tooba authority.

## Adopted upstream: ECC (Everything Claude Code)

| Field | Value |
| --- | --- |
| Repository | https://github.com/affaan-m/ECC |
| Licence | MIT |
| Pinned revision | `58749dcbb288910eafe63fe521fe4180beb05596` |
| Adoption mode | `SKILL.md` only, fetched from `raw.githubusercontent.com` at the pinned revision |
| Executed during install | Nothing. No installer, no script, no hook. |

| Skill | Source path at pinned revision | Installed | Purpose in this project |
| --- | --- | --- | --- |
| `search-first` | `.kiro/skills/search-first` | yes | Search local canonical code before writing anything new. |
| `dotnet-patterns` | `docs/ja-JP/skills/dotnet-patterns` → locally rewritten | yes | C#/.NET 8 type, DI and async practice, rewritten for Tooba's CQRS and module boundaries. |
| `csharp-testing` | `docs/ja-JP/skills/csharp-testing` → locally rewritten | yes | Focused xUnit test design and filtering, rewritten for Tooba's plain-assert convention. || `frontend-patterns` | `.agents/skills/frontend-patterns` | yes | React 19 / Next.js 15 state and composition. |
| `security-review` | `.agents/skills/security-review` | yes | Security boundaries on reviewed diffs. |
| `verification-loop` | `.agents/skills/verification-loop` | yes | Verification adapted to receipt dedup, never a full suite per worker. |

Note: `dotnet-patterns` and `csharp-testing` were originally served from ECC's Japanese documentation tree. Both have since been **rewritten in English and adapted to Tooba's real stack** — plain xUnit `Assert`, no FluentAssertions/NSubstitute/Testcontainers in module tests, scoped test runs, and architecture baseline comparison by failure ID rather than total count. Provenance is retained in each file's frontmatter (`origin: ECC`, MIT, pinned revision `58749dcb…`). Zero Japanese characters remain in `.claude/skills/`.

## Existing, reused unchanged

| Skill | Path | Licence / owner | Note |
| --- | --- | --- | --- |
| `graphify` | `.claude/skills/graphify` | existing project install | Local, offline, `GRAPHIFY_BACKEND=none`. Never replaces ECC. |

## Built locally for Tooba

These encode what this repository actually requires. They reference authoritative documents instead of copying them, so a rule change happens in one place.

| Skill | Authority it enforces | Why a loader rather than a copy |
| --- | --- | --- |
| `tooba-backend-feature` | `.cursor/skills/tooba-backend-feature/SKILL.md` | **Loader.** Points at the canonical body so the two cannot drift. |
| `tooba-frontend-feature` | `.cursor/skills/tooba-frontend-feature/SKILL.md` | **Loader.** Same reason. |
| `tooba-form-design` | `docs/architecture/FRONTEND-ARCHITECTURE-STANDARD.md`, `NEXTJS-DESIGN-FIDELITY.md` | Form geometry, RTL behaviour, shared controls, honest evidence. |
| `tooba-multilingual` | AQ-01, central locale registry | One language authority; stable typed keys; no hardcoded customer prose. |
| `tooba-cqrs-ddd` | AQ-02, AQ-04, AQ-08, golden Offer pattern | The accepted call chain and its forbidden shortcuts. |
| `tooba-reuse-first` | AQ-03, AQ-05 | Search the graph before creating anything; shared surfaces need owner approval. |
| `tooba-architecture-review` | AQ-01..08, executable guards | Eight gates, plus how to compare baseline debt by ID rather than by count. |
| `tooba-acceptance` | Requirement-to-evidence matrix | A build is not acceptance; receipts expire when the candidate changes. |
| `tooba-parallel-planning` | Shared pack, leases, slicing | Disjoint paths, real dependencies only, no `res:repo` for product writing. |

## Omitted, and why

| Candidate | Decision | Reason |
| --- | --- | --- |
| Vercel `vercel-react-best-practices`, `vercel-composition-patterns`, `web-design-guidelines` | not installed | The project already has an authoritative frontend standard and approved design system. Adding a generic style authority would compete with it. Can be revisited on request. |
| `dotnet/skills` | not installed | Overlaps `dotnet-patterns` and `csharp-testing`. Installing both would duplicate governance. |
| Anthropic `frontend-design` | not installed | Would encourage new design, while this project requires reusing approved forms. |
| Impeccable | not installed | Audit-only and paid-adjacent; no approved visuals to audit under this task. |
| Any skill with a bundled hook or installer script | never | The task forbids executing fetched Skill content. |

## Verification performed

- Every adopted file has valid frontmatter with `name` and `description`.
- Each `name` matches its directory, which Claude Code requires for discovery.
- No credential, token or private log was sent to any external service; only public raw file reads.
- Activation evidence is recorded separately per job. Installation alone is not proof a worker used a skill.
