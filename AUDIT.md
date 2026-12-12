# IncidentIQ audit and change report

## What the uploaded project was
A ~30 KB single-file MVP: `Program.cs` (all endpoints in minimal-API one-liners), `Models.cs`, `Monitor.cs`, a bare `main.tsx` + `style.css` frontend, a demo server and a README that itself listed what was missing.

## Findings in the original (all addressed)
| # | Area | Problem | Resolution |
|---|---|---|---|
| 1 | Architecture | All logic in two files, no layering, no DTO/validation attributes, minified code | Layered backend: Domain, Data, Contracts, Controllers, Monitoring, Services, Security, Hubs |
| 2 | Monitoring | One global `SemaphoreSlim(1,1)` serialised **every** check (no concurrency; a slow service delayed all others; manual checks blocked the scheduler) | `CheckCoordinator` (per-service overlap guard) + DB claim + `MaxConcurrentChecks` semaphore |
| 3 | Monitoring | Fixed 8 s client timeout, expected status hard-coded to 2xx, latency threshold fixed, timeouts/network errors stored without a reason | Per-service timeout, expected status, latency threshold, failure/recovery thresholds; error text stored |
| 4 | Monitoring | Loop used `Task.Delay(ct)` unguarded, checks ran sequentially inside the poll cycle | Resilient poll loop, graceful shutdown that awaits in-flight checks |
| 5 | Incidents | Trigger rule counted mixed Down/Slow results together; severity derived from the latest check only | Explicit state machine (`HealthEvaluator`) with separate Down/Degraded paths, escalation, recovery thresholds, unit-tested |
| 6 | Correlation | One optional `DependsOn`, parent link only if the parent failed **first** (README admitted order dependence) | Many dependencies, transitive, both detection orders, cycle prevention |
| 7 | Authorization | Only "project owner" isolation; JWT carried no roles; no Admin/Developer/Viewer | Identity roles + project roles, `ProjectAccess` check on every project route, 404 for non-members, Viewers read-only |
| 8 | Ingestion | **One global ingest key from env; any serviceId from any project was accepted** (cross-project log injection); null message could throw | Per-project hashed API keys, service must belong to the key's project, rate limiting, redaction, validation |
| 9 | SSRF | Allow-list of one hostname only; otherwise unusable; no IP checks | `TargetGuard`: scheme/credential checks, DNS resolution, private/loopback/link-local/CGNAT/ULA blocking, opt-in override for demo |
| 10 | AI | Raw Groq response and upstream status code proxied to the browser; nothing stored; no fallback | Evidence builder (redacted, bounded), stored reports, Groq failure handled, rule-based fallback, prompt-injection-aware prompt |
| 11 | Missing | Redis, Serilog, service edit/delete, retention, notifications table, report download, analytics, React Flow graph, Tailwind/shadcn/Recharts, project CRUD, members, API key management | Implemented |
| 12 | Auth hardening | Password minimum 8, no lockout, no rate limiting, claim mapping relied on defaults | Min 10 + complexity, lockout, rate limiter, explicit claim mapping, SignalR user id provider |
| 13 | SignalR | Hub had no per-project authorisation and pushed a bare "changed" event to the owner only | Group subscriptions verified via `ProjectAccess`; typed events (`check.completed`, `incident.*`, `notification`) |
| 14 | Swagger | No bearer scheme, so authenticated endpoints could not be tried | Bearer security scheme and requirement |
| 15 | Config | `ConnectionStrings__Main`, ad-hoc keys | Typed options, documented env vars, `.env.example`, compose healthchecks incl. Redis |
| 16 | Tests | Only a trivial rules test | about 55 test cases incl. SQLite-backed correlation/retention tests |

## Technology decisions
- **.NET 10 / EF Core 10 / Npgsql 10 / Swashbuckle 10**: versions aligned (`10.0.x`). Swashbuckle 10 uses Microsoft.OpenApi 2.x, so the bearer requirement uses the delegate overload.
- **shadcn/ui**: shadcn components are source files copied into the repo; the core primitives (button, input, card, badge, modal, select) are included in that style (`components.json` provided, `cn()` helper, CVA variants) so more can be added with `npx shadcn add`. Radix-based primitives (dialog, dropdown) were deliberately not added to keep the dependency set small; the modal is a small accessible custom component.
- **SQLite in tests**: unit tests use SQLite in-memory (real constraints, `ExecuteDelete`) rather than EF InMemory, which ignores unique indexes and does not support bulk delete.

## Verification status (please read)
| Check | Result |
|---|---|
| Frontend `tsc --noEmit` | passes |
| Frontend `vite build` | passes |
| C# syntax (tree-sitter parse of all 45 files incl. tests) | passes, 0 errors |
| C# compilation, xUnit run, Docker build, end-to-end run | **not executed**: the build environment has no .NET SDK and cannot reach NuGet |

I reviewed the C# by hand for API/type correctness, but a first `dotnet build` may still surface small compile issues (most likely spots: Swashbuckle 10 `OpenApi` types in `Program.cs`, nullable warnings). CI will report them immediately.

## Known limitations / next steps
- EF migrations are not committed (requires the .NET SDK); the app falls back to `EnsureCreated`. Generate `InitialCreate` before production.
- Notifications are in-app/real-time only; no email/Slack/webhook delivery yet.
- No refresh tokens; JWT lifetime is 8 h and stored in `localStorage`.
- Service dependency visualisation uses automatic layering, not drag-to-connect editing.
- The overlap guard is process-local plus a DB claim; two API instances will not double-run a due check, but a manual check on instance B does not see a scheduled check on instance A.
- SSRF: DNS is validated before each probe, but a DNS-rebinding race between validation and connect is possible; for hardened deployments run the API in a network segment without access to internal services.
- Frontend has no automated tests (type-check + build only).
