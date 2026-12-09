# LLM-Trace-Coding-Platform

A full-stack web application for **qualitative coding of LLM traces**. It lets researchers import LLM execution traces (OpenTelemetry OTLP/JSONL), perform **open coding** and **axial coding** on them, define **assessment/judge criteria**, and generate AI-assisted analysis — keeping a human in the loop at every step.

This document is the primary onboarding reference for developers joining the project. It is derived directly from the source code, configuration, and the Architecture Decision Records under [`docs/ADR/`](docs/ADR).

---

## 1. Project Overview

### Purpose

The platform supports a qualitative-research workflow over LLM traces:

1. **Import traces** — upload OTLP/JSONL trace files into a project version.
2. **Open coding** — annotate individual traces / trace groups with codes.
3. **Axial coding** — group open codes into higher-level categories (AI-assisted, non-iterative generation). Each axial code includes judge guidelines (how to recognise the behaviour in an unseen trace) and, for every grouped open code, a quote plus a justification of why it belongs.
4. **Assessment & Judge templates** — define evaluation criteria and generate LLM-judge templates from coded data.
5. **Statistics / Overview** — view aggregate analytics per project version.

A local LLM (via **Ollama**) powers the AI-assisted generation steps. The design is explicitly **human-in-the-loop** ([ADR-017](docs/ADR/ADR-017-human-in-the-loop-design-principle.md)) and **local-first** ([ADR-022](docs/ADR/ADR-022-local-first-deployment.md)).

### User workflow

```mermaid
flowchart TD
    Start([Open the app]) --> Project["Load projects; create a project or open an existing one"]
    Project --> Version["Create a project version"]
    Version --> Import["Import trace file(s) into the version<br/>OTLP/JSONL"]
    Import --> OpenCode["Open-code traces or trace groups<br/>save annotations"]
    OpenCode --> Axial["Generate axial codes from the version's open codes"]

    Axial --> Template["Generate judge template(s) from axial codes"]
    Axial -. "Optional: add or edit positive / negative examples" .-> Examples["Add examples to axial codes"]
    Examples --> Template

    Template --> Judge["Run the judge on selected trace data"]
    Template -. "Optional: edit a generated template" .-> EditTemplate["Review and save template edits"]
    EditTemplate --> Judge

    Judge --> Results["View judge run results"]
    Results -. "Optional, in Test templates mode" .-> Evaluate["Review each verdict and reasoning<br/>submit evaluation feedback"]
    Results --> NextTraces["Use judge output to prepare new trace file(s)<br/>(manual step)"]
    Evaluate --> NextTraces
    NextTraces --> Version
```

This is an iterative workflow: judge results inform the next trace file(s), which are imported into a new project version before coding and judging again. Preparing those files is a manual step outside the app. Example editing, template editing, and human evaluation of judge output are optional; output evaluation is available when testing templates.

### High-level architecture

```mermaid
flowchart LR
    Browser["User's browser"]

    subgraph Compose["Docker Compose"]
        Frontend["Frontend container<br/>React 19 + Vite SPA<br/>nginx :8080 (host :3000)"]
        Backend["Backend container<br/>ASP.NET Core .NET 10 API :8080<br/>modular monolith / CQRS"]
        Migrator["MigrationRunner container<br/>applies each module's EF Core migrations<br/>then exits"]
        Database[("PostgreSQL 18<br/>persistent volume")]
    end

    LLM["LLM provider outside Compose<br/>self-hosted Ollama by default (EduCloud, SSH tunnel)<br/>OpenRouter / Gemini configurable"]

    Browser -->|"Loads SPA (HTTP)"| Frontend
    Frontend <-->|"REST / JSON request + response<br/>VITE_API_URL (default :8080)"| Backend
    Backend -->|"EF Core / Npgsql<br/>read and write application data"| Database
    Migrator -->|"EF Core MigrateAsync<br/>creates / updates module schemas"| Database
    Backend -->|"Microsoft.Extensions.AI<br/>OllamaSharp or OpenAI-compatible client"| LLM
```

The backend is a **modular monolith** ([ADR-001](docs/ADR/ADR-001-modular-monolith-architecture.md)): each domain is an isolated .NET project with its own `DbContext` and migrations, communicating through `*.Contracts` projects rather than direct references ([ADR-005](docs/ADR/ADR-005-contracts-pattern-inter-module-communication.md)). A separate **MigrationRunner** console app applies all module migrations on startup. Everything is orchestrated with Docker Compose ([ADR-014](docs/ADR/ADR-014-docker-docker-compose.md)).

The browser loads the frontend from nginx; the React app then calls the backend API using the build-time `VITE_API_URL` (the request runs in the browser, not from the nginx container). The API handles application requests and LLM calls; the one-shot MigrationRunner independently updates the shared PostgreSQL database before exiting. In the default Compose configuration, the backend connects to Ollama running outside the Compose network.

> **Note on ADR naming:** Some ADRs reference "Next.js". The actual frontend is **React 19 + Vite** (a single-page app), not Next.js. Trust the code over the ADR titles where they conflict.

### Main technologies

| Area            | Technology                                                                |
| --------------- | ------------------------------------------------------------------------- |
| Backend         | ASP.NET Core Minimal APIs on **.NET 10**                                  |
| Backend pattern | CQRS via source-generated **Mediator** (`Mediator.SourceGenerator` 3.0.1) |
| ORM             | **Entity Framework Core 10** + Npgsql (PostgreSQL provider)               |
| Database        | **PostgreSQL 18**                                                         |
| AI abstraction  | **Microsoft.Extensions.AI** + **OllamaSharp** (Ollama provider)           |
| Validation      | **FluentValidation 12** (pipeline behavior)                               |
| Logging         | **Serilog** (console sink)                                                |
| Frontend        | **React 19** + **TypeScript 5** + **Vite 8**                              |
| Data fetching   | **TanStack React Query 5**                                                |
| UI              | **Radix UI Themes** + `lucide-react` + `@visx` charts                     |
| Routing         | **React Router 7**                                                        |
| Testing         | xUnit + NSubstitute + Shouldly (backend); Vitest + Cypress (frontend)     |

