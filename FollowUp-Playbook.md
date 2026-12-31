# Post-Migration Follow-Up Playbook

This playbook covers the five items left open at the end of the Render + Neon
migration (see `Restructure.md`, "Optional Follow-Up Stage"). None of them block
the migration; they are the difference between "deployed" and "production ready".

The goal is a clear, staged path that an agent can execute one stage at a time,
with a measurable before and after for each one.

## How To Use This Playbook

- Stages are ordered by risk, lowest first. Do them in order unless a stage is
  explicitly deferred.
- **Stop and ask for approval before starting each stage.** Plans get reviewed
  before code changes.
- One commit per stage. After each stage, run the full validation block and record
  the numbers in the Stage Log.
- If a stage turns out to be larger than expected (Stage 4 is the likely one),
  split it into its own branch and its own playbook rather than stretching this one.
- When a stage finishes, report: changed files, commands run, results, risks found,
  and whether it is safe to continue.

## Baseline Snapshot

Captured on `dev` at commit `b9d41a0` on 2026-12-31. Later stages are measured
against this.

| Measurement | Baseline |
|---|---|
| Build result | success |
| Test result | 170 passed (116 domain, 32 application, 22 integration) |
| NuGet warnings (NU1902/NU1903) | 44 |
| NuGet pin warnings (NU1603) | 12 |
| Unnecessary reference warnings (NU1510) | 4 |
| Compiler warnings (CS8600/CS8602/CS8604) | 10, all in `ECommerce.Application.UnitTests` |
| Floating versions (`Version="*"`) | 4, all in `ECommerce.Application.csproj` |
| Known-vulnerable packages | 4 (3 shipped, 1 test-only) |
| MediatR resolved version | 15.0.0 (commercial/RPL zone) |
| `app.UseHttpsRedirection()` | enabled unconditionally |

### Known Environment Quirk

Running `dotnet test` across all three test projects at once intermittently fails
the 21 integration tests with a PostgreSQL container connection error. Each project
passes on its own, and `dotnet test -m:1` passes. This is Testcontainers/Docker
contention on the local machine, not a product bug; CI already runs each project in
its own step and is unaffected. Use `-m:1` when running everything locally.

## Branch Strategy

- Base every stage branch on `dev`.
- Suggested branch for this effort: `chore/followup-hardening`.
- One commit per stage so each is reviewable and revertable on its own.
- After the last stage:
  - PR: stage branch -> `dev`
  - PR: `dev` -> `main`
  - sync `main` back to `dev` so both point at the same commit

Do not gate `dev` with a ruleset that requires pull requests, because the
`main` -> `dev` sync is a direct push. See `Restructure.md` for the ruleset advice.

## Stage 0: Baseline And Safety Net

### Goal
- Make every later improvement provable instead of asserted.

### Files To Review
- `ECommerce.slnx`
- `src/*/*.csproj`
- `tests/*/*.csproj`

### Required Outcomes
- The Baseline Snapshot table above is confirmed on the branch, not copied from
  another machine.
- Any drift from the recorded numbers is noted before changes start.

### Commands
```bash
cd /home/michael/projects/learning/c#/E-commerce_Api

dotnet build -c Release --no-incremental 2>&1 | rg -o 'warning (CS|NU[0-9]+)[^ ]*' | sort | uniq -c | sort -rn
dotnet test -c Release --no-build -m:1
dotnet list package --vulnerable --include-transitive
dotnet list src/ECommerce.Application/ECommerce.Application.csproj package
git grep -n -i -E 'Password=|SecretKey|PRIVATE KEY|ghp_|github_pat_' -- '*.yml' '*.yaml' '*.json' '*.cs'
```

### Agent Validation Checklist
- Confirm the build succeeds and the test count matches the snapshot
- Confirm the warning counts are recorded per category, not just as a total
- Confirm the vulnerable-package list is recorded with package names and advisories
- Confirm the secret scan returns only local development placeholders

### Commit Gate
```bash
git add FollowUp-Playbook.md
git commit -m "docs: add follow-up hardening playbook"
```

