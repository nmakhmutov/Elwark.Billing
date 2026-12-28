# Elwark Billing

Offers, prices, checkout, webhooks, orders, refunds, receipts and reliable purchase events.
Pass product SKU attributes unchanged. Products own licenses/access, Identity accounts/contacts,
Backoffice staff administration/audit.

## Engineering standard (.NET)

Mandatory across Elwark backends. Overrides all other documentation and sections, even if tests pass.

### Architecture

- Dependencies inward only: Domain ← Application ← Infrastructure ← hosts (Api, Worker, Cli, Desktop).
  Domain excludes ASP.NET Core, EF, Protobuf, Mediator, gRPC, UI and external SDKs. SOLID: one reason to
  change per type/file. Extend by types, avoid growing switches/flags. Constructor injection only.
  No static state, service locator or NotSupportedException stubs.
- One sealed root per aggregate folder, local AggregateRoot with private-set uint Version, private constructors,
  named static factories, private setters. Only the root changes children, timestamps, revisions and flags.
  Name operations by intent. Validate before mutation including invalid default IDs/structs. Store UTC, deep-copy
  mutable inputs, expose read-only child views and typed public APIs.
- Immutable value objects for validated values, Meziantou.Framework.StronglyTypedId for IDs. No raw string/Guid/long
  across Domain boundaries. Reject empty GUIDs in constructors, expose IsEmpty. Use only injected TimeProvider
  extensions clock.UtcNow and clock.NewGuid() for time and root/child UUIDv7s. Only extensions call GetUtcNow().
  Every backend `[StronglyTypedId<Guid>]` explicitly sets GenerateToStringAsRecord = false and
  GuidGenerationStrategy = GuidGenerationStrategy.Version7 (only Identity SecurityStamp uses GuidGenerationStrategy.Version4).
  Define StronglyTypedId_Attributes in generator projects for reflection. Architecture-test both arguments.
- Typed outcomes for validation, absence, conflicts, stale revisions, duplicates and denials. Domain alternatives:
  `closed record <Operation>Result` with nested sealed record cases, shared only for identical cases and semantics.
  No protocol codes. Predicates return bool, operations without alternatives void. Broken invariants only:
  at most one DomainException subclass per aggregate including children, stable Code = nameof(factory).
  Standalone values offer nonthrowing parsing and reject invalid constructor input with ArgumentException or subtype.
- One aggregate per command transaction. Only services with external event consumers (Identity, Billing) use
  domain events and transactional outbox. IDomainEvent has read-only UTC DateTimeOffset OccurredAt.
  In each emitting aggregate's Events/ use `closed record <Root>Event` with typed root ID and OccurredAt.
  Raise immutable past-tense sealed record facts only after change. DomainEvents preserves order, DequeueEvents()
  drains. Infrastructure maps each to a separate `<Root>IntegrationEvent` with UUIDv7 outbox ID from EventId.New()
  independent of clock and OccurredAt. No wire types, serialization or delivery IDs in Domain.
- Application defines small caller-shaped ports, Infrastructure implements and selects locks. Only four kinds:
  I{Root}Repository per aggregate and I{Name}Repository for other writes including bulk, one IUnitOfWork,
  `I*Reader` projections, capability ports (`*Signer`, `*Verifier`, `*Storage`). No Store/Transaction suffixes.
- One operation per folder. Public sealed `*Command`/`*Query` record and internal sealed `<MessageName>Handler`
  in message file, validator and result adjacent. Handle(command or query, cancellationToken), read properties
  directly without deconstruction. Inject narrow ports, never mediator/sender. Check and execute on the same
  data. Commands load via repository, recheck mutable permissions under lock, call root methods, save via unit of work.
  Queries and validators are read-only even across services. Project required fields directly without tracking.
  No mutation, writes, work scheduling, session renewal or cache updates. Separate any preparation writes.
- All Mediator messages return one local C# 15 `union Result<T>(Success<T>, Failure)`. Use `Result<Unit>` without
  payload and `IStreamCommand<Result<T>>` for item streams. Return `Success<T>` (null only for valid optional absence)
  or a local closed record Failure case. No failures in success, nesting or `default(Result<T>)`. Match both branches,
  Map/Bind only successes, preserve failures. Host maps protocol statuses.