---

## 2. Tech Stack (details)

- **Backend framework:** ASP.NET Core Minimal APIs (.NET 10, `Microsoft.NET.Sdk.Web`). Entry point registers modules and maps endpoint groups.
- **Frontend framework:** React 19 + Vite 8 with the **React Compiler** enabled (`babel-plugin-react-compiler` via `@vitejs/plugin-react`).
- **Database:** PostgreSQL 18 (Docker image `postgres:18`).
- **ORM:** EF Core 10 with `Npgsql.EntityFrameworkCore.PostgreSQL`. **One `DbContext` per module** ([ADR-004](docs/ADR/ADR-004-separate-dbcontext-per-module.md)).
- **Authentication:** ⚠️ **Not implemented yet.** Every endpoint hardcodes `UserId = new Guid("EC1145A3-869D-4B06-B4AE-7308D85839B7")` with a `// TODO: Get from claims` comment. Entities implement `IUserOwned` and use `entity.HasAccess(userId)` so auth can be slotted in later ([ADR-023](docs/ADR/ADR-023-userid-forward-compatibility.md)).
- **Message brokers:** None. Inter-module communication is in-process via Mediator + Contracts.
- **Cloud services:** None required for local dev. CI pushes images to **Docker Hub** and runs **SonarQube** analysis. The LLM runs on a self-hosted Ollama server (Fontys EduCloud, default model `qwen3.5:35b-a3b`) reached through an SSH tunnel; no cloud LLM subscription or API key is needed.
- **Other important libraries:** `Scriban` (templating, used in Judge template generation), `Serilog.AspNetCore`, `Swashbuckle.AspNetCore` (Swagger), `react-resizable-panels` ([ADR-010](docs/ADR/ADR-010-react-resizable-panels.md)), `@visx/*` (charts).

---

## 3. Project Structure

```
LLM-Trace-Coding-Platform/
├── backend/                 # .NET 10 solution (LlmTracing.sln)
│   ├── Api/                 # Entry point: hosts, endpoints, DI wiring, Swagger, CORS
│   ├── Shared/              # Result<T>, ErrorCode, validation behavior, AI ChatClientBuilder
│   ├── Shared.Tests/
│   ├── MigrationRunner/     # Console app: applies every module's EF migrations on startup
│   ├── <Module>/            # Domain module (DbContext + Features/ CQRS handlers)
│   ├── <Module>.Contracts/  # Cross-module query/response types (no circular deps)
│   ├── <Module>.Tests/      # xUnit unit tests for that module
│   ├── Dbcompose.yaml       # DB-only compose (Postgres + migrator) for local/dev/tests
│   ├── dockerfile           # Builds the Api image
│   ├── global.json          # Pins .NET SDK 10
│   └── dotnet-tools.json    # Local tools (csharpier)
├── frontend/
│   └── webapp/              # React 19 + Vite SPA
│       ├── src/             # Application source (see §5)
│       ├── cypress/         # E2E tests + DB seed/reset helpers
│       ├── Dockerfile       # Multi-stage build → nginx static serve
│       ├── nginx.conf       # Serves the built SPA on port 8080
│       └── package.json
├── docs/ADR/                # Architecture Decision Records (ADR-001 … ADR-028)
├── .github/workflows/       # CI/CD pipelines (backend, frontend, e2e, release, sonar)
├── docker-compose.yaml      # Full stack: frontend + backend + db + migrator
└── README.md
```

### Backend modules

Each domain module follows the same internal layout (`Data/`, `Features/`, `Extensions/`). Current modules:

| Module               | Responsibility                                                                    |
| -------------------- | --------------------------------------------------------------------------------- |
| `Projects`           | Project management (note: the `DbContext` lives under the `Project/` project)     |
| `ProjectVersions`    | Versioning within projects                                                        |
| `Traces`             | Trace import (OTLP/JSONL), querying, **and open-coding features**                 |
| `AxialCodes`         | Axial code generation / interpretation, incl. judge guidelines and justifications |
| `AssessmentCriteria` | Evaluation criteria definitions                                                   |
| `JudgeTemplates`     | LLM-judge template generation (uses Scriban)                                      |
| `Statistics`         | Aggregate analytics per version                                                   |
| `Settings`           | LLM provider configuration (`ChatClientConfiguration`)                            |
| `Shared`             | Cross-cutting: `Result<T>`, `ErrorCode`, validation pipeline, `ChatClientBuilder` |

> There are also `Opencode/` and `Opencode.Contracts/` projects, but `Api/Program.cs` does **not** register an Opencode module — open-coding endpoints currently live inside the `Traces` module (`EditOpenCode`, `GetVersionOpencode`, etc.). Treat the standalone `Opencode` project as legacy unless you confirm otherwise.

The `*.Contracts` projects exist so one module can call another via Mediator without a circular project reference (e.g. `ProjectVersions` resolves a project through `Projects.Contracts`).

---

## 4. Backend

### Entry point — `Api/Program.cs`

`Program.cs` is the composition root. In order it:

1. Configures Kestrel + `FormOptions` for a **500 MB** max request/upload size (large trace files).
2. Registers Swagger, the source-generated Mediator (`AddMediator`, scoped lifetime), and each module's DI via `Add<Module>Module(configuration)`.
3. Configures CORS from `Cors:AllowedOrigins` (comma-separated).
4. Configures Serilog from configuration + console sink.
5. Maps each module's endpoint group (`Map<Module>Endpoints()`).

### API architecture