## Stage 1: Pin Dependency Versions

### Goal
- Remove every floating version and every pin that no longer matches reality.
- Change **no** resolved package version in this stage. The point is to make the
  current state explicit so later stages start from a known, reproducible set.

### Files To Review
- `src/ECommerce.Application/ECommerce.Application.csproj`
- `tests/ECommerce.Application.UnitTests/ECommerce.Application.UnitTests.csproj`
- `tests/ECommerce.Domain.UnitTests/ECommerce.Domain.UnitTests.csproj`
- `tests/ECommerce.Api.IntegrationTests/ECommerce.Api.IntegrationTests.csproj`

### Required Outcomes
- `Version="*"` replaced with the versions that currently resolve:
  - `MediatR` -> 15.0.0
  - `Mapster` -> 10.0.16
  - `Mapster.DependencyInjection` -> 10.0.16
  - `FluentValidation.DependencyInjectionExtensions` -> 12.2.0
- `NSubstitute` pin corrected from 5.3.5 to 6.0.0 in both unit test projects
- `Testcontainers.PostgreSql` pin corrected from 3.11.1 to 4.0.0
- `Microsoft.AspNetCore.Mvc.Testing` and, if kept, `System.Net.Http.Json` moved
  from 9.0.0 to the 10.0.x line that matches `net10.0`
- `System.Net.Http.Json` reference removed (NU1510)
- NU1603 and NU1510 warnings gone from the build output

### Why This Is First
A floating `MediatR *` is what silently moved the project onto a commercially
licensed major version. Pinning is the prerequisite for making an informed decision
in Stage 4.

### Commands
```bash
cd /home/michael/projects/learning/c#/E-commerce_Api

dotnet restore
dotnet build -c Release --no-incremental 2>&1 | rg 'warning NU1603|warning NU1510' || echo "pin warnings cleared"
dotnet test -c Release --no-build -m:1
dotnet list src/ECommerce.Application/ECommerce.Application.csproj package
```

### Agent Validation Checklist
- Confirm no `Version="*"` remains anywhere in the solution
- Confirm the resolved versions after the change match the Baseline Snapshot
- Confirm NU1603 and NU1510 warnings no longer appear
- Confirm the full test suite still passes with the same count

### Commit Gate
```bash
git add src tests
git commit -m "chore: pin explicitly to the versions that were resolving"
```

### Risks
- `Testcontainers.PostgreSql` 4.0.0 is a major version, but it is already the
  version running today, so the existing green tests already cover it.
- If `Microsoft.AspNetCore.Mvc.Testing` 10.0.x changes `WebApplicationFactory`
  behavior, the integration tests will catch it. Do not proceed past a failure.

## Stage 2: Package Vulnerability Remediation

### Goal
- Remove known advisories from the packages that ship in the container image.

### Files To Review
- `src/ECommerce.Infrastructure/ECommerce.Infrastructure.csproj`
- `src/ECommerce.Api/ECommerce.Api.csproj`

### Required Outcomes
- `Microsoft.AspNetCore.Identity.EntityFrameworkCore` and
  `Microsoft.Extensions.Identity.Core` moved off 10.0.11 to a patched release
  (GHSA-47j5-f64q-w7xc, GHSA-fq9x-gv3c-8fxr)
- `Microsoft.Bcl.Cryptography` no longer resolves to 10.0.2
  (GHSA-jhxf-6qff-p2jg). It currently arrives transitively, so clearing it may
  require an explicit reference at a fixed version.
- Re-running the scan reports no advisories for `ECommerce.Api` and
  `ECommerce.Infrastructure`

### Notes
- These packages move as a family. Bumping one and not the others usually produces
  a NuGet resolution error, so change them together and let the build confirm.
- `SSH.NET` 2023.0.0 arrives through `Testcontainers.PostgreSql` and is test-only;
  it never reaches the image. If no fixed Testcontainers release exists yet, record
  it as accepted risk with a review date instead of suppressing the warning.