- `Add<App>Application` registers services, validators and scoped generated Mediator. RequestLoggingBehavior wraps
  sequential FluentValidation in ValidationBehavior with fresh contexts. `IResult<TResponse>` returns Failure.Validation
  before handler (one failure then stop for streams), safe property names and rule codes only. No ValidationException
  or attempted values. Propagate cancellation and unexpected exceptions. Log once per request/stream enumeration:
  trace ID, message type, duration, outcome (distinguish rejection, caller cancellation, failure), optional domain code.
  No request/response data or exception contents in pipeline logs/spans. Logging failures preserve outcome/exception.
- Self-contained service. Host calls `Add<App>Application` and `Add<App>Infrastructure` explicitly. Focus registration
  methods on persistence, providers or caching. Infrastructure never references hosts. Create only needed folders:
  Persistence/ (context, Configurations/, Converters/, Migrations/, migrator, SQL, locks, unit of work),
  Repositories/ writes, Readers/ projections, Providers/ or capability modules for external adapters and SDKs.
- One local sealed UnitOfWork implements IUnitOfWork. Share execution, factories on concrete steps.
  ExecuteAsync statically allows only Committed or known conflicts. Only TryExecuteAsync allows Refused,
  rolling back all writes including bulk SQL. Default ReadCommitted, no nesting. Preserve final checks, save root
  and outbox once. Keep exceptional intermediate saves in transaction and test rollback. Type only expected
  version conflicts and operation-specific known constraints. Propagate all else including cancellation.
  Clean up only this operation's tracked state.
- Root xmin always controls concurrency. Child changes advance it, no-ops/rejections preserve it. For contested
  child invariants lock root FOR UPDATE. Other read-only roots: untracked FOR SHARE. AdvisoryLockKey only
  serializes first creation by natural key. Document fixed lock order beside it. No external network calls in write transactions.
  Claim work under short transactions with expiring leases. Accept only current unexpired owner completion.
  Preserve retries and idempotency.
- One DbContext/model, one entity configuration/file. Model-test explicit IsRequired(true) or IsRequired(false) per mapped property
  and snake_case via UseSnakeCaseNamingConvention. Store enums with explicit numeric values. Regenerate one current initial migration
  with model via `dotnet ef migrations add`. Keep EF file/class names and timestamp, edit only documented
  migrationBuilder.Sql blocks. EF LINQ, ExecuteUpdate, ExecuteDelete. FOR UPDATE, FOR SHARE and SKIP LOCKED via TagWith
  and one RowLockInterceptor (DbCommandInterceptor). Require active transaction, supported row-returning shape.
  Reject conflicting tags, scalar EXISTS, unsupported joins, multiple statements and existing locking clauses.
  Only SQL beyond EF (advisory locks, ON CONFLICT, session settings) in RawSql.cs.
- Map jsonb directly to CLR types with Npgsql, never strings or EF serialization converters. Single shape:
  concrete type. Multiple: mapped interface with JsonPolymorphic, JsonDerivedType and stable explicit discriminators.
  EnableDynamicJson for POCOs on service data sources, AllowOutOfOrderMetadataProperties for polymorphism.
- One Npgsql ConnectionStrings:PostgreSQL (ConnectionStrings__PostgreSQL) for all DB hosts and migrator, provided
  through configuration. No per-field options. Validate on startup. Require Persistence:RootCertificatePem and
  SSL Mode=VerifyFull outside Development and isolated Ci. Any PEM forces VerifyFull. Share parsing, trust and JSON
  mapping with separate migrator, separate migration timeouts. Reuse one application data source per configuration.
- One Worker replica (Recreate), one Quartz.NET RAM scheduler. No DB, provider or Infrastructure access.
  Jobs call Api internal maintenance gRPC. Api sends idempotent commands claiming rows FOR UPDATE SKIP LOCKED
  across replicas.

### API and verification