- **Minimal APIs**, grouped by module under `Api/Endpoints/<Module>/`. Each file is a static class with a `Map…Endpoints(this WebApplication app)` extension method, tagged with `.WithTags("…")` for Swagger.
- Endpoints are thin: they build a request/query record and `await mediator.Send(request)`, then call `.ToHttpResult()`.
- **REST conventions** ([ADR-012](docs/ADR/ADR-012-restful-api-design.md)), versioned under `/v1/...`, e.g.
  `GET /v1/projects/{projectId:guid}/versions/{versionId:guid}/traces`.

### CQRS feature structure ([ADR-006](docs/ADR/ADR-006-cqrs-mediatr.md))

There are no traditional Controllers/Services/Repositories. Each use case is a self-contained vertical slice under `Features/`:

```
Features/
  ImportTraces/
    ImportTracesRequest.cs          # Record + inline FluentValidation validator
    ImportTracesHandler.cs          # IRequestHandler<TRequest, Result<TResponse>>
    ImportTracesResponse.cs         # Response DTO
  GetTraceGroupSummary/
    GetTraceGroupSummaryQuery.cs     # Queries use *Query.cs / *QueryValidator.cs
    GetTraceGroupSummaryHandler.cs
    GetTraceGroupSummaryResponse.cs
```

- **Handlers** = the "service" layer. They take a request, use the module's `DbContext` directly (no separate repository layer — EF Core's `DbSet`/`IQueryable` is the repository), and return `Result<T>`.
- **Models / Entities** live in `<Module>/Data/Models/` and the `DbContext` in `<Module>/Data/`. Entities implement `IUserOwned`.
- **Configuration / DI:** `<Module>/Extensions/ApplicationExtensions.cs` registers the `DbContext` (Npgsql, connection string `"Default"`) and any module services.

### Validation, logging, error handling

- **Validation:** FluentValidation validators are defined inline next to each request. `Shared/Middleware/FeatureRequestValidatorBehavior.cs` is a Mediator pipeline behavior that runs validation **before** every handler ([ADR-008](docs/ADR/ADR-008-fluentvalidation-mediatr-pipeline.md)). On failure it short-circuits with `ValidationError`.
- **Logging:** Serilog, console sink, configured from the `Logging` section in `appsettings.json`.
- **Error handling — the Result pattern** ([ADR-013](docs/ADR/ADR-013-result-pattern-error-handling.md)): handlers never throw for expected errors. They return an `ErrorCode` (implicitly converted to `Result<T>`) or the response object. `Api/Extensions/ResultExtensions.cs` (`ToHttpResult()`) maps error codes → HTTP status codes.

  **Error codes** (`Shared/ErrorCode.cs`) include: `ValidationError`, `EntityNotFound`, `NoPermission`, `DatabaseError`, `NoChanges`, `Unauthorized`, `FileReadError`, `InvalidRequest`, `UnsupportedFileType`, `ProjectVersionNameAlreadyExists`, `LlmConfigError`. _(Verify the full current list in the source.)_

- **Ownership:** call `entity.HasAccess(userId)` (`Shared/Extensions/AccessExtensions.cs`) before mutations.

### AI integration

`Shared/Builders/ChatClientBuilder.cs` implements a fluent builder (`WithProvider/WithEndpoint/WithModel/Build`) returning a `Result<IChatClient>` (`Microsoft.Extensions.AI`). Today only the `ollama` provider is wired (via `OllamaSharp`), backed by an `IHttpClientFactory` client named `"ollama"`. Provider config is stored in the `Settings` module (`ChatClientConfiguration`) and defaults come from the `AI` config section ([ADR-021](docs/ADR/ADR-021-microsoft-extensions-ai-abstraction.md)).

Every Ollama client is wrapped in `Shared/Llm/OllamaGuardedChatClient.cs`, which runs at most `AI:Ollama:MaxConcurrentRequests` requests at once (others queue), applies `AI:Ollama:TimeoutSeconds` per request (queue time excluded), and turns failures into specific error codes: `LlmUnavailable` (server or tunnel unreachable, HTTP 503), `LlmTimeout` (HTTP 504), `LlmModelNotFound` (model not pulled, HTTP 503). `Shared/Llm/OllamaRequestDefaultsHandler.cs` adds the configured context window (`num_ctx`) and `think` flag to every chat/generate request. The judge judges every item `Judge:Metrics:Runs` times (default 100) with the same prompt at the model's default temperature; it reasons first and then answers `{reasoning, result}` through Ollama's JSON-schema output. The majority answer is the verdict and **consistency** is the share of all runs that gave it (ties go to the earliest successful run; failed runs count as not agreeing). **Confidence** says how firmly the runs that agree with the verdict support it: for up to `ConfidenceRuns` (default 20) random majority runs, the reasoning is cut before its conclusion (first marker such as "therefore", otherwise the last sentence), the model continues it after `Verdict:` with one greedy token (`/api/chat` with a final assistant message, which Ollama continues), and the probabilities of true/false among the top `TopLogprobs` candidates give P(verdict); confidence is their mean, a relative score rather than a calibrated probability. Results also store `confidenceRuns`, `leakageRate` (share above 0.99: the reasoning may still carry its conclusion) and `confidenceStd`. Confidence needs Ollama; other providers leave it empty. Runs are made `MaxConcurrency` at a time (Ollama still applies its own request limit), rate-limited runs (HTTP 429) are retried with exponential backoff, and every item logs its time and token usage.

### Backend commands

```bash
# Build the solution
dotnet build backend/LlmTracing.sln

# Run the API (from backend/)
dotnet run --project Api          # Swagger at https://localhost:7030/swagger

# Run all tests
dotnet test backend/LlmTracing.sln

# Run one module's tests
dotnet test backend/Traces.Tests

# Run a single test by name
dotnet test backend/Projects.Tests --filter "FullyQualifiedName~CreateProjectHandlerTests"

# Format C# (csharpier — restore tools first)
dotnet tool restore
dotnet csharpier .
```

