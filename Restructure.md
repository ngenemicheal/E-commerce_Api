# Render + Neon Migration Playbook

This playbook is for migrating the E-Commerce API from the old AWS/EC2 path to Render + Neon safely, using a branch-first workflow.

## Branch Strategy

- Base the migration branch on `dev`.
- Keep all Stages 1 to 5 on the same branch until verified.
- Point the temporary Render service to the migration branch, not `main`.
- After Stage 5 is validated:
  - Open PR: migration branch -> `dev`
  - Verify again on `dev`
  - Open PR: `dev` -> `main`
  - Sync `main` back to `dev` after merge if needed

Suggested branch:
- `chore/security-cleanup`
- or `feat/render-neon-migration`

## Stage 1: Security Hardening

**Status: Complete.** Implemented and verified locally on `chore/security-cleanup`.
The commit/push gate is still pending. No Neon or Render deployment was needed
for these checks.

### Goal
- Remove the old AWS deployment path.
- Remove shared secrets from tracked files.
- Keep local dev working.
- Make production fail fast if critical config is missing.

### Files To Review
- `.github/workflows/cd.yml`
- `src/ECommerce.Api/appsettings.json`
- `src/ECommerce.Api/appsettings.Development.json`
- `src/ECommerce.Api/Program.cs`
- `src/ECommerce.Infrastructure/Extensions/DatabaseSeeder.cs`

### Required Outcomes
- `.github/workflows/cd.yml` deleted
- shared `Jwt:SecretKey` removed from `appsettings.json`
- dev-only JWT secret moved to `appsettings.Development.json`
- production bootstrap admin required from env vars
- app fails fast in production if JWT settings are missing or weak
- build and tests pass

### Commands
```bash
cd /home/michael/projects/learning/c#/E-commerce_Api
dotnet restore
dotnet build -c Release
dotnet test
git grep -n -i -E 'Password=|SecretKey|PRIVATE KEY|ghp_|github_pat_' -- '*.yml' '*.yaml' '*.json' '*.cs'
```

### Manual Production Guard Check
```bash
cd /home/michael/projects/learning/c#/E-commerce_Api

ASPNETCORE_ENVIRONMENT=Production \
dotnet run --no-launch-profile --project src/ECommerce.Api/ECommerce.Api.csproj
```

Expected:
- In a shell with no deployment settings exported, startup fails with
  `Connection string 'DefaultConnection' not found.` The launch profile must be
  disabled because the project's local profiles select Development.
- `StartupGuardTests` isolates the remaining guards with a dummy connection
  string, so no Neon credentials or running database are needed for those tests.

### Verification Record
- [x] The EC2 CD workflow is absent. Shared `appsettings.json` has no credentials.
- [x] Development supplies local JWT and admin defaults. The seeder has no
  fallback credentials, including in Staging.
- [x] Missing issuer, audience, and blank or short signing keys fail startup.
  The published development key is rejected outside Development. For deployment,
  supply a new randomly generated secret, not a hand-written 32-character string.
- [x] Missing bootstrap email or password stops startup before migrations or
  role seeding. Set `BootstrapAdmin__Email` and `BootstrapAdmin__Password` in the
  deployment environment; do not put production values in tracked files.
- [x] The manual Production guard check failed as expected with no settings.
- [x] `dotnet restore` and `dotnet build -c Release --no-restore` succeeded.
  `dotnet test -c Release --no-build` passed all 169 tests (116 domain,
  32 application, 21 integration), including eight startup guard cases.
- [x] The tracked-file scan above matched local development values and code
  references; no production credentials were identified in those matches.

**Follow-up:** The build reported 15 NuGet warnings, including high-severity
advisories. Dependency remediation remains separate from this configuration
stage; review those advisories before exposing the service publicly.

### Commit Gate
```bash
git status
git diff
git add .
git commit -m "chore: harden configuration for render and neon"
git push -u origin <your-branch>
```

## Stage 2: Create Neon and Verify Locally

**Status: Complete.** The local API started in Production against Neon. Startup
logs showed migrations and admin/role seeding; Swagger and `GET /api/categories`
both returned HTTP 200. The operator confirmed admin login, category creation,
product creation and retrieval, and Neon password rotation. The tracked-file
scan found no matching Neon credentials.

Before Render: configure the rotated database credential and verify a fresh
connection. Use a unique password for the API admin as well. Changing the
bootstrap environment variable does not reset an already-seeded account.

### Goal
- Create the production Postgres database in Neon.
- Prove the app can connect to Neon before Render is involved.