- Prefer ASP.NET Core, EF, gRPC and BCL features including Output Caching, request size metadata and Base64Url.
  No UserState/HttpContext.Items side channels or attribute reflection where metadata/options suffice.
  Program.cs only calls `builder.Add<App>Api()`, builds, calls `app.Use<App>Api()`, `app.Map<App>Endpoints()`, RunAsync().
  Keep public partial class Program. Hosting/ApiExtensions.cs groups internal void extensions by responsibility.
  Api owns HTTP handlers, request context, Authentication schemes, Authorization policies and Configuration options.
  Bind typed options once, validate on start. Prefer DataAnnotations, nest custom `IValidateOptions<T>` as Validator.
- `Endpoints/<Feature>` for routes/DTOs, Grpc/{Services,Contracts}. Endpoints, pages, gRPC, view models and jobs
  translate input, send one request, map outcome. Bind typed IDs, use ToCommand, ToQuery and Response.From as needed.
  ISender with cancellation. Application orchestrates. No persistence, IMediator, raw config or service location in handlers.
  Proto conversions on generated partial message classes: static Message From(T), T ToDomain(), TryToDomain().
  Invalid wire input → INVALID_ARGUMENT.
- Protobuf account IDs use `elwark.common.v1.AccountId` (`message AccountId { int64 value = 1; }`).
  Require positive values. Use the shared message for single and repeated IDs, never bare scalars.
- Match results at edge. AddProblemDetails, global IExceptionHandler, one edge extension for exceptions and
  results. Include kebab-case code, traceId and safe validation fields. No endpoint helpers or custom error bodies.
  Preserve HTML, signed and protocol responses. Separate cancellation. Unary/stream gRPC interceptor:
  RpcException with elwark-error-bin, ErrorDetail SCREAMING_SNAKE_CASE per Elwark.Contracts, traceId, ≤16 fields.
  Stale → Aborted, unmet condition → FailedPrecondition, duplicate → AlreadyExists.
- Deny by default, explicit anonymous or ASP.NET Core schemes/policies/handlers. Typed caller from authenticated
  principal/features. NetworkOptions validates distinct ports: one public HTTP via Ingress, one private gRPC for
  all services. Every RPC needs Identity token and `[Authorize]` policy. Before routing allow only registered RPC
  paths internally. After routing verify GrpcMethodMetadata against local port. Wrong port → 404 including probes.
- TimeoutOptions, RateLimitOptions, RequestLimitOptions. ASP.NET request timeouts (HTTP 30s default, named policies),
  preserve gRPC deadlines/streams. After trusted proxy processing and authentication use verified-key token buckets
  without queues. Return 429 with Retry-After or ResourceExhausted. Bound Kestrel bodies, forms, gRPC messages.
  Separate probe concurrency cap, 503 on saturation.
- LoggingRegistration: Serilog JSON stdout in production, readable development text. Include ApplicationName and
  Environment. Keep Mediator outcomes, no per-request completion logs including probes. Exclude query strings,
  actual paths, caller addresses and raw exceptions. Information denials/cancellations, Warning limits/timeouts,
  Error server faults. Real entry point logs startup failure once as safe Fatal and exits nonzero.
  Infrastructure HealthRegistration and CachedHealthCheck validate HealthOptions timeout/cache duration,
  cache dependencies via HybridCache. Short-circuit /healthz without dependencies and /readyz with ready-tagged
  checks. Healthy or Unhealthy only, 503 on failure.
- Only the migration process can change the schema. Use the DDL role for migration, runtime credentials
  for read-only schema verification, and no schema checks in probes or Worker. For services with a Cli,
  run migrate with Persistence__RuntimeRole followed by verify-database before starting the Api.
- CI runs read-only builds and tests for pull requests and master pushes. Cancel stale PR runs, account for
  renames and deletions, and run all applicable checks when the base is unknown. Use ephemeral checkouts.
  Keep Compose smoke tests local. No publishing, release or deployment automation until hosting is available.
- Use current analyzers, enforce style and treat warnings as errors. Do not cache dependencies or builds
  between CI runs. Restore and audit direct and transitive packages. Check WHITESPACE and IMPORTS, build
  Release once with -warnaserror -p:EnforceCollectionEmptiness=true and run Release tests without rebuilding
  or restoring. Fail empty focused test runs. Exclude bin/obj from image inputs.

### C#