> The backend has no `package.json`/npm scripts; it is driven entirely by the `dotnet` CLI. EF migration commands are documented in §7 (Database).

---

## 5. Frontend

Located in `frontend/webapp/`.

### Folder structure (`src/`)

```
src/
├── main.tsx            # Bootstraps React: BrowserRouter → QueryClientProvider → Radix Theme → App
├── App.tsx             # Route definitions (React Router 7), all pages lazy-loaded via React.lazy
├── queryClient.ts      # Shared TanStack Query client
├── globals.css
├── components/         # App-wide layout (AppLayout, Sidebar + sub-components, ui/)
├── feature/            # One folder per feature; each has components/ and hooks/
│   ├── home/  traces/  projects/  versions/  overview/
│   ├── opencode/       (incl. traceGroup/ with trace + LLM views)
│   ├── axialcode/      assessmentCriteria/  judgeTemplate/  settings/
├── shared/
│   ├── api/            # Per-domain API clients (projects.ts, traces.ts, …) + queryKeys.ts + api.ts (BASE_URL)
│   ├── types/          # TypeScript domain types (project, version, trace, …)
│   ├── components/     # Shared UI (e.g. NotFoundPage)
│   ├── styling/        # colors.ts (Radix theme tokens), shared styles
│   └── util/
├── lib/
└── assets/
```

This is a **feature-first** organisation: page components live under `feature/<name>/`, with co-located `components/` and `hooks/`. Cross-feature concerns live in `shared/`.

### Routing

Defined declaratively in `App.tsx`; all pages are code-split with `React.lazy` + `<Suspense>`, nested inside a shared `<AppLayout>`:

| Path                                                        | Page               |
| ----------------------------------------------------------- | ------------------ |
| `/`                                                         | Home               |
| `/traces`                                                   | Trace list         |
| `/projects/:id`                                             | Project detail     |
| `/projects/:id/versions/:versionId/overview`                | Version overview   |
| `/projects/:id/versions/:versionId/open-code`               | Open coding        |
| `/projects/:id/versions/:versionId/open-code/:traceGroupId` | Trace group detail |
| `/projects/:id/versions/:versionId/axial-code`              | Axial coding       |
| `/projects/:id/versions/:versionId/judge-template`          | Judge templates    |
| `*`                                                         | Not Found          |

### State management & API communication

- **Server state:** TanStack React Query. Cache keys are centralised in `src/shared/api/queryKeys.ts`. Per-domain fetch functions live in `src/shared/api/*.ts`.
- **Base URL:** `src/shared/api/api.ts` exports `BASE_URL = import.meta.env.VITE_API_URL`.
- **UI/local state:** plain React state/hooks (React Compiler enabled, so manual memoization is largely unnecessary).
- **UI library:** Radix UI Themes, configured in `main.tsx` with theme tokens from `shared/styling/colors.ts`.

### Environment configuration

Copy `.env.example` → `.env`. `VITE_API_URL` is the only variable needed to run the SPA (defaults shown in §8). `TEST_DATABASE_URL` is used by Cypress DB seeding.

### Frontend npm scripts

Run from `frontend/webapp/`.

