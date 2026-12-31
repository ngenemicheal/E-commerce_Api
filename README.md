# E-Commerce Web API — Clean Architecture (.NET 10)

> Production-style e-commerce REST API built with **ASP.NET Core 10**, following Clean Architecture +
> practical Domain-Driven Design (DDD). Includes EF Core / PostgreSQL persistence, optional MongoDB
> side-by-side provider toggle, ASP.NET Core Identity + JWT auth, Swagger UI, automated tests
> (domain / application / integration with Testcontainers), a 5-service Docker Compose stack,
> GitHub Actions CI and a Docker deployment on Render backed by Neon PostgreSQL.

**Live API:** https://e-commerce-api-k160.onrender.com · [Interactive Swagger docs](https://e-commerce-api-k160.onrender.com/swagger/) · [Public categories](https://e-commerce-api-k160.onrender.com/api/categories)

---

## 🎯 Feature Scope

| Area | Implemented |
|---|---|
| **Catalog** | Categories + Products CRUD (with slug-based lookup) |
| **Pricing** | `Money` value object with currency guards (USD/EUR/etc.) |
| **Stock** | `IncreaseStock / DecreaseStock` with domain invariants |
| **Identity** | Register / Login / Get Profile (ASP.NET Core Identity, JWT) |
| **Roles** | `Admin`, `Customer` role-based authorization |
| **Shopping Cart** | Add item / update qty / remove item / clear / sum totals |
| **Orders** | Checkout (Cart → Order + OrderItems), state machine, Cancel |
| **Order State Machine** | `Pending → Paid → Shipped → Delivered`; Cancel valid from `Pending` / `Paid` |
| **Validation** | FluentValidation pipeline behavior via MediatR |
| **Error Handling** | Global middleware → proper HTTP status codes + problem details |
| **API Documentation** | Swagger UI + OpenAPI 3.0 JSON (always on, not dev-only) |
| **Persistence Toggles** | `Database:Provider = Postgres | Mongo` (Identity always stays on Postgres) |
| **Containerization** | Dockerfile (multi-stage) + docker-compose (5 services + volumes) |
| **CI (GitHub Actions)** | Workflow runs build + 3 test layers on every push / PR. See [.github/workflows/ci.yml](file:///home/michael/projects/learning/c#/E-commerce_Api/.github/workflows/ci.yml) |
| **Hosted deployment** | Render builds the repository Dockerfile. The API uses Neon PostgreSQL; `/api/categories` is the health-check path. |

Explicitly out of scope (for now): payment gateway, shipping carriers, email, reviews, search, CDN, frontend.

---

## 🏗️ Architecture

Clean Architecture — dependencies always point **inward**.

```
ECommerce.slnx
├── src/
│   ├── ECommerce.Domain/             ← No external deps. Pure business rules.
│   │   ├── Entities/                 Category, Product, Cart, CartItem, Order, OrderItem
│   │   ├── ValueObjects/             Money (immutable, currency-aware)
│   │   ├── Enums/                    OrderStatus, Role
│   │   ├── Interfaces/               I{Aggregate}Repository + IUnitOfWork (ISP)
│   │   └── Exceptions/               InvalidPriceException, CurrencyMismatchException…
│   │
│   ├── ECommerce.Application/        ← Depends ONLY on Domain
│   │   ├── UseCases/                 MediatR IRequest / IRequestHandler pairs
│   │   │   ├── Categories/           Create / List / GetById / Update / Delete
│   │   │   ├── Products/             Create / List (paged) / GetById / GetBySlug /…
│   │   │   ├── Carts/                AddItemToCart, UpdateQuantity, ClearCart…
│   │   │   ├── Orders/               Checkout, ListMyOrders, GetById, CancelOrder…
│   │   │   └── Identity/             Register, Login, GetCurrentUserProfile
│   │   ├── DTOs/                     CategoryDtos, ProductDtos, CartDtos, OrderDtos, IdentityDtos
│   │   ├── Mappings/                 CatalogMappingProfile, CommerceMappingProfile (Mapster IRegister)
│   │   ├── Behaviors/                ValidationBehavior<TRequest,TResponse>
│   │   ├── Validators/               FluentValidation AbstractValidator per command
│   │   ├── Interfaces/               ICurrentUserService, IDateTimeProvider, IIdentityService
│   │   └── Exceptions/               NotFoundException<T>, ConflictException, ForbiddenException…
│   │
│   ├── ECommerce.Infrastructure/     ← Depends on Domain + Application
│   │   ├── Persistence/
│   │   │   ├── ECommerceDbContext.cs          EF Core (PostgreSQL / Identity tables)
│   │   │   ├── Configurations/                IEntityTypeConfiguration per aggregate
│   │   │   ├── Migrations/                    20260912041737_InitialCreate (EF auto)
│   │   │   ├── Repositories/                  Ef*Repository.cs (Postgres impls)
│   │   │   └── MongoDb/                       Mongo*Repository.cs + MongoUnitOfWork
│   │   ├── Identity/                  AppUser, IdentityService, JwtSettings
│   │   ├── Extensions/                InfrastructureServiceCollectionExtensions, DatabaseSeeder
│   │   └── Services/                  DateTimeProvider
│   │
│   └── ECommerce.Api/                 ← Composition root. Depends on Infrastructure + Application
│       ├── Controllers/               Categories, Products, Carts, Orders, Identity
│       ├── Middleware/                ExceptionHandlingMiddleware
│       ├── Services/                  CurrentUserService
│       └── Program.cs                 DI, Auth, Swagger, MigrateAndSeed, pipeline
│
└── tests/
    ├── ECommerce.Domain.UnitTests/           116 tests — pure domain invariants
    ├── ECommerce.Application.UnitTests/       32 tests — handlers with NSubstitute mocks
    └── ECommerce.Api.IntegrationTests/        22 tests — WebApplicationFactory + Testcontainers.PostgreSql
```

### Persistence — Dual provider toggle

Identity (users / roles) **always runs on Postgres**. For catalog + commerce data, switch provider with a single key in `appsettings.json`:

```json
{ "Database": { "Provider": "Postgres" } }
```

Supported values: `Postgres` (default) or `Mongo`. Both implementations have the same repository surface.

---

## ⚙️ Prerequisites

| Tool | Min Version | Notes |
|---|---|---|
| .NET SDK | **10.0.100+** | `dotnet --list-sdks` to check |
| Docker Engine | **24+** | `docker version` |
| Docker Compose | **v2+** | `docker compose version` (v2, not python docker-compose) |
| (Optional) dotnet-ef | **10.0.x** | `dotnet tool install --global dotnet-ef` — only for adding new migrations |

---

## 🚀 Quick start (3 ways)

### Option 1: Docker Compose (recommended — one command, 5 services)

```bash
cd <repo-root>

# Builds + pulls images, starts all services.
docker compose up --build -d
```

Wait ~60 seconds for migrations + identity seed to run, then open in your browser:

| URL | What |
|---|---|
| **http://localhost:8080/swagger** | ✅ Swagger UI (interactive API docs) |
| http://localhost:8080/api/products | REST endpoint — returns `PagedResponse<ProductResponse>` |
| http://localhost:8082 | Adminer (PostgreSQL UI; server = `ecommerce-postgres`, user = postgres, pw = postgres, db = ecommerce) |
| http://localhost:8081 | Mongo Express (basic auth: admin / admin) |

To stop while preserving data:

```bash
docker compose down
# data lives in named Docker volumes:
#   e-commerce_api_ecommerce_pg_data
#   e-commerce_api_ecommerce_mongo_data
#   e-commerce_api_ecommerce_aspnet_keys

docker compose up -d   # resumes with persisted data + identities
```

To fully reset: `docker compose down -v` (destroys volumes).

---

### Option 2: Run API locally, DBs in Docker

```bash
# 1. Start only Postgres + MongoDB containers:
docker compose up -d postgres mongodb

# 2. Restore + build + run the API:
dotnet restore
dotnet build
dotnet run --project src/ECommerce.Api/ECommerce.Api.csproj
```

Swagger UI: https://localhost:5001/swagger (or whatever ASP.NET Core picks via launchSettings.json).
Migrations + seed run on startup — database is ready before first request.

---

### Option 3: Everything native (Postgres installed locally)

1. Set up PostgreSQL, create db `ecommerce`, user `postgres` / pw `postgres`
2. Update `src/ECommerce.Api/appsettings.Development.json` → `ConnectionStrings:DefaultConnection`
3. Run `dotnet run --project src/ECommerce.Api/ECommerce.Api.csproj`

---

## 🔐 Local development credentials (not for the hosted API)

| Email | Password | Role |
|---|---|---|
| `admin@example.com` | `Admin123!` | Admin + Customer |

For registration, use `POST /api/identity/register`:

```json
{
  "email": "you@example.test",
  "password": "Strong@123",
  "firstName": "Jane",
  "lastName": "Doe"
}
```

New users are automatically assigned the `Customer` role. Elevate to `Admin` via direct SQL or a custom command.

---

## 🧪 Testing

Phase 6 delivered the test suite, since grown to **170/170 tests across 3 layers**. Run them:

```bash
# All 3 test projects (sequential):
dotnet test tests/ECommerce.Domain.UnitTests/ECommerce.Domain.UnitTests.csproj
dotnet test tests/ECommerce.Application.UnitTests/ECommerce.Application.UnitTests.csproj
dotnet test tests/ECommerce.Api.IntegrationTests/ECommerce.Api.IntegrationTests.csproj
```

Current scoreboard:

| Layer | # Tests | Run time | Technology |
|---|---|---|---|
| **Domain.UnitTests** | 116 | ~1 s | xUnit + FluentAssertions. No I/O allowed. Tests entity/value-object invariants. |
| **Application.UnitTests** | 32 | ~15 s | xUnit + FluentAssertions + **NSubstitute 6.x**. Handlers invoked directly with substituted repositories, ICurrentUser, IDateTimeProvider. Mapster config cloned per class (isolation). |
| **Api.IntegrationTests** | 22 | ~25 s | xUnit + `WebApplicationFactory<Program>` + **Testcontainers.PostgreSql** (throwaway postgres:16-alpine per collection). Full HTTP pipeline incl. JWT auth, EF migrations, Identity seed. Shared via `[CollectionDefinition]` so 3 test classes reuse ONE container. |

### Educational highlights in the tests

- **Money tests expose a subtle bug** we fixed: Money ctor validated currency length *before* `Trim()` → `InvalidCurrencyException` on `"  eur  "`. All value objects now **normalize first, then validate**.
- **Order tests expose a Guid getter anti-pattern**: `static Guid ValidCustomerId => Guid.NewGuid()` created a *different id each access*, so `CreateFromCart` got mismatched customerIds. Pattern fixed by capturing once in a helper factory.
- **NSubstitute sequential Returns gotcha**: mixing lambdas and values in `Returns(value, lambda, lambda)` is a `CS1503`. Either go all-lambda or use a closure call-counter. See `CartAndOrderHandlerTests.cs`.
- **Mapster test isolation**: `TypeAdapterConfig.GlobalSettings.Clone()` + `Scan(ApplicationAssembly)` per test class, so GlobalSettings singleton isn't polluted across classes.
- **Integration tests use IClassFixture** but the Program class is `internal` from top-level statements, so `[InternalsVisibleTo("ECommerce.Api.IntegrationTests")]` lives in `ECommerce.Api.csproj`.

---

## 🐳 Docker deep-dive (Phase 7 deliverables)

### `Dockerfile` — 3-stage multi-stage

```
mcr.microsoft.com/dotnet/sdk:10.0   AS build    (restore + build Release)
  └─► publish stage                    (dotnet publish /p:UseAppHost=false → /app/publish)
       └─► mcr.microsoft.com/dotnet/aspnet:10.0 AS final   (runtime only, ~250 MB)
```

Key details:
- `/p:UseAppHost=false` mirrors the `ECommerce.Api.csproj` property — produces a framework-dependent DLL instead of a native binary.
- **Layer caching optimization**: `COPY *.csproj → RUN dotnet restore` FIRST, then `COPY src/` second. Reordering code means Docker hits the cache from restore onward.
- `.dockerignore` strips `bin/`, `obj/`, `tests/`, `.git/`, `*.md`, so build context is ~50 KB (not 300+ MB).

### `docker-compose.yml` — 5 services with health-based ordering

| Service | Image | Ports | Healthcheck |
|---|---|---|---|
| `postgres` | postgres:17-alpine | 5432:5432 | `pg_isready -U postgres` every 5 s |
| `mongodb` | mongo:7 | 27017:27017 | `mongosh ping` every 10 s |
| `adminer` | adminer:latest | 8082:8080 | — |
| `mongo-express` | mongo-express:1.0.2-20-alpine3.19 | 8081:8081 | — |
| ✨ **api** (new) | `ecommerce-api:local` (build from ./Dockerfile) | 8080:8080 | `wget --spider /api/categories` every 15 s, start_period=60 s |

Startup ordering is guaranteed with `depends_on: condition: service_healthy` — the API container doesn't even start until both DBs accept connections, so `MigrateAndSeedAsync` can never fail with "Npgsql connection refused".

### Environment variables as config (docker-compose)

The compose file uses the standard Docker double-underscore convention to override nested `IConfiguration` sections:

| env var | replaces appsettings key |
|---|---|
| `Database__Provider=Postgres` | `{ "Database": { "Provider": "Postgres" } }` |
| `ConnectionStrings__DefaultConnection=Host=postgres;…` | `ConnectionStrings:DefaultConnection` |
| `MongoDb__ConnectionString=mongodb://…` | `MongoDb:ConnectionString` |
| `Jwt__SecretKey=THIS_IS_A_…` | `Jwt:SecretKey` |

This is the canonical way to provide config to a container — you never have to mount or rebuild for env-specific settings.

---

## 🌱 Adding new entities / migrations (dotnet-ef)

When you change domain entities or `ECommerceDbContext`:

```bash
# Create migration:
dotnet ef migrations add NewFeatureName \
  --project src/ECommerce.Infrastructure/ECommerce.Infrastructure.csproj \
  --startup-project src/ECommerce.Api/ECommerce.Api.csproj

# Apply migrations (or just restart API — MigrateAndSeed runs on startup):
dotnet ef database update \
  --project src/ECommerce.Infrastructure/ECommerce.Infrastructure.csproj \
  --startup-project src/ECommerce.Api/ECommerce.Api.csproj
```

---

## 🛠️ Troubleshooting

| Symptom | Likely cause | Fix |
|---|---|---|
| `NETSDK1064 Package Microsoft.CodeAnalysis.Analyzers 3.11.0 was not found` during Docker build | Using `--no-restore` on `dotnet build` in SDK 10.0.401 (NuGet cache path issue) | Never pass `--no-restore` to `dotnet build / publish` inside Dockerfile |
| `TRAIEngine memfd_create` stderr warning with `dotnet run` | TRAE sandbox kernel capability | Cosmetic only. Suppress with `<UseAppHost>false</UseAppHost>` (already done in Api csproj) |
| DataProtection keys re-generated → logged-out users | Keys written to `$HOME/.aspnet/DataProtection-Keys` by default which isn't a volume | Already handled: Program.cs redirects keys to `/tmp/ecommerce-aspnet-keys`. Docker compose mounts it as named volume `ecommerce_aspnet_keys`. |
| 401 Unauthorized on POST /api/categories with valid JWT | Check "Bearer " scheme in Authorization header, and that `role=Admin` is in the token's `role` claims | Login → inspect jwt.io → confirm role claim present |
| `CurrencyMismatchException` when adding cart items | Each cart product price's `Currency` must match all other lines | Catalog seed uses `USD`; keep it consistent when creating test products |
| `InvalidOrderStatusTransitionException: Cannot Cancel from Shipped` | Order state machine allows Cancel from `Pending` or `Paid` only | Work around in tests by not advancing past `Paid` before calling Cancel |

---

## 🗺️ Roadmap phases: 0 → 9

See [ROADMAP.md](file:///home/michael/projects/learning/c#/E-commerce_Api/ROADMAP.md) for the complete phase-by-phase plan.

Phase legend — **Completed phases (9/9)**:
- ✅ 0 Environment, 1 Solution structure, 2 Domain, 3 Application, 4 Infrastructure, 5 Presentation (API + Mongo), 6 Testing (170 tests), 7 Docker Containerization
- ✅ **8 GitHub Actions — CI** · Build + 3 test layers on every push / PR → [ci.yml](file:///home/michael/projects/learning/c#/E-commerce_Api/.github/workflows/ci.yml)
- **9 Deployment** · The original EC2/RDS exercise has been retired. For current Render and Neon instructions, see the [migration playbook](Restructure.md).


## 🔵 Continuous Integration (current state)

`.github/workflows/ci.yml` runs a single job, **`Build + Test`** (`build_and_test`), on
every push and pull request to `main`, `dev`, and `feat/**` / `fix/**` / `feature/**` /
`chore/**` branches, plus a manual `workflow_dispatch` trigger. The job:

1. `actions/checkout`
2. Setup the .NET 10 SDK (`10.0.x`)
3. `dotnet restore`
4. `dotnet build --no-restore -c Release`
5. run the three test layers in separate steps — Domain, Application, Integration
6. upload the `.trx` results as a build artifact

`Build + Test` is the only required status check on `main`.

> **Retired:** the workflow once also ran a `docker_push` job that built and pushed an
> image to **GHCR** (GitHub Container Registry) on `main`. That job has been removed —
> Render builds the repository `Dockerfile` itself, so no registry push is required.
> The walkthrough below is the original Phase 8 learning material, kept for reference.
> Treat the **GHCR / Docker Hub** steps in it as historical: they no longer describe
> the pipeline.

### Historical walkthrough (Phase 8 — GHCR job retired)

### Goal (per ROADMAP.md lines 328–351)

Push to `main` (or open a PR) → GitHub **automatically** runs:
1. `actions/checkout`
2. Setup .NET 9/10 SDK
3. `dotnet restore`
4. `dotnet build --no-restore`
5. (Optional but required for integration tests) spin up a PostgreSQL service container
6. `dotnet test --no-build`
7. (Retired) On SUCCESS → `docker build` + tag image + push to **GHCR** or Docker Hub
❌ Failure at any step → red ✖️ on the commit / PR.

### Step-by-step plan for you (open a PR and go step by step)

---

### 🔹 Step 1 — Prepare your GitHub repo

1. Create a new GitHub repo (if you haven't already):
   ```bash
   cd /home/michael/projects/learning/c#/E-commerce_Api
   git remote add origin https://github.com/<your-username>/E-commerce_Api.git
   ```
2. `git push -u origin main` (or whatever your default branch is)
3. Browse to repo → **Settings → Secrets and variables → Actions** — we'll add secrets later in step 7.

---

### 🔹 Step 2 — Create the workflow file

Create `.github/workflows/ci.yml`:

```
E-commerce_Api/
├── .github/
│   └── workflows/
│       └── ci.yml         ← HERE
├── src/
├── tests/
└── docker-compose.yml
```

Every GitHub Actions workflow needs 5 core concepts:
- **on**: when does it run? (push, pull_request, manual)
- **jobs**: logical units of work (run on a machine called a "runner")
- **runs-on**: what OS? (`ubuntu-latest` is standard / free / Docker-compatible)
- **steps**: sequential commands inside a job (each runs in the same shell unless `uses:` a composite action)
- **services**: long-running containers attached to the job (like PostgreSQL!)

#### Suggested workflow skeleton you can fill out:

```yaml
# <repo-root>/.github/workflows/ci.yml
name: CI

on:
  push:
    branches: [ main ]            # build on every push to main
  pull_request:
    branches: [ main ]            # build every PR targeting main
  workflow_dispatch:              # manual trigger button from Actions tab

jobs:
  build_and_test:
    name: Build + Test
    runs-on: ubuntu-latest

    # ---- STEP 5 (below) will require a PostgreSQL service container
    services:
      postgres:
        image: postgres:16-alpine
        env:
          POSTGRES_DB: ecommerce_test
          POSTGRES_USER: postgres
          POSTGRES_PASSWORD: postgres
        ports:
          - 5432:5432
        options: >-
          --health-cmd "pg_isready -U postgres"
          --health-interval 5s
          --health-timeout 5s
          --health-retries 10

    steps:
      - name: 1. Checkout code
        uses: actions/checkout@v4

      - name: 2. Setup .NET SDK
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '10.0.x'     # SDK 10 latest — matches project's <TargetFramework>net10.0</TargetFramework>

      - name: 3. Restore NuGet packages
        run: dotnet restore   # will pick up ECommerce.slnx; if not, specify each project path

      - name: 4. Build (no-restore)
        run: dotnet build --no-restore -c Release /p:UseAppHost=false

      # Before running tests: Integration tests use Testcontainers (their own Postgres).
      # To avoid confusion we run them *separately* from Domain + Application unit tests.
      # Unit tests DON'T need PostgreSQL, so they can use localhost service only for Integration tests.

      - name: 5a. Domain Unit Tests
        run: dotnet test tests/ECommerce.Domain.UnitTests/ECommerce.Domain.UnitTests.csproj --no-build -c Release -v minimal --logger "trx;LogFileName=domain.trx"

      - name: 5b. Application Unit Tests
        run: dotnet test tests/ECommerce.Application.UnitTests/ECommerce.Application.UnitTests.csproj --no-build -c Release -v minimal --logger "trx;LogFileName=app.trx"

      - name: 5c. API Integration Tests (use the GitHub services postgres? keep Testcontainers?)
        # CHOICE A (simpler! Recommended for now): keep Testcontainers.
        #   The workflow simply needs Docker available → ubuntu-latest runners have Docker preinstalled.
        #   Testcontainers auto-pulls postgres:16-alpine at test time — no service config needed.
        # CHOICE B: pass ConnectionStrings__DefaultConnection pointing at ${{ job.services.postgres }}
        #   You'd refactor ECommerceApiFactory to NOT spin up Testcontainers but read from the env var.
        run: dotnet test tests/ECommerce.Api.IntegrationTests/ECommerce.Api.IntegrationTests.csproj --no-build -c Release -v minimal --logger "trx;LogFileName=integration.trx"

      # Optional: upload test results → visible in Actions UI's "Summary" page
      - name: Publish test results
        uses: actions/upload-artifact@v4
        with:
          name: test-results
          path: '**/TestResults/*.trx'
        if: always()        # even if tests fail, still show artifacts

  docker_push:
    name: Docker Build + Push to GHCR
    needs: build_and_test       # only runs if build_and_test succeeded
    runs-on: ubuntu-latest
    if: github.event_name == 'push' && github.ref == 'refs/heads/main'

    permissions:
      contents: read
      packages: write           # REQUIRED for GHCR push

    steps:
      - uses: actions/checkout@v4

      - name: Log in to GitHub Container Registry
        uses: docker/login-action@v3
        with:
          registry: ghcr.io
          username: ${{ github.actor }}
          password: ${{ secrets.GITHUB_TOKEN }}   # auto-provided by Actions, no need to create

      - name: Extract metadata (tags, labels)
        id: meta
        uses: docker/metadata-action@v5
        with:
          images: ghcr.io/${{ github.repository }}
          tags: |
            type=sha,format=long,prefix=
            type=ref,event=branch
            type=raw,value=latest,enable={{is_default_branch}}

      - name: Build + push
        uses: docker/build-push-action@v6
        with:
          context: .
          file: ./Dockerfile
          push: true
          tags: ${{ steps.meta.outputs.tags }}
          labels: ${{ steps.meta.outputs.labels }}
```

---

### 🔹 Step 3 — Commit + push, watch it fail on purpose

```bash
git add .github/workflows/ci.yml
git commit -m "ci: add GitHub Actions workflow"
git push
```

Open your repo → **Actions** tab. You should see the `build_and_test` job kick off.
Common **first-run failures** to expect (and learn from):

| Failure | Fix |
|---|---|
| `Could not find any project to restore` | `dotnet restore` needs an explicit project/sln argument. Your `.slnx` file isn't a real MSBuild solution — pass the 3 project paths separated by space, or pass `src/ECommerce.Api/ECommerce.Api.csproj` (it transitively restores Domain / App / Infra). |
| `Unknown package source` or 401 from nuget | No action needed — default nuget.org works. |
| Integration tests hang for 10 minutes then timeout | Docker daemon not started on runner? Testcontainers pulling too slow? Add verbosity `-v n` to the test step. |
| `NSubstitute throws` on CI but not locally | Transitive version differences. Our csproj pins NSubstitute 5.3.5 which resolves to 6.0.0 — OK, but keep an eye on it. |

---

### 🔹 Step 4 — Make it green

Iterate on the workflow until you see:

```
✅ build_and_test  —  build + test  succeeded (all 170 tests passing)
✅ docker_push     —  retired; this job no longer exists
```

Once green, test the failure path by **intentionally breaking one line** (e.g. change a `dotnet build` parameter to a non-existent config) and push. You must see the **red X** badge. Revert the break and confirm green again. This confirms the workflow actually validates commits.

---

### 🔹 Step 5 — (RETIRED) Verify the GHCR image was actually pushed

> This step is historical. The GHCR push job has been removed and no image is published
> to a registry; Render builds the repository `Dockerfile` directly.

After a green push to `main`:
1. Go to your GitHub profile → **Packages**
2. You should see a package called `ghcr.io/<your-user>/e-commerce_api:latest`
3. Copy the pull command shown on the page and run it locally:
   ```bash
   docker pull ghcr.io/<your-user>/e-commerce_api:latest
   docker run --rm -it -p 9090:8080 ghcr.io/<your-user>/e-commerce_api:latest
   ```
4. Navigate to http://localhost:9090/swagger → you should see Swagger UI.

> 💡 If the container refuses to start: Did you set env vars for `ConnectionStrings__DefaultConnection`? Without it the app tries to use `Host=localhost` and there is no Postgres inside the image. Use the local docker-compose file with Postgres + the GHCR image as your `api` service `image:` instead of `build:`.

---

### 🔹 Step 6 — Add a status badge to the README

Once CI is stable, repo → Actions → ⋮ menu on `CI` workflow → **Create status badge**.
Copy the markdown and paste it at the **top of your README** so every visitor sees a green `CI: passing` flag.

```markdown
[![CI](https://github.com/<you>/E-commerce_Api/actions/workflows/ci.yml/badge.svg)](https://github.com/<you>/E-commerce_Api/actions)
```

---

### 🔹 Step 7 (Extra credit) — Secrets + Docker Hub push

If you prefer **Docker Hub** instead of GHCR:

1. Create a Docker Hub account → Settings → Security → **New Access Token** (store it, it's shown once)
2. Go to GitHub repo → **Settings → Secrets and variables → Actions → New repository secret**:
   - Name: `DOCKERHUB_USERNAME`, Value: `<your docker id>`
   - Name: `DOCKERHUB_TOKEN`, Value: `<access token>`
3. Replace the `docker/login-action` block in your workflow:
   ```yaml
   - uses: docker/login-action@v3
     with:
       username: ${{ secrets.DOCKERHUB_USERNAME }}
       password: ${{ secrets.DOCKERHUB_TOKEN }}
   ```
4. Change `metadata-action@v5` `images:` to `<your-docker-id>/ecommerce-api`
5. Push and watch it push to hub.docker.com.

---

### ✅ Phase 8 self-checklist — you're done when:

- [ ] Every push / PR → Actions tab runs `build_and_test` with 0 errors
- [ ] 170 tests show **Passed** in the step log
- [ ] Breaking a test → red ✖️; fixing → green ✔️
- [ ] README shows CI status badge with live state

---

## Hosted deployment: Render + Neon

Render runs the API container on port `8080`. Database credentials, the JWT signing key, and bootstrap admin settings belong in Render's environment, not in Git. The [migration playbook](Restructure.md) lists the settings and the PR sequence: migration branch to `dev`, then `dev` to `main`.

For a read-only smoke check, open the [product catalog](https://e-commerce-api-k160.onrender.com/api/products) or the [OpenAPI document](https://e-commerce-api-k160.onrender.com/swagger/v1/swagger.json). Swagger's **Try it out** sends real requests to the service you're viewing; use your local API for disposable write tests.

**HTTPS and the Render proxy:** Render terminates TLS at its edge and forwards plain HTTP to the container on port `8080` (`ASPNETCORE_URLS=http://+:8080`). The app therefore never serves HTTPS itself in Production, so `app.UseHttpsRedirection()` is enabled only *outside* Production — calling it in Production logs `Failed to determine the https port for redirect` and adds a pointless extra round trip. Render's edge already redirects HTTP clients to HTTPS.

**Cold start:** this runs on Render's free tier, which spins a service down after a period of inactivity, so the first request after an idle window pays a cold-start penalty. The exact idle threshold and first-request latency were not measured during hosted verification.

**Dependency licensing:** `MediatR` is pinned to **12.5.0**, the last release published under Apache-2.0. That keeps the project free of any commercial-licence obligation and removes the startup licence warning that later versions log. See [FollowUp-Playbook.md](FollowUp-Playbook.md) Stage 4 for the decision and reasoning.

### Historical lessons from the retired EC2 deployment (not current setup instructions)

Documented here so future-you doesn't re-learn them the hard way:

1. **EC2 launch screen "SSH from My IP" is a trap for SSH CD.** GitHub Actions runners come from a huge, ever-changing pool of Azure public IPs. You must add a *second* SSH security-group rule of `0.0.0.0/0 + ::/0` alongside the My IP rule, and rely on RSA `.pem` key strength (not on source-IP restriction) for SSH auth. Symptom if you forget: `nc -zv $host 22` works from home but GitHub Actions runner reports `dial tcp :22: i/o timeout`.
2. **appleboy/ssh-action's `envs_format: auto` line prints two harmless `bash: auto: command not found` warnings.** Remove the `envs_format:` line entirely — environment forwarding still works, secrets still mask, and the two noise lines go away.
3. **Inside the remote SSH script, `set -euo pipefail` will crash on `${GITHUB_SHA:0:7}` slice + default.** The runner env vars are in the runner process, not auto-forwarded to the non-interactive EC2 bash. Use the action's `envs:` list to pass them explicitly, and either drop `-u` or add explicit `VAR="${GITHUB_SHA:-fallback}"` defaults for every injected variable before the first use.
4. **Use a 4-step connectivity DEBUG step before troubleshooting SSH keys.** Add a temporary step that runs `getent hosts $SSH_HOST` + `nc -zv 22` + key length checks from the runner. It costs ~10 s per run, and immediately distinguishes "SG is blocking TCP 22" (nc timeout) from "I accidentally pasted a truncated private key into secrets" (nc reachable, key length <1 000 chars).
5. **Skip ECS/Fargate on a first learning deployment.** The ECS Console wizard wraps service creation in a CloudFormation stack that rolls back with *"Stack rollback paused"* banners and zero actionable error messages. Go EC2 Ubuntu + `docker compose` first (exact same pattern as your laptop), then add the complexity of ECS only if you need auto-scaling, spot fleets, or scheduled tasks.
6. **`workflow_dispatch:` button is the primary iteration loop for CD debugging.** Don't burn 20 tag pushes per session. Fix bugs on a chore branch, merge up the chain to main, then use **Actions → Workflow → Run workflow → pick branch=main** 20 times. Only when it's clean, push a real annotated `v*` tag for the production history.

---

## 📚 Learning map (files you should look at first if you want to deepen each concept)

| Concept | Files to study |
|---|---|
| DDD value objects + equality | [Money.cs](file:///home/michael/projects/learning/c#/E-commerce_Api/src/ECommerce.Domain/ValueObjects/Money.cs) |
| Entity invariants + state machine | [Order.cs](file:///home/michael/projects/learning/c#/E-commerce_Api/src/ECommerce.Domain/Entities/Order.cs) |
| Repository abstraction (interface segregation) | [ICartRepository.cs](file:///home/michael/projects/learning/c#/E-commerce_Api/src/ECommerce.Domain/Interfaces/ICartRepository.cs) |
| MediatR + CQRS handler | [Checkout.cs](file:///home/michael/projects/learning/c#/E-commerce_Api/src/ECommerce.Application/UseCases/Orders/Checkout.cs) |
| FluentValidation pipeline behavior | [ValidationBehavior.cs](file:///home/michael/projects/learning/c#/E-commerce_Api/src/ECommerce.Application/Behaviors/ValidationBehavior.cs) |
| Dual persistence (EF vs Mongo same interface) | Compare `EfProductRepository.cs` → `MongoProductRepository.cs` under Infrastructure/Persistence/ |
| JWT auth wiring (Program.cs) | [Program.cs](file:///home/michael/projects/learning/c#/E-commerce_Api/src/ECommerce.Api/Program.cs#L30-L53) |
| Testcontainers + WAF<Program> | [ECommerceApiFactory.cs](file:///home/michael/projects/learning/c#/E-commerce_Api/tests/ECommerce.Api.IntegrationTests/ECommerceApiFactory.cs) |
| Docker multi-stage + compose depends_on | [Dockerfile](file:///home/michael/projects/learning/c#/E-commerce_Api/Dockerfile), [docker-compose.yml](file:///home/michael/projects/learning/c#/E-commerce_Api/docker-compose.yml) |

---