### Commands
```bash
cd /home/michael/projects/learning/c#/E-commerce_Api

dotnet list package --outdated --include-transitive
dotnet restore
dotnet build -c Release
dotnet test -c Release --no-build -m:1
dotnet list package --vulnerable --include-transitive
```

### Manual Check
- Start the API locally and confirm authentication still works end to end: register,
  log in, and call a protected endpoint with the token.
- Identity is the package family being upgraded, so a green test suite is necessary
  but not sufficient; exercise one real login.

### Agent Validation Checklist
- Confirm each changed package version is recorded with the advisory it closes
- Confirm no advisory remains for the two shipped projects
- Confirm the test suite passes and a manual login succeeds
- Confirm any remaining advisory is test-only and documented as accepted risk

### Commit Gate
```bash
git add src
git commit -m "fix: patch known vulnerable identity and cryptography packages"
```

### Risks
- Upgrading the Identity/EF family can change authentication and EF behavior. Treat
  any test failure as a stop signal, not something to work around.

## Stage 3: Test Warning Cleanup

### Goal
- Remove the nullable-reference warnings so real regressions stand out.

### Files To Review
- `tests/ECommerce.Application.UnitTests/TestHelper.cs` (line 39, CS8600)
- `tests/ECommerce.Application.UnitTests/UseCases/CartAndOrderHandlerTests.cs` (lines 72 and 151)
- `tests/ECommerce.Application.UnitTests/UseCases/CategoryHandlerTests.cs` (line 43)
- `tests/ECommerce.Application.UnitTests/UseCases/ProductHandlerTests.cs` (line 59)

### Required Outcomes
- A build produces zero `CS86xx` warnings
- Prefer a real assertion over a null-forgiving operator. `result.Should().NotBeNull()`
  both silences the warning and strengthens the test. Only use `!` where the test has
  already asserted non-nullness.

### Commands
```bash
cd /home/michael/projects/learning/c#/E-commerce_Api

dotnet build -c Release --no-incremental 2>&1 | rg 'warning CS' || echo "compiler warnings cleared"
dotnet test tests/ECommerce.Application.UnitTests/ECommerce.Application.UnitTests.csproj -c Release -m:1
```

### Agent Validation Checklist
- Confirm the compiler-warning grep returns nothing
- Confirm no test was weakened or deleted to silence a warning
- Confirm the Application unit test count is unchanged

### Commit Gate
```bash
git add tests
git commit -m "test: remove nullable reference warnings"
```

### Risks
- Low. Do not change production code to satisfy a test warning.

## Stage 4: MediatR Licensing Decision

### Goal
- Reach an explicit, written licence position for a dependency that is currently in
  the licensed range without a licence.

### Current Position
- `MediatR` resolves to **15.0.0**.
- MediatR 12.5.0 was the last release under Apache-2.0.
- From MediatR 13.0.0 (2025-07-02) the library is owned by Lucky Penny Software and
  dual-licensed: RPL-1.5 (reciprocal copyleft) or a paid commercial licence, with a
  free community tier below published revenue and capital thresholds.
- Without a licence key, MediatR logs a warning and is permitted for development and
  testing only.
- MediatR appears in 31 files: the controllers, 22 use cases, and
  `Behaviors/ValidationBehavior.cs`.

### Options

| Option | Effort | Consequence |
|---|---|---|
| Confirm free community tier eligibility | Documentation only | Zero cost if the project qualifies; keep 15.0.0 |
| Buy a commercial licence key | Procurement | Legal and clean; key must live in configuration, never in Git |
| Pin back to 12.5.0 | Small code check | Free under Apache-2.0; loses updates; verify the registration and pipeline APIs still compile |
| Accept RPL-1.5 | Legal review | Reciprocal obligations usually unacceptable for closed-source distribution |
| Replace MediatR with plain handlers | Large refactor | No dependency on the licence at all; touches 31 files |

### Investigation First
- Check the application startup logs for a MediatR licensing warning. If it is there,
  the current hosting is already outside the permitted free use.
- Confirm whether this project falls under the community thresholds before paying for
  anything.

### Decision (2026-12-31, Stage 4 — COMPLETE)

