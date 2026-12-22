# AI Data Analyst

Upload a CSV or Excel file and get a complete analysis of it: inferred schema, descriptive statistics, data-quality problems with suggested fixes, outliers, correlations, recommended charts, a narrative written by a language model, a chat that answers questions about the data, natural-language SQL, and a PDF report.

The design rule the whole project is built around: **the language model never produces a number.** Every figure is computed from the data by the application. The model interprets questions and writes prose about results it was handed — and every answer ships with the SQL that ran and the rows it returned, so any number can be checked.

![CI](https://github.com/MariamNazarovi/ai-data-analyst/actions/workflows/ci.yml/badge.svg)

---

## Contents

- [Features](#features)
- [Architecture](#architecture)
- [AI architecture](#ai-architecture)
- [Technology stack](#technology-stack)
- [Getting started](#getting-started)
- [Configuration](#configuration)
- [API](#api)
- [Security](#security)
- [Testing](#testing)
- [Design decisions and trade-offs](#design-decisions-and-trade-offs)
- [Future improvements](#future-improvements)
- [Why this project demonstrates production-level .NET and AI engineering](#why-this-project-demonstrates-production-level-net-and-ai-engineering)

---

## Features

**Ingestion**
- Drag-and-drop upload of `.csv` and `.xlsx` with a real progress bar
- Validation by extension, size, *and content* — the leading bytes must match the format, so a renamed executable is refused
- CSV delimiter detection (comma, semicolon, tab, pipe), UTF-8 BOM handling, ragged rows
- Excel date cells normalised to ISO-8601 instead of serial numbers or locale strings
- Asynchronous processing on a background worker; the upload returns `202 Accepted` and the UI polls status
- The original file is stored once and never modified

**Profiling**
- Type inference by majority vote over a strided sample (a numeric column with a few typos stays numeric, and the typos are reported)
- Analytical role separate from physical type — an integer `customer_id` is an identifier, an integer `quantity` is a measure
- Missing-value markers recognised (`NA`, `N/A`, `NULL`, `-`, `unknown`, …), not counted as text
- Numeric: count, min, max, mean, median, sample standard deviation, variance, quartiles, IQR, sum, skewness, histogram
- Categorical: distinct count, mode, top values, normalised entropy
- Temporal: range, distinct days, auto-selected granularity, timeline
- Duplicate-row detection

**Data quality** — each issue with severity, affected share, examples and a suggested fix
- Missing values (with imputation advice that depends on skew — median for skewed columns)
- Duplicate rows, empty and constant columns
- Unparseable numbers, invalid dates, invalid booleans
- Numeric data stored as text
- Category values that differ only by case or spacing (`North` / `north` / `NORTH `)
- Suspicious outliers

**Analysis**
- Outliers by both IQR fences and z-score, reported side by side because they disagree in informative ways
- Pearson correlation matrix over pairwise-complete rows, with sample sizes and the causation caveat attached to every response
- Recommended charts chosen from column roles: histogram, frequency bar/pie, measure-by-category bar, measure-over-time line, scatter of the strongest pair, box plots, correlation heatmap — delivered as data, never as code

**AI**
- Executive summary, key insights, data-quality findings, trends and recommendations
- Grounded chat: question → structured plan → validated → parameterised SQL → executed → explained
- Natural-language SQL with a safety validator and execution in an isolated read-only sandbox
- Fully functional **without an API key**, using deterministic fallbacks that are labelled as such in the UI

**Reporting**
- Multi-section PDF report (QuestPDF): overview, summary, quality, statistics, charts, correlations, outliers, insights, recommendations

---

<!-- Restore after adding the images listed in docs/screenshots/README.md
## Screenshots

> Replace these placeholders with real captures after the first run.

| Dashboard | Dataset overview |
|---|---|
| ![Dashboard](docs/screenshots/dashboard.png) | ![Dataset](docs/screenshots/dataset.png) |

| Analysis | Chat with evidence |
|---|---|
| ![Analysis](docs/screenshots/analysis.png) | ![Chat](docs/screenshots/chat.png) |
-->

---

## Architecture

Clean Architecture: dependencies point inward, and the domain and application layers know nothing about ASP.NET, EF Core, SQLite, OpenAI or QuestPDF.

```mermaid
flowchart LR
    subgraph Client
        UI[React SPA<br/>Vite · TypeScript · Recharts]
    end

    subgraph API[AIDataAnalyst.API]
        C[Thin controllers]
        MW[Exception handler · validation filter<br/>rate limiting · Serilog]
    end

    subgraph APP[AIDataAnalyst.Application]
        UC[Use-case services]
        STATS[Profiler · statistics · outliers<br/>correlation · quality · charts]
        AI[Planner · plan compiler · SQL validator<br/>prompt templates · response parser]
    end

    subgraph DOM[AIDataAnalyst.Domain]
        E[Entities · enums · exceptions]
    end

    subgraph INFRA[AIDataAnalyst.Infrastructure]
        EF[EF Core repositories]
        FILES[CSV / Excel readers · file storage]
        SB[Per-dataset SQLite sandbox]
        LLM[OpenAI-compatible client]
        PDF[QuestPDF generator]
        BG[Background queue + worker]
    end

    PG[(PostgreSQL<br/>metadata · profiles · chats)]
    DISK[(Volume<br/>uploads · sandboxes · reports)]
    MODEL[[LLM provider]]

    UI -->|/api| C
    C --> UC
    UC --> STATS
    UC --> AI
    UC --> E
    INFRA -.implements.-> APP
    EF --> PG
    FILES --> DISK
    SB --> DISK
    LLM --> MODEL
```

### Projects

| Project | Responsibility |
|---|---|
| `AIDataAnalyst.Domain` | Entities (`Dataset`, `DatasetColumn`, `Analysis`, `ChatConversation`, `ChatMessage`, `AnalysisReport`), enums, and the exception hierarchy that maps to HTTP status codes |
| `AIDataAnalyst.Application` | Use cases, DTOs, validators, the statistics engine, chart selection, SQL safety, the AI pipeline and prompts. Pure C# — no infrastructure dependencies |
| `AIDataAnalyst.Infrastructure` | EF Core + Npgsql, repositories, file storage, CSV (CsvHelper) and Excel (ClosedXML) readers, the SQLite sandbox, the LLM client, QuestPDF, the background worker |
| `AIDataAnalyst.API` | Controllers, middleware, Swagger, Serilog, rate limiting, CORS, health checks, composition root |
| `AIDataAnalyst.UnitTests` | 396 tests over the statistics, parsing, validation and AI orchestration |
| `AIDataAnalyst.IntegrationTests` | 69 tests hosting the real API in-process |

### Request flow for an upload

1. The controller maps `IFormFile` to a framework-free request and calls `IDatasetService.UploadAsync`.
2. The upload validator checks extension, size and file signature; the name is sanitised.
3. The file is hashed, written to `storage/datasets/{id}/`, and a `Dataset` row is saved as `Pending`.
4. A work item is queued on a bounded channel; the request returns `202 Accepted`.
5. The background worker parses the file **once**, profiles every column, materialises the SQLite sandbox from the same parse, and stores the column metadata and the profile (`jsonb`).

### Data model

```mermaid
erDiagram
    datasets ||--o{ dataset_columns : has
    datasets ||--o{ analyses : has
    datasets ||--o{ chat_conversations : has
    datasets ||--o{ analysis_reports : has
    chat_conversations ||--o{ chat_messages : has

    datasets {
        uuid id PK
        string file_name
        string stored_file_name
        string file_type
        bigint file_size_bytes
        string content_hash
        int row_count
        int column_count
        string processing_status
        string error_message
        jsonb profile_json
        timestamptz uploaded_at
    }
    dataset_columns {
        uuid id PK
        uuid dataset_id FK
        string name
        string sql_name
        int ordinal_position
        string data_type
        string role
        jsonb statistics_json
    }
    analyses {
        uuid id PK
        uuid dataset_id FK
        string kind
        string generated_by
        string model
        jsonb payload_json
    }
    chat_messages {
        uuid id PK
        uuid conversation_id FK
        string role
        text content
        jsonb plan_json
        string executed_sql
        jsonb result_json
    }
```

Indexes cover every read path: datasets by upload date, status and content hash; columns by `(dataset_id, ordinal)`; analyses by `(dataset_id, kind, created_at desc)`; messages by `(conversation_id, created_at)`. Enums are stored as text so the database is readable without a lookup table.

---

## AI architecture

### The grounding rule

A language model asked "what is the average revenue?" over a summary of a dataset will produce a plausible number. Sometimes it is right. The chat is built so the model is never asked that question at all.

```mermaid
sequenceDiagram
    participant U as User
    participant P as Planner (LLM)
    participant V as Plan compiler
    participant S as SQLite sandbox
    participant W as Composer (LLM)

    U->>P: "Which region sells the most?"
    P-->>V: {"intent":"top_n","aggregation":"sum","targetColumn":"Revenue","groupByColumn":"Region"}
    V->>V: validate against the real schema
    V->>S: SELECT "region", SUM("revenue") ... (parameterised)
    S-->>W: actual rows
    W-->>U: prose around those rows + the SQL + the rows
```

1. **Plan.** The model turns the question into a small JSON `AnalysisPlan` — intent, aggregation, column names, filters. It is asked to classify, not compute.
2. **Validate.** The plan is checked against the dataset's real schema. A plan naming a column that does not exist, or averaging a text column, stops here with an explanation. This is where a hallucination is caught.
3. **Compile.** The plan becomes SQL. Column names resolve to identifiers this application generated; every value becomes a bound parameter. No model output is concatenated into the statement.
4. **Execute** against the read-only per-dataset sandbox.
5. **Explain.** The model writes a sentence or two around the rows it is handed, under an instruction to copy figures verbatim and compute nothing.

Questions about quality, correlations, outliers and schema never reach a model — they are answered directly from the stored profile.

### What the model sees

Never the dataset. `DatasetSummaryBuilder` produces a bounded summary — schema, computed statistics, top values, notable correlations, outliers and a handful of truncated sample rows — capped by configuration and by a hard character budget. A million-row file produces the same size of prompt as a hundred-row one: cost stays predictable, the context window is never exceeded, and a third-party API sees the shape of the data, not the data.

### Structured output

Every model response that feeds code is JSON, parsed into typed contracts by `StructuredResponseParser`, which unwraps code fences, skips prose, tracks string literals while finding the object boundary, and returns a `Result<T>` rather than throwing. Enum-like fields are normalised onto closed sets before they reach the UI.

### Degradation, never failure

| Situation | Behaviour |
|---|---|
| No API key | Deterministic generator writes the analysis; keyword planner handles chat; UI says so |
| Provider returns unparseable JSON | Analysis retries with three smaller focused prompts, then falls back |
| Provider down, 429, timeout | Transient errors retried with backoff; then the deterministic path answers |
| Model plans with an invented column | Validation refuses the plan and explains which columns exist |
| Model generates `DELETE` | Safety validator refuses it; the rule is shown |

Every analysis and every chat answer records whether a model or the deterministic generator produced it.

### Prompt templates

Prompts live in `Application/Ai/Prompts`, one class per prompt, each implementing `IPromptTemplate<TInput>`: `DatasetAnalysisPrompt`, `DataQualityPrompt`, `InsightGenerationPrompt`, `RecommendationPrompt`, `NaturalLanguageQueryPrompt`, `AnswerCompositionPrompt`, `SqlGenerationPrompt`, `SqlExplanationPrompt`. Shared rules — the grounding instruction, the causation caveat, the JSON contract — are defined once in `PromptGuidelines`.

### Provider abstraction

`IChatCompletionClient` is the only seam to a model. `OpenAiChatCompletionClient` speaks the OpenAI-compatible wire format directly (no vendor SDK), so Azure OpenAI, OpenRouter, Together, Groq or a local Ollama server is a change of `Ai__BaseUrl`. When no key is configured, `UnconfiguredChatCompletionClient` is registered instead — a null object, so no consumer has a separate "AI disabled" branch.

---

## Technology stack

| Area | Choice |
|---|---|
| Runtime | .NET 9, ASP.NET Core Web API, C# 13 |
| Persistence | PostgreSQL 16, EF Core 9, Npgsql, migrations, `jsonb` |
| Analytical sandbox | SQLite via Microsoft.Data.Sqlite |
| File parsing | CsvHelper, ClosedXML |
| Reports | QuestPDF |
| Validation | FluentValidation |
| Logging | Serilog (console + rolling file, request logging) |
| API docs | Swashbuckle / OpenAPI with XML comments |
| Frontend | React 18, TypeScript (strict), Vite, React Router, TanStack Query, Recharts |
| Tests | xUnit, Shouldly, NSubstitute, `WebApplicationFactory` |
| Delivery | Docker multi-stage builds, Docker Compose, nginx, GitHub Actions |

---

## Getting started

### Option 1 — Docker Compose (recommended)

Requires Docker Desktop.

```bash
git clone https://github.com/MariamNazarovi/ai-data-analyst.git
cd ai-data-analyst
cp .env.example .env        # optional — set OPENAI_API_KEY to enable the model
docker compose up --build
```

| Service | URL |
|---|---|
| Frontend | http://localhost:8080 |
| API + Swagger | http://localhost:5000/swagger |
| PostgreSQL | localhost:5432 |

Migrations run on API startup. Then upload `samples/sample-sales.csv` from the dashboard.

### Option 2 — run locally

Requires the .NET 9 SDK, Node.js 20+, and a PostgreSQL instance.

**Database** — any PostgreSQL 14+ works. The quickest is the Compose service on its own:

```bash
docker compose up -d postgres
```

**API**

```bash
cd src/AIDataAnalyst.API
dotnet user-secrets set "Ai:ApiKey" "sk-..."        # optional
dotnet run                                             # http://localhost:5000/swagger
```

Migrations apply automatically on startup (`Database:MigrateOnStartup`). To apply them manually:

```bash
dotnet tool install --global dotnet-ef
dotnet ef database update --project src/AIDataAnalyst.Infrastructure --startup-project src/AIDataAnalyst.API
```

**Frontend**

```bash
cd frontend/ai-data-analyst
npm install
npm run dev                                            # http://localhost:5173
```

Vite proxies `/api` to `http://localhost:5000`, so no CORS configuration is needed in development.

### Sample data

`samples/sample-sales.csv` has 1,512 orders across two years with deliberately planted problems, so every quality check has something real to find: 30 missing customers, 67 `NA` discounts, 57 missing profits, 12 exact duplicate rows, region names differing only by case and spacing, and a handful of genuine bulk orders that land far outside the IQR fences. `samples/generate-sample-sales.awk` documents how it was built.

---

## Configuration

Settings come from `appsettings.json`, overridden by environment variables (`Section__Key`). **Secrets are never stored in the repository** — set them through environment variables, `.env` (Compose), or user secrets (local).

| Variable | Default | Purpose |
|---|---|---|
| `ConnectionStrings__DefaultConnection` | local PostgreSQL | Application database |
| `Ai__ApiKey` / `OPENAI_API_KEY` (Compose) | *(empty)* | Enables model-written analysis, SQL generation and model-planned chat |
| `Ai__Model` | `gpt-4o-mini` | Model identifier |
| `Ai__BaseUrl` | `https://api.openai.com/v1` | Any OpenAI-compatible endpoint |
| `Ai__TimeoutSeconds` · `Ai__MaxRetries` | `60` · `2` | Provider call limits |
| `Ai__UseJsonResponseFormat` | `true` | Disable for providers that reject `response_format` |
| `FileUpload__MaxFileSizeBytes` | `52428800` | Upload limit, applied to Kestrel, the form reader and the validator |
| `FileUpload__StorageRootPath` | `storage` | Where uploads, sandboxes and reports live |
| `DataProcessing__MaxRows` | `500000` | Rows profiled; beyond this the dataset is marked truncated |
| `QuerySafety__MaxRows` · `QuerySafety__TimeoutSeconds` | `1000` · `15` | Row cap and execution time limit for sandbox queries |
| `DatasetSummary__MaxSerialisedChars` | `24000` | Hard budget for what is sent to the model |
| `RateLimiting__UploadPermitsPerMinute` · `RateLimiting__AiPermitsPerMinute` | `10` · `20` | Per-client limits |
| `Cors__AllowedOrigins__0` | `http://localhost:5173` | Allowed browser origins |
| `Database__MigrateOnStartup` | `true` | Disable when migrations run as a separate deployment step |
| `ForwardedHeaders__Enabled` | `false` | Trust `X-Forwarded-For` from a reverse proxy |

---

## API

Interactive documentation is at `/swagger`. Every response uses one envelope:

```json
{ "success": false, "message": "The request contains invalid values.", "errors": ["..."],
  "validationErrors": { "question": ["Ask a question about the dataset."] },
  "errorCode": "validation_failed", "traceId": "0HN..." }
```

| Method | Route | Description |
|---|---|---|
| `POST` | `/api/datasets/upload` | Upload a CSV/XLSX; returns `202` and queues profiling |
| `GET` | `/api/datasets` | Paged list with search and status filter |
| `GET` | `/api/datasets/{id}` | Dataset, columns and overview |
| `GET` | `/api/datasets/{id}/status` | Processing status, for polling |
| `GET` | `/api/datasets/{id}/preview` | Server-side paged, sorted, searched rows |
| `GET` | `/api/datasets/{id}/profile` | Full profile and quality issues |
| `GET` | `/api/datasets/{id}/statistics` | Per-column statistics by role |
| `GET` | `/api/datasets/{id}/correlations` | Correlation matrix, strongest pairs, caveat |
| `GET` | `/api/datasets/{id}/outliers` | IQR and z-score outliers per column |
| `GET` | `/api/datasets/{id}/charts` | Recommended charts as structured data |
| `POST` | `/api/datasets/{id}/analyze` | Run or return the AI analysis |
| `GET` | `/api/datasets/{id}/analysis` | Latest stored analysis |
| `POST` | `/api/datasets/{id}/chat` | Ask a question; returns answer, SQL and rows |
| `GET` | `/api/datasets/{id}/chat/conversations` | Conversation list |
| `GET` | `/api/datasets/{id}/chat/conversations/{cid}` | Conversation history |
| `GET` | `/api/datasets/{id}/chat/suggestions` | Starter questions from the dataset's columns |
| `POST` | `/api/datasets/{id}/sql` | Generate SQL from a question, validate, run, explain |
| `POST` | `/api/datasets/{id}/sql/execute` | Validate and run user-written SQL |
| `GET` | `/api/datasets/{id}/sql/schema` | Sandbox schema and safety rules |
| `POST` | `/api/datasets/{id}/generate-report` | Generate a PDF report |
| `GET` | `/api/datasets/{id}/report` | Download the latest report |
| `DELETE` | `/api/datasets/{id}` | Delete the dataset and everything derived from it |
| `GET` | `/api/dashboard` | Portfolio-wide counters |
| `GET` | `/health` · `/health/live` | Readiness (includes the database) · liveness |

Status codes: `200`, `202` (upload), `400` (validation, invalid file), `404`, `409` (dataset still processing), `422` (processing failure), `429` (rate limited, with `Retry-After`), `502` (model provider failure), `500` (unexpected — message is generic, details are in the log under the trace id). A SQL statement refused by the safety validator is an expected outcome, not an error: the SQL endpoints return `200` with `isValid: false` and the rule that refused it.

A ready-made request collection is in `src/AIDataAnalyst.API/AIDataAnalyst.API.http`.

---

## Security

**Generated SQL** is contained by three independent layers:

1. **Structural isolation** — the one that carries the weight. Each dataset is materialised into its own single-table SQLite file. Generated queries run there, on a connection opened `Mode=ReadOnly` *and* with `PRAGMA query_only`. The PostgreSQL application database is unreachable from every query endpoint; there is nothing else in the sandbox to read and no way to write.
2. **Syntactic validation** (`SqlSafetyValidator`) over a real tokeniser, not a regex: exactly one statement; `SELECT` or a CTE ending in one; no comments; no statement-modifying keyword anywhere (`INSERT`, `UPDATE`, `DELETE`, `DROP`, `ALTER`, `TRUNCATE`, `EXEC`, `ATTACH`, `PRAGMA`, …); function calls from an **allow-list** (which is what keeps `load_extension` and `readfile` out); table references must resolve to the dataset or a CTE; recursive CTEs refused. Every refusal names its rule.
3. **Execution limits** — a SQL `LIMIT` injected or clamped, and a wall-clock limit enforced with `sqlite3_interrupt`. (`CommandTimeout` in Microsoft.Data.Sqlite only bounds lock waits; a test proves a triple self-join is actually stopped.)

**Chat SQL** is never written by the model at all: plans are compiled with identifiers generated by this application and values bound as parameters. A test sends `North'; DROP TABLE dataset; --` as a filter value and confirms it is compared as data.

**Uploads** — extension allow-list, size limit enforced at Kestrel, the form reader and the validator; file-signature checks (executables, PDFs, images, archives and legacy `.xls` refused; `.xlsx` must be a ZIP; `.csv` must not contain binary); file names sanitised; every storage path resolved and verified to stay inside the storage root.

**Secrets** — API keys come from environment variables or user secrets, are attached per request, and are never logged. `.env` is git-ignored; `.env.example` documents every variable with safe defaults.

**Errors** — only exceptions deriving from `DomainException` carry messages to the client. Everything else returns a generic message and a trace id; stack traces, SQL and connection details stay in the log. Database exceptions are translated before they can leak constraint names.

**Other** — per-client rate limiting with separate budgets for uploads and model-backed endpoints; explicit CORS origins; `X-Content-Type-Options`, `X-Frame-Options` and `Referrer-Policy` from nginx; the API container runs as a non-root user; model prompts receive a bounded summary rather than the dataset.

**Not in scope** — authentication and authorisation. Any deployment beyond a single trusted user needs an identity provider and per-user dataset ownership; see [Future improvements](#future-improvements).

---

## Testing

```bash
dotnet test
```

**465 tests** — 396 unit, 69 integration — all runnable offline with no database or API key.

**Unit tests** cover the parts where a wrong answer produces no error, only a wrong number:
- Statistics against hand-worked values: interpolated quantiles, sample standard deviation, skewness, histogram totals
- Outliers under both methods, including the zero-IQR case and the masking effect that makes the methods disagree
- Pearson correlation on pairwise-complete data, constant columns, strength bands
- Parsing: currency, thousands separators, European decimals, accounting negatives, percentages, dates, and refusing bare numbers as dates
- Type and role inference, missing-value markers, identifier detection
- An end-to-end profile of the sample file, checked against figures computed independently with shell tools
- **The SQL safety validator against adversarial input**: stacked statements, comment smuggling, mixed-case keywords, `SELECT … INTO`, forbidden functions, system tables, recursive CTEs, literals containing keywords
- Plan validation and compilation, including injection through filter values
- AI orchestration with a substituted client: every fallback path, cancellation, and that the prompt carries a bounded summary rather than the dataset
- Structured-output parsing of fenced, prose-wrapped, truncated and malformed responses
- Upload validation including renamed executables and path-traversal file names

**Integration tests** host the real API with `WebApplicationFactory`, replacing only PostgreSQL (with in-memory SQLite) and, where needed, the model client (with a scripted one). They exercise the actual background worker, file readers, sandbox and PDF generator:
- Upload → background profiling → every read endpoint; Excel uploads; failed files recorded and the worker surviving them
- Statistics endpoint checked against revenue totals parsed directly from the CSV
- Chat whose numeric answer matches both the query result and an independent calculation
- Model-backed paths: a hallucinated column refused, injection neutralised, destructive SQL refused, a runaway query interrupted at its time limit
- PDF generation and download (`%PDF-` header)
- Error envelopes, no stack traces, malformed JSON, rate limiting (`429`)

Writing the tests found real bugs, each fixed: a tokeniser that split `1.5` into three tokens; `LIMIT (subquery)` refused as an unknown function; a numeric-as-text check that could never fire on realistic data; truncated example values caused by LINQ binding a method group to its indexed overload; broken Swagger generation from colliding generic schema names; malformed JSON silently bound as `null`; and a query timeout that did not actually stop queries.

---

## Design decisions and trade-offs

- **SQLite sandbox per dataset instead of querying PostgreSQL.** Isolation is structural rather than policy-based, typed storage makes numeric sorts and aggregates correct, and paging a large file is an indexed `LIMIT` rather than a re-parse. Cost: the data is stored twice (the immutable upload plus the sandbox).
- **In-process queue instead of a broker.** A bounded `Channel` keeps the deployment to three containers and back-pressures uploads instead of growing without limit. Work in flight does not survive a restart; `IBackgroundTaskQueue` is the seam where a durable queue would go.
- **Profile stored as `jsonb`, columns also stored relationally.** The document is the source of truth for deep statistics; the rows make column metadata indexable and joinable.
- **Two outlier methods, not one.** They disagree for good reasons, and showing both is more honest than picking one.
- **No vendor SDK for the model.** The OpenAI-compatible wire format is implemented by most providers; a direct `HttpClient` keeps the application provider-agnostic at no cost.
- **Deterministic fallbacks are features, not stubs.** The application is fully demonstrable with no key and degrades rather than fails when the provider does.
- **Hand-written mapping.** DTOs deliberately differ from internal models (enums as strings, caveats attached), which a convention mapper would obscure.

---

## Future improvements

- Authentication (OpenID Connect) and per-user dataset ownership
- A durable job queue (e.g. Azure Service Bus or RabbitMQ) with retries and a dead-letter view
- Blob storage (`IFileStorage` implementation for Azure Blob / S3)
- Streaming profiling for files larger than memory, and Parquet/JSON input
- Streaming model responses to the chat
- Per-group quantiles and box plots by category; Spearman correlation for monotonic non-linear relationships
- Frontend unit and end-to-end tests (Vitest, Playwright)
- OpenTelemetry traces and metrics, including model token usage per request
- Model evaluation: a fixed question set scored for plan accuracy against known answers

---

## Why this project demonstrates production-level .NET and AI engineering

**It treats the language model as an untrusted component.** The model's output is parsed into typed contracts, validated against the real schema, compiled rather than concatenated, executed in isolation, and bounded in what it sees. It is used for what it is good at — interpreting intent and writing prose — and kept away from what it is bad at, which is arithmetic over data it cannot see. Every answer carries its evidence.

**It fails well.** Every external dependency has a defined failure mode: the provider (retry, then deterministic fallback, labelled), malformed model output (sectioned retry, then fallback), a bad upload (refused before touching disk), a file that parses badly (recorded as a failed dataset without killing the worker), an expensive query (interrupted at its limit), an unexpected exception (generic message, trace id, full detail in the log).

**The architecture earns its layers.** The application layer is pure C# and is where the tests concentrate; infrastructure choices — PostgreSQL, SQLite, OpenAI, QuestPDF, local disk — are each behind an interface and replaceable by registration. Controllers contain no logic. Configuration uses the options pattern throughout, async flows carry cancellation tokens, and nothing is a magic string that could drift from its counterpart.

**Security is layered and tested, not asserted.** SQL safety has three independent layers, and the tests attack it the way an adversary would. The one claim that turned out to be false during development — a query timeout that did not stop queries — was found by a test and fixed with the correct mechanism.

**It is honest about data.** Missing-value markers are recognised, types are inferred by majority with the exceptions reported, the original file is never modified, correlations carry their caveat, samples are labelled as samples, and the UI always says whether a model or the statistics engine wrote what the user is reading.

**It is deliverable.** One `docker compose up` brings up the stack with migrations applied; CI builds, tests and containerises on every push; the README documents every setting.

---

## License

MIT — see [LICENSE](LICENSE).