| Command                  | Description                                                          |
| ------------------------ | -------------------------------------------------------------------- |
| `npm run dev`            | Start the Vite dev server (http://localhost:5173) with HMR           |
| `npm run build`          | Type-check (`tsc -b`) then produce a production build (`vite build`) |
| `npm run preview`        | Serve the production build locally                                   |
| `npm run lint`           | Run ESLint over `.ts`/`.tsx`, reporting unused disable directives    |
| `npm run lint:fix`       | ESLint with `--fix` (auto-fix)                                       |
| `npm run test`           | Run Vitest unit tests                                                |
| `npm run test:watch`     | Run Vitest in watch mode                                             |
| `npm run lighthouse`     | Run Lighthouse CI audits against the frontend routes                 |
| `npm run prettier`       | Format the project with Prettier (`--write`)                         |
| `npm run prettier:check` | Check formatting without writing (used in CI)                        |
| `npm run docker:up`      | Start Postgres + MigrationRunner via `backend/Dbcompose.yaml`        |
| `npm run docker:down`    | Stop those containers                                                |
| `npm run docker:reset`   | Full reset: `down -v` then `up` (used before Cypress runs)           |

### Build process

`npm run build` runs the TypeScript project-reference build then Vite. The Docker image (`frontend/webapp/Dockerfile`) is multi-stage: build the SPA, then serve the static `dist/` with nginx (`nginx.conf`) on port 8080. `VITE_API_URL` must be passed as a **build arg** because Vite inlines env vars at build time (see `docker-compose.yaml`).

---

## 6. Services Summary

The full stack (`docker-compose.yaml`, project name `TraceEvalCompose`) is four services:

| Service    | Build context                          | Host port     | Purpose                                                       |
| ---------- | -------------------------------------- | ------------- | ------------------------------------------------------------- |
| `frontend` | `frontend/webapp`                      | `3000` → 8080 | nginx serving the built SPA                                   |
| `backend`  | `backend`                              | `8080` → 8080 | ASP.NET Core API                                              |
| `db`       | `postgres:18` image                    | `5432`        | PostgreSQL database                                           |
| `migrator` | `backend` (MigrationRunner/Dockerfile) | —             | Applies all EF migrations, then exits (`restart: on-failure`) |

The `migrator` (`MigrationRunner`) injects every module's `DbContext` and calls `Database.MigrateAsync()` for each, with retry (5 attempts, 3s backoff) to wait for Postgres ([ADR-026](docs/ADR/ADR-026-migration-runner-modular-migrations.md)).

---

## 7. Database

- **Technology:** PostgreSQL 18 (Docker).
- **ORM / schema location:** EF Core 10. Schema is code-first; entities live in `backend/<Module>/Data/Models/`, each module's `DbContext` in `backend/<Module>/Data/`.
- **Migrations location:** `backend/<Module>/Migrations/` — **each module owns its migrations** ([ADR-026](docs/ADR/ADR-026-migration-runner-modular-migrations.md)).
- **Connection configuration:** connection string `"Default"`. Locally set it in `backend/Api/appsettings.json` (defaults to `Host=localhost;Port=5432;Database=mydb;Username=user;Password=password`). In Docker it's supplied via the `ConnectionStrings__Default` env var.
- **Applying migrations at runtime:** the `MigrationRunner` service runs them automatically on `docker compose up`.

### Creating, running, and rolling back migrations

Replace `<Module>` with the project whose schema changed (e.g. `Traces`, `Projects`, `ProjectVersions`, `AxialCodes`, `AssessmentCriteria`, `JudgeTemplates`, `Settings`). All commands use `Api` as the startup project.

```bash
# Create a migration
dotnet ef migrations add <MigrationName> --project backend/<Module> --startup-project backend/Api

# Apply migrations to the local DB
dotnet ef database update --project backend/<Module> --startup-project backend/Api

# Roll back to a specific earlier migration (apply down-scripts)
dotnet ef database update <PreviousMigrationName> --project backend/<Module> --startup-project backend/Api

# Remove the last (unapplied) migration
dotnet ef migrations remove --project backend/<Module> --startup-project backend/Api
```

> Run migration commands **per module** — there is no single "migrate everything" CLI command outside the MigrationRunner.

> ⚠️ **Known issue — stale `migrator` image.** When you change the MigrationRunner or add/modify a migration, Docker Compose will keep using the **previously built `migrator` image**, so your new migrations won't be applied. You must manually rebuild it: stop the stack, delete the old image, and restart.
>
> ```bash
> docker compose stop migrator
> docker compose rm -f migrator          # remove the stopped container
> docker image rm traceevalcompose-migrator   # delete the cached image (name may vary)
> docker compose up --build migrator     # rebuild and re-run
> ```
>
> If you're unsure of the image name, list it with `docker image ls | grep migrator`. A full `docker compose up --build` from a clean state also works, but targeted removal is faster.

### Seeding

There is **no application-level seed script**. Seeding exists only for **Cypress E2E tests**: `frontend/webapp/cypress/db/` (`seedDb.ts`, `resetDb.ts`, `db.ts`) connects directly to Postgres via the `pg` driver using `TEST_DATABASE_URL`, with seed payloads in `cypress/testData/`. If you need dev seed data, that requires developer input — it is not yet built.

---

## 8. Environment Variables

### Frontend (`frontend/webapp/.env`)

| Variable            | Required         | Description                                                                                                                                   |
| ------------------- | ---------------- | --------------------------------------------------------------------------------------------------------------------------------------------- |
| `VITE_API_URL`      | Yes              | Base URL of the backend API. Dev default: `https://localhost:7030`. In the Docker build it's passed as a build arg (`http://localhost:8080`). |
| `TEST_DATABASE_URL` | Only for Cypress | Postgres connection string used by Cypress DB seeding. Default: `postgresql://user:password@localhost:5432/mydb`.                             |

### Backend (`appsettings.json` keys / `__` env-var overrides)

| Variable                     | Required     | Description                                                                                    |
| ---------------------------- | ------------ | ---------------------------------------------------------------------------------------------- |
| `ConnectionStrings__Default` | Yes          | PostgreSQL connection string.                                                                  |
| `Cors__AllowedOrigins`       | Yes          | Comma-separated allowed origins. Dev default: `http://localhost:5173,http://localhost:5248`.   |
| `AI__Provider`               | Yes          | LLM provider. Currently only `Ollama` is implemented.                                          |
| `AI__Ollama__Endpoint`       | Yes (Ollama) | Ollama base URL, e.g. `http://localhost:11434/` (Docker: `http://host.docker.internal:11434`). |
| `AI__Ollama__Model`          | Yes (Ollama) | Default model, e.g. `qwen3.5:35b-a3b`. Changeable at runtime in app settings.                       |
| `AI__Ollama__TimeoutSeconds` | No           | Time one LLM request may take once sent (default `600`). Replaces `TimeoutMinutes`.            |
| `AI__Ollama__MaxConcurrentRequests` | No    | LLM requests run on the server at once; the rest queue (default `1`).                          |
| `AI__Ollama__ContextLength`  | No           | Context window (`num_ctx`) sent with each request (`16384` in appsettings; unset = server default). |
| `AI__Ollama__Think`          | No           | `false` disables reasoning-model thinking (appsettings default); unset = model default.        |
| `Judge__Metrics__Runs`       | No           | Times every item is judged; gives the verdict and consistency (default `100`). Each run is one LLM call. |
| `Judge__Metrics__ConfidenceRuns` | No       | Majority runs that get a 1-token prefill call to measure the confidence (default `20`).        |
| `Judge__Metrics__ConclusionMarkers__0`, `__1`, ... | No | Words that start a conclusion; the confidence cuts the reasoning before the first one (default: therefore, thus, hence, so the, in conclusion, this constitutes, this means, the verdict, the answer is, overall). |
| `Judge__Metrics__MaxConcurrency` | No       | Runs of one item in flight at once (default `4`).                                              |
| `Judge__Metrics__TopLogprobs` | No          | Next-token candidates read by the confidence prefill call, 1-20 (default `20`).                |
| `Judge__Metrics__Temperature` | No          | Sampling temperature for the runs; unset = the model's default.                               |
| `Judge__Metrics__MaxRateLimitRetries` | No  | Retries with exponential backoff when the provider answers 429 (default `5`).                   |
| `Logging__LogLevel__*`       | No           | Standard .NET log-level configuration.                                                         |

With Docker Compose, put `OLLAMA_BASE_URL`, `OLLAMA_MODEL`, `OLLAMA_TIMEOUT_SECONDS`, `OLLAMA_MAX_CONCURRENT_REQUESTS` and `OLLAMA_CONTEXT_LENGTH` in a root `.env` (see [`.env.example`](.env.example)); compose maps them to the `AI__Ollama__*` settings above.

---

## 9. Running the Project

### Prerequisites

- **.NET SDK 10** (pinned in `backend/global.json`)
- **Node.js 22** (CI uses Node 22) + npm
- **Docker** + Docker Compose
- Access to the **self-hosted Ollama server** (the compose stack does **not** run Ollama)

### AI model setup (self-hosted Ollama on Fontys EduCloud)

The LLM runs on an Ubuntu VM on Fontys EduCloud (8 vCPU, 32 GB RAM, CPU inference) with the `qwen3.5:35b-a3b` model (mixture-of-experts: 35B parameters, about 3B active per token, so it runs at roughly the speed of a small model; it needs about 24 GB of free RAM, so machines with less memory can set a smaller model such as `qwen3.5:9b`, which is faster but failed axial coding in our tests). Ollama listens only on the VM's loopback interface and is reached through an SSH tunnel, so it is never exposed to the internet and needs no API key.

1. On the VM (once): `ollama pull qwen3.5:35b-a3b`, and keep `OLLAMA_HOST` at its default `127.0.0.1:11434`.
2. On your machine, open the tunnel and leave it running (your own SSH key, never committed):

   ```bash
   ssh -N -L 127.0.0.1:11434:127.0.0.1:11434 <user>@<educloud-server>
   ```

   If a local Ollama is already running on port 11434, quit it first, or tunnel to another local port (e.g. `-L 127.0.0.1:11435:127.0.0.1:11434`) and point `OLLAMA_BASE_URL` / `AI__Ollama__Endpoint` at that port.
3. Check the tunnel: `curl http://localhost:11434/api/tags` should list `qwen3.5:35b-a3b`.

CPU inference is slow (expect tens of seconds to minutes per request), so requests run one at a time with a 600 s timeout per request.

### Option A — Full stack via Docker Compose

```bash
cp .env.example .env                # once; adjust if needed
docker compose up --build           # from repo root, with the SSH tunnel open
```

The backend container reaches the tunnel through `http://host.docker.internal:11434`. Docker Desktop forwards that to the host's `localhost`. On Linux Docker, `extra_hosts` maps it to the host, but the tunnel must then listen on the Docker bridge (e.g. `-L 172.17.0.1:11434:127.0.0.1:11434`) because the container cannot reach the host's `127.0.0.1`. Check from a container: `docker run --rm --add-host=host.docker.internal:host-gateway curlimages/curl -s http://host.docker.internal:11434/api/tags`.

- Frontend → http://localhost:3000
- Backend API → http://localhost:8080
- Postgres → localhost:5432
- `migrator` runs migrations automatically, then exits.

### Option B — Local development (hot reload)

```bash
# 1. Start Postgres + run migrations (from frontend/webapp/)
npm run docker:up

# 2. Backend (from backend/)
dotnet run --project Api            # https://localhost:7030  (Swagger at /swagger)

# 3. Frontend (from frontend/webapp/)
cp .env.example .env                # ensure VITE_API_URL points at the backend
npm install
npm run dev                         # http://localhost:5173
```

### Production build

- Backend image: `docker build -f backend/dockerfile backend/`
- Frontend image: `docker build -f frontend/webapp/Dockerfile --build-arg VITE_API_URL=<url> frontend/webapp/`
- Or simply `docker compose up --build` to build all images.

---

## 10. Development Workflow

### Add a new API endpoint / feature (backend)

1. In the relevant module, create a `Features/<FeatureName>/` folder with:
   - `<FeatureName>Request.cs` (or `…Query.cs`) — a record **plus** an inline FluentValidation validator.
   - `<FeatureName>Handler.cs` — `IRequestHandler<TRequest, Result<TResponse>>`; use the module `DbContext`, return an `ErrorCode` or the response.
   - `<FeatureName>Response.cs`.
2. If another module needs to call it, add the request/response to that module's `*.Contracts` project.
3. Map it in `Api/Endpoints/<Module>/<Module>Endpoints.cs`: build the request, `mediator.Send(...)`, return `.ToHttpResult()`, tag with `.WithTags(...)`.
4. Add a handler unit test in `<Module>.Tests` (xUnit + NSubstitute + Shouldly).

### Add a new database model

1. Add the entity to `<Module>/Data/Models/` (implement `IUserOwned` if user-owned).
2. Register it on the module's `DbContext`.
3. Create + apply a migration (see §7).

### Add a frontend page

1. Create `src/feature/<name>/<Name>Page.tsx` (+ `components/`, `hooks/`).
2. Add a lazy route in `src/App.tsx`.
3. Add API functions in `src/shared/api/<name>.ts` and a cache key in `queryKeys.ts`; fetch via React Query.

### Coding conventions, linting, formatting

- **Backend:** csharpier (config in `backend/.csharpierrc.json`); `dotnet csharpier .` ([ADR-028](docs/ADR/ADR-028-code-formatting-prettier-csharpier.md)). CI fails on formatting drift.
- **Frontend:** ESLint (`eslint.config.js`) + Prettier (`.prettierrc`). Run `npm run lint:fix` and `npm run prettier`. CI runs `prettier:check`, `lint`, `build`, and `test`.
- **Static analysis:** SonarQube on both backend and frontend ([ADR-018](docs/ADR/ADR-018-static-code-analysis-sonarqube-eslint.md)); config in `sonar-project.properties`.

### Pull request requirements

Per the PR template, every PR must include unit tests for changed business logic, Cypress E2E tests matching acceptance criteria, local verification of all relevant scenarios, and a **complete** backend + frontend implementation (no partial PRs).

---

## 11. Testing ([ADR-020](docs/ADR/ADR-020-testing-strategy.md))

| Layer                | Stack                            | How to run                                                       |
| -------------------- | -------------------------------- | ---------------------------------------------------------------- |
| Backend unit         | xUnit + NSubstitute + Shouldly   | `dotnet test backend/LlmTracing.sln`                             |
| Frontend unit        | Vitest + Testing Library (jsdom) | `npm run test`                                                   |
| E2E                  | Cypress                          | `npx cypress open` / `npx cypress run` (from `frontend/webapp/`) |
| Frontend performance | Lighthouse CI                    | `npm run lighthouse` (from `frontend/webapp/`)                   |
| Backend performance  | k6                               | `k6 run backend/k6/api.js` (from the repository root)            |

### CI testing flow

```mermaid
flowchart TD
    Trigger["Push to any branch<br/>PR targeting main or develop<br/>Manual workflow run"]

    subgraph FastChecks["Parallel checks"]
        BackendTests["Backend: .NET restore, build, and tests"]
        FrontendQuality["Frontend: lint and TypeScript checks"]
        FrontendUnit["Frontend: Vitest unit and component tests"]
        FrontendIntegration["Frontend: Vitest retrieval integration test"]
    end

    FrontendBuild["Build frontend for production"]
    ChecksPassed["Backend tests and frontend checks/build pass"]
    DockerGate{"Docker build runs for this event?<br/>PR, manual run, or push to main/develop"}
    DockerBuild["Build backend, frontend, and migrator images"]
    E2EStack["Start Docker Compose test stack<br/>PostgreSQL + MigrationRunner + API + frontend<br/>Ollama for LLM-backed tests"]
    Cypress["Cypress browser tests<br/>selected LLM and trace-group flows"]
    Visual["PR targeting main/develop:<br/>visual regression checks"]
    FullBrowser["Manual run with run_full_browser_suite=true:<br/>full Cypress suite"]
    FeatureEnd["Feature-branch push:<br/>workflow ends after fast checks"]
    Deploy["Push to main only:<br/>deploy images after smoke tests"]
    Lighthouse["Lighthouse frontend performance audit"]
    K6Stack["Start disposable backend test stack<br/>PostgreSQL + MigrationRunner + API + Ollama"]
    K6["k6 API journey and read-only load test"]

    Trigger --> BackendTests
    Trigger --> FrontendQuality
    Trigger --> FrontendUnit
    Trigger --> FrontendIntegration
    FrontendQuality --> FrontendBuild
    FrontendUnit --> FrontendBuild
    FrontendIntegration --> FrontendBuild
    BackendTests --> ChecksPassed
    FrontendBuild --> ChecksPassed
    ChecksPassed --> DockerGate
    DockerGate -->|"Yes"| DockerBuild
    DockerGate -->|"No"| FeatureEnd
    DockerBuild -->|"PR, manual run, or push to main/develop"| E2EStack
    E2EStack --> Cypress
    Cypress -->|"PR (when visual spec exists)"| Visual
    Cypress -->|"Manual run + pre-release option"| FullBrowser
    Cypress -->|"Push to main only"| Deploy
    FrontendBuild -. "Push to develop, or manual run + pre-release option" .-> Lighthouse
    DockerBuild -. "Push to develop, or manual run + pre-release option" .-> K6Stack
    K6Stack --> K6
```

Every push runs the fast backend/frontend checks; pull requests run only when targeting `main` or `develop`. A push to a feature branch ends after those checks. Passing checks lead to Docker image builds and full-stack Cypress tests on pull requests, pushes to `main`/`develop`, and manual runs. Pull requests also run visual regression checks when the spec exists. A manual run executes the full Cypress suite and performance audits only when `run_full_browser_suite` is enabled. Lighthouse and k6 also run on pushes to `develop`; image deployment happens only after successful smoke tests on a push to `main`.

**Cypress** resets and seeds the database before each run via Docker. `cypress.config.ts` runs `npm run docker:reset` on `before:run`, then registers `task` hooks (`resetDb`, `seedProjects`, `seedTraces`, …) that talk to Postgres directly. Requirements:

- Frontend running at `http://localhost:5173`, API at `https://localhost:7030`, Docker available.
- Test data lives in `cypress/testData/`; specs in `cypress/e2e/`.

The Lighthouse audit covers the app routes listed in `frontend/webapp/lighthouserc.json`. It collects three runs per route, saves detailed Lighthouse result files under `frontend/webapp/.lighthouseci`, and applies warning budgets to Core Web Vitals and related timing metrics. Category score thresholds remain CI-failing checks. GitHub Actions uploads the reports as the `lighthouse-reports` artifact on Lighthouse runs. Running it locally requires Chrome or Chromium.

The backend k6 job covers all 53 API operations, grouped by feature in its report. It runs one CRUD journey against a project/version it creates and deletes, including trace import, coding, judge-template, judge, statistics, settings, and LLM-backed operations. Independent statistics/settings checks and resource cleanup still run if a dependent request fails; operations that require a missing resource are reported as skipped. A separate one-minute load scenario sends read-only requests to `GET /v1/projects` with 10 virtual users by default. The projects-list load p95 target is 500 ms; all API checks must pass and fewer than 1% of requests may fail. Per-operation fastest, average, p95, and slowest response times are included in the HTML report and workflow summary.

Run k6 against a disposable database because the feature journey creates and deletes records. Start the API before running k6: the default `K6_BASE_URL` is `http://localhost:8080` for Docker Compose; when running the API with the local .NET launch profile, set it to `http://localhost:5248` in PowerShell:

```powershell
$env:K6_BASE_URL = "http://localhost:5248"
k6 run --summary-export backend/k6/summary.json backend/k6/api.js
```

The script checks `GET /v1/projects` before starting either scenario and exits with an actionable error if the API is unreachable. Any non-2xx API response is also printed with its status and a truncated response body to help diagnose failed prerequisites. LLM-backed operations require a reachable configured model; adjust `K6_LLM_PROVIDER`, `K6_LLM_ENDPOINT`, and `K6_LLM_MODEL` for the backend's model service. The settings-update operation is opt-in locally via `K6_TEST_SETTINGS_WRITE=true` because it changes the configured model for the hardcoded test user; CI enables it only against its disposable stack. `K6_LOAD_VUS`/`K6_LOAD_DURATION` control the read-only load, and `K6_COVERAGE_VUS` controls concurrent feature journeys. CI runs this as a separate `Backend k6 load test` job on pushes to `develop` and manual pre-release runs, uses a disposable Ollama service for model-backed requests, adds the Markdown report to the job summary, and uploads the HTML and raw JSON summaries as the `backend-k6-report` artifact.

**Coverage / integration tests:** there is no dedicated coverage threshold or separate integration-test suite configured in the repo. Add this if required — it needs developer input.

---

## 12. Deployment ([ADR-019](docs/ADR/ADR-019-cicd-pipeline-strategy.md))

CI/CD runs on GitHub Actions (`.github/workflows/`):

| Workflow                                                          | Trigger                     | Purpose                                                            |
| ----------------------------------------------------------------- | --------------------------- | ------------------------------------------------------------------ |
| `ci-backend.yml`                                                  | push/PR to `main`/`dev`     | Restore, build, csharpier check, `dotnet test`                     |
| `ci-frontend.yml`                                                 | push/PR to `main`/`dev`     | Install, prettier check, lint, build, Vitest                       |
| `reusable.cypress-e2e.yml`                                        | called by others            | Full Dockerised E2E run                                            |
| `nightly.yml`                                                     | cron (Tue–Fri 01:00 UTC)    | Nightly E2E suite                                                  |
| `release.yml`                                                     | after CI succeeds on `main` | E2E gate, then **build & push images to Docker Hub**               |
| `reusable.sonarqube-dotnet.yml` / `reusable.sonarqube-nextjs.yml` | called by CI                | SonarQube analysis (needs `SONAR_TOKEN`, `SONAR_HOST_URL` secrets) |

**Production configuration:** containers are built from `backend/dockerfile`, `frontend/webapp/Dockerfile` (nginx), and `MigrationRunner/Dockerfile`, orchestrated by `docker-compose.yaml`. The design targets **local-first / self-hosted** deployment ([ADR-022](docs/ADR/ADR-022-local-first-deployment.md)); there is no managed cloud deployment pipeline beyond the Docker Hub image push.

---

## 13. Troubleshooting

| Symptom                                               | Likely cause / fix                                                                                                                                                      |
| ----------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Frontend can't reach the API / CORS errors            | Check `VITE_API_URL` in `.env` matches the running API, and that the API's `Cors__AllowedOrigins` includes the frontend origin.                                         |
| `VITE_API_URL` changes not taking effect in Docker    | Vite inlines env at **build** time — rebuild the frontend image (it's a build arg, not a runtime env var).                                                              |
| AI requests fail with `LlmUnavailable` (HTTP 503)     | The SSH tunnel is closed or the VM's Ollama is down. Reopen the tunnel and check `curl http://localhost:11434/api/tags`. From Docker the endpoint must be `http://host.docker.internal:11434`. |
| AI requests fail with `LlmModelNotFound` (HTTP 503)   | The model in the LLM settings is not pulled on the server: run `ollama pull qwen3.5:35b-a3b` on the VM, or fix the model name in the settings. |
| AI requests fail with `LlmTimeout` (HTTP 504)         | CPU inference took longer than `AI__Ollama__TimeoutSeconds`. Raise it, use shorter traces, or a smaller `ContextLength`. |
| AI requests fail with `LlmConfigError`                | Provider, endpoint or model missing in the LLM settings. Use "Reset to default" in the LLM configuration (then save) to load the configured defaults. |
| AI generation is slow / requests wait                 | Expected on CPU: requests run one at a time (`MaxConcurrentRequests`), so a judge run or axial coding blocks other LLM work until it finishes. |
| DB connection refused on startup                      | Postgres not up yet. The MigrationRunner retries 5×; for local dev wait for `npm run docker:up` to finish or check the `db` container.                                  |
| Migrations didn't apply / schema out of date          | Inspect the `migrator` container logs; re-run `npm run docker:reset`, or apply manually per module (§7).                                                                |
| **New/changed migration not applied after a rebuild** | **Known issue:** Docker reuses the old cached `migrator` image. Stop the container, delete the image, and restart — see the boxed note in §7.                           |
| `dotnet` build fails with an SDK version error        | Install .NET SDK 10 — it's pinned by `backend/global.json`.                                                                                                             |
| Large trace upload rejected                           | The API caps requests at 500 MB (set in `Program.cs`); split larger files.                                                                                              |
| Cypress fails to start / stale data                   | It runs `docker:reset` before each run — ensure Docker is running and ports 5432/5173/7030 are free.                                                                    |
| csharpier / prettier CI failures                      | Run `dotnet csharpier .` (backend) and `npm run prettier` (frontend) before pushing.                                                                                    |

---

## 14. Further Reading

The [`docs/ADR/`](docs/ADR) directory documents the rationale behind every major decision (architecture, CQRS, per-module DbContexts, the Contracts pattern, the Result pattern, AI abstraction, testing and CI strategy, etc.). Start with `ADR-001` and `ADR-002` for the big picture.

---

### Items requiring developer input

- **Authentication** is not implemented (hardcoded `UserId`); the real claims-based flow is TODO.
- **Application-level DB seeding** does not exist (only Cypress test seeding).
- **Code-coverage thresholds / dedicated integration tests** are not configured.
- The standalone **`Opencode`** project is not registered in `Program.cs` — confirm whether it is active or legacy before building on it.
- Several **ADRs reference "Next.js"** while the implementation is React + Vite — verify intent when relevant.