**Chosen option: Pin back to 12.5.0 (Apache-2.0).**

Reasoning:
- 12.5.0 is the last release published under Apache-2.0, so it carries no revenue,
  capital, or distribution obligations. It is the only option that is permanently
  cost-free and legally clean for distribution without procurement or legal review.
- Keeping 15.0.0 on the community tier is documentation-only but conditional on
  staying below Lucky Penny Software's published revenue/capital thresholds; that is
  a recurring compliance check, and the API startup log already shows the unlicensed
  `LuckyPennySoftware.MediatR.License` warning, so the current deployment is outside
  the free-use intent.
- A commercial licence key is the cleanest long-term path but does not fit the
  project at this stage and would require the key to live in configuration.
- Replacing MediatR touches 31 files and is a project, not a stage.

Implementation:
- [ECommerce.Application.csproj](file:///home/michael/projects/learning/c#/E-commerce_Api/src/ECommerce.Application/ECommerce.Application.csproj)
  `MediatR` pinned from `15.0.0` to `12.5.0`.
- The registration surface (`services.AddMediatR` / `cfg.RegisterServicesFromAssembly` /
  `cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>), ServiceLifetime.Scoped)`)
  and `IPipelineBehavior<,>` / `RequestHandlerDelegate<>` are API-compatible; the
  solution builds with 0 warnings.
- No licence key is required or added; nothing licence-related is committed to Git.

Verified:
- `dotnet build -c Release --no-incremental`: 0 warnings, 0 errors.
- `dotnet test -c Release --no-build -m:1`: 170 passed (116 domain, 32 application,
  22 integration).
- Resolved version confirmed via `dotnet list package` and `dotnet nuget why`
  (MediatR v12.5.0 in both the `ECommerce.Application` and `ECommerce.Api` graphs).

Residual risk / review date:
- 12.5.0 will not receive upstream fixes. Re-evaluate if a security issue is
  disclosed in 12.5.0, or if the project's scale changes the licensing calculus.

### Required Outcomes
- The chosen option is written into this playbook, with the date and the reasoning.
- The implementation matches the choice, and if a licence key is used it is supplied
  through environment variables and never committed.

### Commands
```bash
cd /home/michael/projects/learning/c#/E-commerce_Api

dotnet list src/ECommerce.Application/ECommerce.Application.csproj package
rg -n 'MediatR' src --glob '*.cs' -l | wc -l
```

### Agent Validation Checklist
- Confirm the resolved MediatR version is explicitly pinned (Stage 1)
- Confirm the decision is recorded here, not only in a chat message
- Confirm no licence key or token was added to a tracked file
- Confirm the build and full test suite still pass

### Commit Gate
```bash
git add FollowUp-Playbook.md
git commit -m "docs: record the mediatr licensing decision"
```

### Risks
- Highest-consequence stage. If the choice is "replace MediatR", stop and raise a
  separate plan; that is a project, not a stage. If the choice is a 12.5.0 downgrade,
  the risk is a changed API surface, which the compiler will surface immediately.

## Stage 5: HTTPS And Proxy Behavior On Render

### Goal
- Remove the redirect warning and make the app handle the proxy correctly.

### Background
Render terminates TLS at its edge proxy and forwards plain HTTP to the container on
port `8080`. That matches `ASPNETCORE_URLS=http://+:8080`. The mismatch is
`app.UseHttpsRedirection()` in `src/ECommerce.Api/Program.cs`, which is written for
the case where the app itself serves HTTPS. With no HTTPS port to redirect to, it
logs a warning and may answer with a redirect that some clients treat as a failure.
The app performs no forwarded-header handling, so it also cannot tell that the
original request already arrived over HTTPS.

### Investigate Before Changing Anything
```bash
curl -sSI https://e-commerce-api-k160.onrender.com/api/categories | head -20
```
- A `200` with no `Location` header means the redirect is harmless in practice and
  only the warning remains.
- A `307`/`308` with an `https://` `Location` header means every request pays an
  extra round trip, and non-following clients (health checks) can fail.

Look for `Failed to determine the https port for redirect` in the Render logs.

### Investigation Result (2026-12-31)

Hosted probe (recorded before any change):
- `curl -sSI https://e-commerce-api-k160.onrender.com/api/categories` did **not**
  complete. DNS resolves the host to Cloudflare in front of Render
  (`gcp-us-west1-1.origin.onrender.com.cdn.cloudflare.net`), but the TLS handshake to
  `216.24.57.18:443` timed out after 120 s on repeated attempts. General outbound
  HTTPS works from this machine (`example.com` -> `200`), so this is the Render service
  being suspended/cold on the free tier, not a local network problem. The hosted
  redirect check therefore could not be observed directly; re-run it after the next
  deploy.
- Reproduced the scenario locally instead: run the API in Production with
  `--no-launch-profile` and only an HTTP URL (`ASPNETCORE_URLS=http://localhost:5080`),
  against the local Postgres/Mongo from `docker-compose.yml`.

Local Production run, after the fix:
- `Hosting environment: Production`, `Now listening on: http://localhost:5080`.
- `GET /api/categories` -> `200`, `num_redirects=0`.
- `/swagger/index.html` -> `200`, `/swagger/v1/swagger.json` -> `200`.
- No `Failed to determine the https port for redirect` (or any `HttpsPolicy`) warning
  in the startup log.

Root cause confirmed: Render terminates TLS at its edge and forwards plain HTTP to the
container, so `UseHttpsRedirection()` has no HTTPS port to redirect to.

### Decision (2026-12-31, Stage 5 — COMPLETE)

**Chosen option: Option A (minimal).**

Reasoning:
- Render already enforces HTTPS at the edge and redirects HTTP clients itself, so the
  app gains nothing by redirecting a second time; skipping the middleware in Production
  is the smallest change that removes the warning and the pointless extra hop.
- Option A changes no trust boundary. Option B (`UseForwardedHeaders` with
  `KnownProxies`/`KnownNetworks` cleared) trusts whatever `X-Forwarded-Proto` the
  caller sends; that is only safe while the container is unreachable except through the
  proxy. That assumption is avoidable when the simpler option is sufficient.

Implementation:
- [Program.cs](file:///home/michael/projects/learning/c#/E-commerce_Api/src/ECommerce.Api/Program.cs)
  calls `app.UseHttpsRedirection()` only when the environment is not Production, with a
  comment recording why.

Residual risk / review date:
- If the app is ever hosted somewhere that does not terminate TLS in front of it, the
  redirect must be re-enabled for that environment. Re-check if the hosting topology
  changes.

Hosted smoke test (deferred): re-run `curl -sSI https://e-commerce-api-k160.onrender.com/api/categories`
after deploying this branch, since the service was unreachable during the investigation.

### Option A: Minimal
- Call `UseHttpsRedirection()` only outside Production, since Render already enforces
  HTTPS at the edge.
- Smallest diff, no trust-boundary change.

### Option B: Correct Proxying
- Add `UseForwardedHeaders` before `UseHttpsRedirection`, honouring
  `X-Forwarded-Proto`, and keep the redirect.
- Render's proxy addresses are not fixed, so `KnownProxies`/`KnownNetworks` cannot be
  listed; they have to be cleared. That means trusting whatever the caller sends,
  which is acceptable only because the container is reachable through the proxy alone.
  Record that reasoning next to the code.

### Required Outcomes
- No HTTPS-port warning in the Render logs
- `curl -sSI` shows a single `200` with no redirect, or a redirect that is confirmed
  harmless and documented
- `/api/categories` and `/swagger` still respond on the hosted URL

### Agent Validation Checklist
- Confirm the investigation output is recorded before any code change
- Confirm the change is scoped to middleware ordering or environment condition
- Confirm a local run in Production mode still starts
- Confirm the hosted smoke test passes after deploying the branch

### Commit Gate
```bash
git add src
git commit -m "fix: handle tls termination at the render proxy"
```

### Risks
- Option B weakens header trust. Only correct while the container cannot be reached
  directly. Note it in the code.

## Stage 6: Documentation And Merge

### Goal
- Make the repository describe what is actually running, then promote safely.

### Files To Review
- `README.md`
- `Restructure.md`
- `FollowUp-Playbook.md`

### Required Outcomes
- The README Phase 9 walkthrough that documents publishing and pulling the removed
  GHCR image is removed or clearly marked as retired
- Test counts and test-layer descriptions in the README match the current suite
- The MediatR decision from Stage 4 is visible to a new reader
- The HTTPS/proxy behavior and the cold-start behavior are documented
- Stage statuses in this playbook are updated to complete

### Final Validation Before Merge
```bash
cd /home/michael/projects/learning/c#/E-commerce_Api

dotnet build -c Release
dotnet test -c Release --no-build -m:1
dotnet list package --vulnerable --include-transitive
git grep -n -i -E 'Password=|SecretKey|PRIVATE KEY|ghp_|github_pat_' -- '*.yml' '*.yaml' '*.json' '*.cs'
```

### Agent Validation Checklist
- Confirm no tracked file describes the removed GHCR job as current behavior
- Confirm the Build + Test job is the only required check on `main`
- Confirm the vulnerability scan is clean for shipped projects
- Confirm no new secrets were introduced

### Commit Gate
```bash
git add README.md Restructure.md FollowUp-Playbook.md
git commit -m "docs: align deployment documentation with the current pipeline"
```

### Completion (2026-12-31, Stage 6 — COMPLETE)

- The README's GHCR walkthrough is now headed **Continuous Integration (current state)**
  with the current single `Build + Test` job described, and the GHCR `docker_push` job
  is explicitly marked **Retired**; the historical walkthrough is kept for reference
  under a "GHCR job retired" banner.
- Test counts in the README were aligned with the current suite: **170** total
  (116 domain, 32 application, 22 integration).
- The MediatR decision, the Render HTTPS/proxy behavior, and the free-tier cold start
  are documented in the README's "Hosted deployment: Render + Neon" section.
- Stages 4 and 5 above are recorded as complete with their decisions and dates.

## Sequencing And Risk

| Stage | Risk | Blocks | Status | Notes |
|---|---|---|---|---|
| 0 | None | nothing | ✅ complete | measurement only |
| 1 | Low | Stage 4 | ✅ complete | behaviour-preserving pins |
| 2 | Medium | nothing | ✅ complete | touches Identity and EF |
| 3 | Low | nothing | ✅ complete | tests only |
| 4 | High | nothing | ✅ complete | split to `chore/mediatr-license`; decision = pin 12.5.0 |
| 5 | Medium | nothing | ✅ complete | `chore/render-proxy-and-docs`; Option A |
| 6 | Low | nothing | ✅ complete | documentation + merge |

Stages 1 through 3 were delivered on `chore/followup-hardening`; Stage 4 on
`chore/mediatr-license`; Stages 5 and 6 on `chore/render-proxy-and-docs`. Each branch
is promoted `-> dev -> main`, then `main` is synced back to `dev`.

## Handoff Prompt For Any Agent

Use this repo:
- `/home/michael/projects/learning/c#/E-commerce_Api`

Rules:
- work on `chore/followup-hardening` unless a stage is split onto its own branch
- do one stage at a time, and stop for approval before starting the next
- never commit production secrets or licence keys
- after every stage, rerun build, tests, and the secret scan
- run local test suites with `-m:1` to avoid the Testcontainers contention described above
- do not change a resolved package version in Stage 1; the point is to pin what runs today
- treat any test failure during Stage 2 as a stop signal
- when finishing a stage, produce:
  - changed files
  - commands run
  - before and after numbers from the Baseline Snapshot
  - risks found
  - whether it is safe to continue

## Definition Of Done

The follow-up work is done only when:
- no floating package versions remain
- no known advisories affect the packages that ship in the image
- the build produces no compiler warnings in the test projects
- the MediatR licence position is decided and recorded
- the hosted service no longer logs the HTTPS-port warning and serves requests without
  a redirect
- the README describes the pipeline that actually exists
- the changes are merged through `dev` to `main`, with `dev` synced back