- Latest stable C#/.NET per Directory.Build.props, nullable, zero Release warnings. Records, primary constructors,
  pattern matching. Only Application `Result<T>` uses union. Other alternatives including transaction outcomes use
  closed record. Match result itself exhaustively. Distinguish absence from failure. Construct empty cases directly.
  Factories only on data cases, returning that case: Create for one path, named for distinct fixed values.
  Bind fixed protocol codes in Application failure cases, pass only variable data. Map DomainException.Code at edge.
- Behavior on local types belongs to them. Extension members only for frequent outer-layer operations on Domain
  or library types at module boundaries. Use generated members like XxxId.TryParse. Static classes only for
  extension blocks, `[LoggerMessage]` or constants. Interfaces declare only, including static members.
  Shared behavior: interface → abstract base → concrete class.
- Pass, compare and log typed IDs/values directly. Read .Value only internally or at serialization edges (EF,
  wire, RawSql parameters). Validate untrusted input once at boundary. Trust internal non-null contracts.
- Sources and tests: only IsEmpty/IsNotEmpty extensions for blank strings (null, empty, whitespace).
  No string.IsNullOrWhiteSpace/IsNullOrEmpty elsewhere. Preserve exact lengths for significant protocol/config
  whitespace. Same extension properties for in-memory collections (null/empty). Never enumerate twice.
  ELW0001 flags parameterless Any() and size vs zero. Preserve predicates, IQueryable/EF expressions, exact sizes,
  native span checks and protocol null semantics.
- Store calls including awaits in locals before switches, await before branching, never return await directly.
  Local collections: `var items = new List<Item>();` with comparer as needed. Collection expressions only for fields,
  properties, arguments and returns. `System.*` usings first. LINQ one operator/line. Limit 120 chars. Parameter and
  argument lists on one line if they fit, else end first line with (, one item/line, ) alone.
- Inject `ILogger<T>` last. `[LoggerMessage]` with safe structured fields, exceptions only if contents safe.
  No static loggers, secrets or personal data.
- Only HybridCache via `Add<App>HybridCache` once/host with TimeProvider, no default L2. No IMemoryCache,
  AddMemoryCache, IDistributedCache or manual caches. Serializable immutable records and immutable collections.
  Named constant keys, hash unbounded keys. HybridCacheEntryOptions expiry. Await GetOrCreateAsync via WaitAsync(ct),
  never pass caller token into cache.
- Central Directory.Packages.props, references only in consumers. After package changes run
  `dotnet list package --vulnerable --include-transitive`. Disable RestorePackagesWithLockFile, ignore and never
  commit packages.lock.json.

### Tests

- xUnit Method_Scenario_ExpectedBehavior, Arrange/Act/Assert, one act. No logic, magic values or custom display
  names. Delete empty/assertion-free tests. Test changed behavior, preserve expectations on refactors.
  Test each rule at owner, full value validation matrix once, success/rejection per public entry point.
  Cover custom validation, conversions, mappings and wire formats. Skip libraries, generated members, trivial
  properties, standard record equality and default serialization. Avoid source text, file names and repeated matrices.
- Per-layer Docker-free unit/architecture projects (Domain, Application, Infrastructure, Api, Worker, Cli).
  Verify types, inward dependencies and endpoint metadata. Api.Tests never references other hosts.
  Check Cli/Worker consume inner GUID IDs without declaring their own. Domain tests reference own Domain only.
  Check sealed roots, private state, result factories, exceptions, invariants and unchanged state on rejection.
  Infrastructure checks repository/reader roles, one sealed unit of work and closed outcomes.
- Application.Tests: message/handler shape, sole union and both cases. Call Handle directly for outcomes/effects.
  One ValidationBehavior suite for no validator, success, aggregated errors, cancellation and invalid command/query
  short-circuit. Cover both composition branches and failure propagation. Prefer FakeTimeProvider and NullLogger
  unless testing logging. NSubstitute only if simpler. Stateful fakes for changes/transactions.
- One Integration.Tests project grouped by layer: real DI/Mediator, WebApplicationFactory, Kestrel HTTP/gRPC,
  processes and persistence. Headless UI for UI hosts. Keep host configs in own output directories.
  Pipeline-only tests avoid DB. Verify invalid requests via real ISender.Send fail without exceptions/handler effects.