### Neon Setup
- Create a Neon project
- Create a database for this app
- Use Neon's `postgresql://...` URI with `psql` only. For this API, use a
  semicolon-separated Npgsql connection string. Example shape (not a credential):
  `Host=<neon-host>;Port=5432;Database=neondb;Username=neondb_owner;Password=<rotated-password>;SSL Mode=VerifyFull;Channel Binding=Require`
- Preserve hostname verification and required channel binding. Never paste a
  connection error containing credentials into chat or an issue.
- Do not commit the connection string

### Local Verification
Run from the host in Bash. Paste the complete **Npgsql** string at the hidden
prompt, not at the command line. Use your intended bootstrap email and a strong
admin password separate from the Neon password. Starting the app migrates and
seeds the target database.

```bash
cd /home/michael/projects/learning/c#/E-commerce_Api

read -rsp 'Npgsql connection string: ' db; echo
read -rp 'Bootstrap admin email: ' email
read -rsp 'Bootstrap admin password: ' admin_password; echo
ASPNETCORE_ENVIRONMENT=Production \
Database__Provider=Postgres \
ConnectionStrings__DefaultConnection="$db" \
Jwt__Issuer='ECommerce.Api' \
Jwt__Audience='ECommerce.Api.Clients' \
Jwt__SecretKey="$(openssl rand -base64 32)" \
BootstrapAdmin__Email="$email" \
BootstrapAdmin__Password="$admin_password" \
dotnet run --no-launch-profile --project src/ECommerce.Api/ECommerce.Api.csproj
unset db email admin_password
```

### Expected Results
- app starts
- migrations apply successfully
- roles seed successfully
- bootstrap admin seeds successfully
- Swagger loads
- `GET /api/categories` returns successfully

### Manual API Checks
- Open `/swagger`
- `GET /api/categories`
- `POST /api/identity/login` with bootstrap admin
- create a category
- create a product

### Agent Validation Checklist
- Confirm Neon connection string is not stored in tracked files
- Confirm app starts in `Production` using Neon env vars
- Confirm database tables are created in Neon
- Confirm admin login works
- Confirm basic catalog endpoints work
- Capture any startup errors or EF migration failures

### Commit Gate
- No code change required if only environment validation was done
- If code changes were needed, rerun Stage 1 validations before commit

## Stage 3: Deploy Branch To Render

