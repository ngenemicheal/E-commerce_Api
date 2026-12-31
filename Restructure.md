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

This is not required for the Render migration, but should be tracked separately:
- package vulnerability remediation
- dependency pin cleanup
- warning cleanup in tests
- MediatR licensing decision for production use
- HTTPS/proxy behavior review on Render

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