- One xUnit collection owns PostgresFixture: single PostgreSQL 18 Testcontainer and application DB/run.
  Run built Cli from own output: migrate as DDL, verify-database as runtime. Fail setup immediately on error.
  No clones, per-case DB, EnsureCreated, direct EF migration or manual DDL setup. Setup proves empty migration once.
  Real Cli tests cover missing/unknown history, runtime history write denial and repeat migration preserving data.
- Serialize DB cases. Before each TRUNCATE ... RESTART IDENTITY preserving EF history, restore seeds/sequences.
  Admin credentials in fixture only, runtime permissions for scenarios. Always dispose clients, stop background work
  and undo schema/grant changes. Concurrent connections only within races. Parallel unrelated collections.
- One offline Infrastructure.Tests ModelArchitectureTests suite: relational names, typed jsonb, enum storage,
  constraints and single HasPendingModelChanges comparison. Real PostgreSQL adapters: test ownership, constraints,
  query counts, races, locks, commits, refusals, rollback and atomicity. EF-save and reload every JSON variant
  with cleared tracker or fresh context. Never mock EF or assert generated SQL. Reuse fixtures and CI jobs.

## Working rules

- Latest owner instruction wins. Ask about conflicts or ambiguity, one question at a time. Reply in Russian.
  Preserve commands, identifiers and paths. Keep secrets out of code, docs, images and logs.
- Direct approval required for branches, worktrees, index changes, commits, pushes and stashes. No nested repos.
  Restore via `git show HEAD:path > path`.
- Always `timeout <seconds> <command>`. No env prefixes, redirected homes, `sed -i`, backups or stray files.
  Stop and ask on write denial.
- No new code comments in any language. Keep others' comments. Blank line before standalone `return` after
  statements except braceless branches/loops, cases and one-line guards.
- Handle analysis and docs directly. For code delegate implementation and tests to one writer one tier down.
  Coordinator independently reviews the diff and evidence at session tier. Escalate critical review (auth,
  migrations, user data deletion) one up. Fable → Opus → Sonnet → Haiku. Cite applicable rules and standards.
  Reuse the writer for fixes. Only parallelize independent changes worth the overhead (≤3 writers,
  separate copies, merge via `git merge-file`). No nested delegation.
- Assign each check once. Share local logs by path with exit status, totals, warnings and distinct failures.
  Repeat required runs and recheck affected changes. Verify full acceptance on the final inputs.
- Done requires warning-free Release, affected suites green, diff checked against rules and a short Russian
  report of changes, checks and gaps.

## Project specifics

Follow [L0–L7](docs/PLAN.md) and [queue](../Elwark.Folio/docs/tasks/ROADMAP.md). Create components only
in their stage. No React cabinet. Elwark.Billing.slnx uses src/Billing.*, tests/, global.json SDK 11.0.100.
Billing.Cli owns database migration and verification. Run the Worker → Api Compose smoke locally.

- **Caching:** keep Worker machine tokens in process only. Disable distributed caching for both the token
  and renewal entries. Cancel only the caller's wait on a shared read, including the read before eviction.
  A rejected token must never evict a newer one.

```sh
timeout 600 dotnet restore Elwark.Billing.slnx
timeout 600 dotnet format Elwark.Billing.slnx --no-restore --verify-no-changes --diagnostics WHITESPACE IMPORTS
timeout 900 dotnet build Elwark.Billing.slnx -c Release --no-restore -warnaserror -p:EnforceCollectionEmptiness=true
timeout 1200 dotnet test Elwark.Billing.slnx -c Release --no-build --no-restore --blame-hang-timeout 5m
```

- **Roles:** `billing.admin` and `billing.viewer` come from the Identity token; no role tables and no own audit.
- **Payments in tests and staging** go through `FakeProvider`; it is enabled by configuration in Development and
  staging, and the service refuses to start with it enabled in Production. Tests never call a real provider; provider
  credentials come only from the environment.
- **Contracts:** Billing schemas live in `../Elwark.Contracts/proto/billing/`. The `contracts/` submodule
  is pinned to a release tag `vX.Y.Z` and bumped in a separate change.
- **Crypto profile:** ES384 for Identity tokens, AES-256-GCM for stored secrets, TLS 1.3, OpenSSL 3.5 or newer in images.