**Status: Deployed.** The operator confirmed that the Render service started and
the hosted routes they tried worked at https://e-commerce-api-k160.onrender.com
([Swagger UI](https://e-commerce-api-k160.onrender.com/swagger/)). Verify the
deployed branch/commit and health-check status in Render before final handoff.

### Goal
- Deploy the Dockerized API from the migration branch to Render using Neon.

### Render Service Settings
- Runtime: Docker
- Dockerfile path: `./Dockerfile`
- Docker context: `.`
- Branch: migration branch, not `main`
- Port: `8080`
- Health check path: `/api/categories`

### Render Environment Variables
- `ASPNETCORE_ENVIRONMENT=Production`
- `ASPNETCORE_URLS=http://+:8080`
- `PORT=8080`
- `Database__Provider=Postgres`
- `ConnectionStrings__DefaultConnection=<Npgsql key-value string from Stage 2, not a URI>`
- `Jwt__Issuer=ECommerce.Api`
- `Jwt__Audience=ECommerce.Api.Clients`
- `Jwt__SecretKey=<NEW_SECRET>`
- `Jwt__ExpiresInMinutes=60`
- `BootstrapAdmin__Email=<BOOTSTRAP_ADMIN_EMAIL>`
- `BootstrapAdmin__Password=<BOOTSTRAP_ADMIN_PASSWORD>`

### Deploy Checks
- Render build succeeds
- container starts successfully
- health check becomes healthy
- `/swagger` loads
- startup logs show migrations/seeding succeeded

### Agent Validation Checklist
- Confirm Render is deploying from the branch, not `main`
- Confirm all required env vars are present
- Confirm app listens on port `8080`
- Confirm health check on `/api/categories` passes
- Confirm no production secrets were committed to the repo during setup
- Capture Render build logs and startup logs

### Known Things To Watch
- `UseHttpsRedirection` warnings in logs
- free-tier cold starts
- bad Neon connection string formatting
- missing production env vars causing startup failure

## Stage 4: Hosted Functional Testing

**Status: Hosted functional checks passed (operator verified).** A customer
checked out and retrieved the order, was denied access to an admin-only action,
and could retrieve the same order with its items after a Render restart.
The idle interval was unknown and the first-request latency was not measured;
there is no verified cold-start timing. Separately observed application bugs
are deferred until after the migration.

### Goal
- Validate the hosted API behavior end to end.

### Test Areas
- Swagger
- admin login
- customer registration/login
- categories CRUD
- products CRUD
- cart operations
- checkout
- order retrieval
- role-protected endpoints

### Suggested Manual Test Flow
1. `GET /api/categories`
2. login as bootstrap admin
3. create a category
4. create a product
5. register a customer
6. login as customer
7. add product to cart
8. update quantity
9. checkout
10. view orders
11. verify admin-only endpoints still require admin role

### Data Verification
- Confirm created records exist in Neon
- Restart the Render service and confirm data persists

### Agent Validation Checklist
- Confirm public Swagger URL works
- Confirm auth issues valid JWTs
- Confirm carts/orders persist
- Confirm data survives restart
- Confirm first request cold-start delay is acceptable and documented

## Stage 5: Finalize and Merge Safely

**Status: Complete.** PR #2 (`dev` -> `main`) was merged as commit `b9d41a0`
after CI passed, and `dev` was then fast-forwarded to that same commit, so `dev`
and `main` are identical and hold no divergent code.

The `main` pipeline reported one failure: the `Docker Build + Push to GHCR` job
stopped with `blob unknown to registry`. That job is not needed by Render, which
builds the Dockerfile from the branch, so it was removed on `chore/ci-cleanup`.
`README.md` still contains the Phase 9 walkthrough that documents publishing and
pulling that image, which no longer matches the workflow.

Remaining operator step: point the Render service at `main` and redeploy. When
this was written, the hosted URL did not accept a connection, so the redeploy and
a post-deploy smoke check were still outstanding.

### Goal
- Clean up documentation
- merge safely through `dev`
- then promote to `main`

### Documentation Updates
Update:
- `README.md`
- deployment notes
- live URL references
- old AWS/EC2 references
- any setup instructions that still mention the removed CD workflow

### Recommended Merge Order
1. push final migration branch
2. open PR to `dev`
3. review changes and CI
4. verify Render/Neon notes still match reality
5. merge into `dev`
6. open PR `dev` -> `main`
7. merge into `main`
8. sync `main` back to `dev` if that is your workflow

### Final Validation Before Merge To Main
```bash
cd /home/michael/projects/learning/c#/E-commerce_Api
dotnet build -c Release
dotnet test
git grep -n -i -E 'Password=|SecretKey|PRIVATE KEY|ghp_|github_pat_' -- '*.yml' '*.yaml' '*.json' '*.cs'
```

### Agent Validation Checklist
- Confirm README no longer references old AWS deployment as current production
- Confirm Render production URL is documented correctly
- Confirm branch PR targets are correct
- Confirm CI passes before merge
- Confirm no new secrets are introduced
- Confirm `main` receives only verified changes

## Optional Follow-Up Stage

None of these block the migration. Each entry records the evidence found when the
migration was verified, plus the smallest useful next step. They are ordered by
risk, not by effort.

### 1. Package vulnerability remediation

Evidence from `dotnet list package --vulnerable --include-transitive`:

| Package | Resolved | Severity | Advisory |
|---|---|---|---|
| `Microsoft.Bcl.Cryptography` | 10.0.2 | High | GHSA-jhxf-6qff-p2jg |
| `Microsoft.Extensions.Identity.Core` | 10.0.11 | High | GHSA-fq9x-gv3c-8fxr |
| `Microsoft.AspNetCore.Identity.EntityFrameworkCore` | 10.0.11 | Moderate | GHSA-47j5-f64q-w7xc |
| `SSH.NET` | 2023.0.0 | High | GHSA-q939-rpr3-3284 |

- The first three are part of the deployed API. `Microsoft.Bcl.Cryptography`
  arrives transitively with the Identity/EF stack; the other two are direct
  references in `ECommerce.Infrastructure`.
- `SSH.NET` is test-only. It comes from `Testcontainers.PostgreSql` and never
  reaches the container image, so it is a lower priority than its severity suggests.
- The Identity/EF packages move as a family and are pinned at `10.0.11` in two
  projects, so the fix is to move the whole family to a patched release rather than
  bumping one package. Overriding `Microsoft.Bcl.Cryptography` alone requires an
  explicit reference.
- Next step: check NuGet for a patched `10.0.x` of the Identity/EF family. If no fix
  is published yet, record a review date instead of suppressing the warning.

### 2. Dependency pin cleanup

Evidence:
- `src/ECommerce.Application/ECommerce.Application.csproj` uses `Version="*"` for
  `MediatR`, `Mapster`, `Mapster.DependencyInjection`, and
  `FluentValidation.DependencyInjectionExtensions`. They currently resolve to
  MediatR 15.0.0, Mapster 10.0.16, and FluentValidation 12.2.0. A floating version
  means a restore can change them with no commit, which is how the MediatR
  licensing change in item 4 arrived silently.
- `NSubstitute` is pinned to `5.3.5` but resolves to `6.0.0` (NU1603) in both unit
  test projects.
- `Testcontainers.PostgreSql` is pinned to `3.11.1` but resolves to `4.0.0` (NU1603).
- `Microsoft.AspNetCore.Mvc.Testing` and `System.Net.Http.Json` are pinned to
  `9.0.0` inside a `net10.0` test project.
- `System.Net.Http.Json` does not need a reference at all (NU1510).
- Swashbuckle is referenced five times (the meta-package plus four sub-packages),
  all at `10.2.3`.
- Next step: replace every `*` with an explicit version, align each pin with the
  version that actually resolves, and consider `Directory.Packages.props` so
  versions live in one file instead of being spread across project files.

### 3. Warning cleanup in tests

Evidence: 10 nullable-reference warnings across 5 locations, all inside
`tests/ECommerce.Application.UnitTests`:
- `TestHelper.cs:39` (CS8600)
- `UseCases/CartAndOrderHandlerTests.cs:72` (CS8602) and `:151` (CS8604)
- `UseCases/CategoryHandlerTests.cs:43` (CS8602)
- `UseCases/ProductHandlerTests.cs:59` (CS8602)

Each one is a dereference of a value the compiler considers possibly null, so the
fix is either a real assertion (`result.Should().NotBeNull()`) or a null-forgiving
operator where the test already knows the value is present. The NU1510 and NU1603
warnings disappear as part of item 2.

### 4. MediatR licensing decision for production use

This carries the largest potential cost, and unlike the other items it already
affects the current code:
- The repo resolves `MediatR` **15.0.0**. MediatR 12.5.0 was the last release under
  Apache-2.0. From MediatR 13.0.0 (released 2025-07-02) the library is owned by
  Lucky Penny Software and dual-licensed: the reciprocal copyleft RPL-1.5, or a
  paid commercial licence.
- Without a licence key MediatR logs a licensing warning and is permitted for
  development and testing only, so a decision is needed before treating this API
  as production software.
- MediatR is load-bearing here. It appears in 31 files: the controllers, 22 use
  cases, and `Behaviors/ValidationBehavior.cs`. Removing it is a refactor, not a
  version change.
- Options: confirm eligibility for the free community tier, buy a commercial
  licence key, pin back to 12.5.0 (the last Apache-2.0 release), accept the RPL-1.5
  obligations, or replace MediatR with plain handlers.
- Whichever option is chosen, pin MediatR to an explicit version so the licence
  terms cannot change under the project again (see item 2).

### 5. HTTPS/proxy behavior review on Render

This is the subtlest item. Render terminates TLS at its edge proxy and forwards
plain HTTP to the container on port `8080`; that matches the app's configuration
(`ASPNETCORE_URLS=http://+:8080`). The mismatch is that
`app.UseHttpsRedirection()` in `src/ECommerce.Api/Program.cs` runs unconditionally
and the app performs no forwarded-header handling.

Because the container only ever receives HTTP, the middleware has no HTTPS port to
redirect to, so it logs a "Failed to determine the https port for redirect" warning
on the first request that reaches it. It can also answer with a redirect to an
HTTPS URL, which costs an extra round trip and looks like a failure to any client
or health check that does not follow redirects.

Two ways to resolve it:
- Add `UseForwardedHeaders` (honouring `X-Forwarded-Proto`, with `KnownProxies` or
  `KnownNetworks` set) **before** `UseHttpsRedirection`, so the app learns the
  original request already arrived over HTTPS and skips the redirect.
- Or drop `UseHttpsRedirection` in Production, since Render already enforces HTTPS
  at the edge.

Next step: run `curl -sSI https://<render-host>/api/categories` and check whether
the response is a `307`/`308` carrying an `https://` `Location` header, then look
for the HTTPS-port warning in the Render logs. This was not verified during the
migration because the hosted URL did not accept a connection at the time.

## Handoff Prompt For Any Agent

Use this repo:
- `/home/michael/projects/learning/c#/E-commerce_Api`

Rules:
- work only on the current migration branch unless explicitly told to create a new one
- never commit production secrets
- use Render + Neon only
- validate each stage before moving to the next
- do not merge to `main` until Stage 5 is complete
- if a stage changes code, rerun build/test/secret-scan before handoff
- when finishing a stage, produce:
  - changed files
  - commands run
  - results
  - risks found
  - whether it is safe to continue

## Definition Of Done

The migration is done only when:
- security hardening is complete
- Neon works
- Render branch deployment works
- hosted API flows work
- docs are updated
- PRs are merged safely through the chosen branch flow
- no production secrets are present in tracked files
