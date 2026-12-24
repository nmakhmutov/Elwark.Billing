# Elwark Billing

The central payments service of Elwark: offers and prices, checkout, provider webhooks, orders, refunds, receipts and
reliable delivery of purchase events to products. Products describe what is sold through SKU attributes that Billing
passes through without interpreting; licenses and access stay in the products, accounts and contacts in Elwark
Identity, staff administration and audit in Elwark Backoffice.

## Engineering standard (.NET)

This section is identical in every Elwark .NET repository. It wins over every other section and document; a change
that breaks it is not done, whatever its tests say.

### Architecture

- **Layers:** `Domain` ← `Application` ← `Infrastructure` ← hosts (`Api`, `Worker`, `Cli`, `Desktop`). Dependencies
  point inward only. Domain references no ASP.NET Core, EF Core, Protobuf, Mediator, gRPC, UI framework or external
  SDK.
- **Aggregates own invariants.** One root per aggregate; children change only through root methods. Setters are
  private; state changes go through intention-revealing methods that validate first and mutate second. Nothing outside
  the aggregate sets revisions, timestamps, flags or child rows.
- **Domain structure.** Keep a sealed root in its aggregate folder. Inherit the local `AggregateRoot` with
  private-set `uint Version`. Use private constructors and named static factories. Check required typed IDs and
  validated struct values for invalid `default` before changing state. Reject empty GUIDs in ID constructors,
  expose `IsEmpty` and create aggregate and child UUIDv7 IDs through the clock without a second generator. Normalize
  stored instants to UTC. Copy caller-owned collections, including nested mutable values, before retaining them.
  Expose child collections through read-only views. Keep validated values typed through the public aggregate API.
- **Domain results.** Model expected alternatives with a `closed record <Operation>Result` containing nested
  `sealed record` cases. Keep factories off the parent result. Instantiate cases without data directly with
  `new OperationResult.Changed()`. A case with data owns its factory, e.g. `OperationResult.Added.Create(id)`.
  Share a result only when the possible cases and meanings match.
  Match the result itself exhaustively. Keep protocol codes out of Domain results. Use `bool` for predicates and
  `void` for operations with no alternatives. A broken invariant uses at most one exception type per aggregate,
  including its children. Standalone value objects expose non-throwing parsing for expected invalid input and
  reject invalid constructor arguments with `ArgumentException` or its subclasses.
- **Value objects and typed IDs.** Every validated value is an immutable value object; every identifier is a strongly
  typed ID (`Meziantou.Framework.StronglyTypedId`). Raw `string`, `Guid` or `long` never cross a domain boundary. New
  entity GUIDs are UUIDv7 from the injected clock. Use the injected `TimeProvider` through its `clock.UtcNow` and
  `clock.NewGuid()` extensions; `GetUtcNow()` is called only inside them.
  Every `[StronglyTypedId<Guid>]` in every backend layer explicitly sets `GenerateToStringAsRecord = false` and
  `GuidGenerationStrategy = GuidGenerationStrategy.Version7`. Define `StronglyTypedId_Attributes` in projects
  that use the generator. Preserve annotation metadata for reflection. Check both explicit attribute arguments
  in architecture tests. Test custom validation and conversions. Do not test members supplied by the generator.
- **One aggregate per transaction.** A command loads the aggregate, calls its methods and saves it. The root carries
  the concurrency token. Domain events and an outbox exist only in a service whose events have a consumer in another
  service (today Identity and Billing): there the root raises them and persistence writes them to the outbox in the
  same transaction; a service without such a consumer raises no domain events and has no outbox.
- **Domain events.** In a publishing service, `IDomainEvent` exposes a read-only UTC `DateTimeOffset OccurredAt`.
  An aggregate that raises events defines a `closed record <Root>Event` with its typed root ID and `OccurredAt`
  in its `Events` folder.
  Use immutable `sealed record` cases named for facts in the past tense, such as `AccountDisabled`. The root calls
  `Raise` only after a state change. `DomainEvents` exposes the pending facts in order and `DequeueEvents()` drains them.
  Infrastructure maps each fact to a separate `<Root>IntegrationEvent` and persists it with its UUIDv7 outbox ID.
  Generate the outbox ID with `EventId.New()` independently of the injected clock and the event's `OccurredAt`.
  Keep delivery IDs off domain facts. Wire types and serialization belong outside Domain. A receiver needs no outbox.
- **Locking.** The root's `xmin` row version is always the concurrency token. A command whose invariant depends on
  child rows under contention (seats, one active item per key) loads the root `FOR UPDATE`; other aggregates it only
  reads are taken `FOR SHARE` without tracking; advisory locks (`AdvisoryLockKey`) only serialize first creation by a
  natural key. Lock order is fixed per repository and documented next to `AdvisoryLockKey`.
- **Expected outcomes.** Return typed values for validation failures, absence, conflicts, stale revisions,
  duplicate operations and authorization refusals. Reserve `DomainException` for broken invariants.
  Keep a stable `Code` and one exception subclass per aggregate.
- **Ports in Application, adapters in Infrastructure.** Four kinds, no other port suffixes (`Store`, `Transaction`):
  `I{Root}Repository` per aggregate root and `I{Name}Repository` for every other write (rows without invariants, bulk
  `ExecuteUpdate`/`ExecuteDelete`); one `IUnitOfWork` runs a command's step in a transaction and commits the root with
  its events, if any; `I*Reader` for read models; ports to external systems are named by capability (`*Signer`,
  `*Verifier`, `*Storage`). The adapter, not the port, picks the lock. Interfaces are small and shaped by the caller.
- **Application scenarios.** Use one folder per operation. Keep the public sealed `*Command` or `*Query` record
  and its internal sealed `<MessageName>Handler` together in the message file. Keep its validator and result in
  adjacent files. Name the `Handle` parameters `command` or `query` and `cancellationToken`. Inject narrow ports,
  never a mediator or sender. Queries read projections via readers without loading aggregates. Use a single
  operation's data for checks and execution. Check mutable permissions under the relevant locks before mutation.
- **Application results.** Every Mediator command and query returns exactly one `Result<T>`. Use `Result<Unit>`
  for a command without a payload and `IStreamCommand<Result<T>>` for a stream of items. Define the same C# 15
  `union Result<T>(Success<T>, Failure)` in each Application. Return a `Success<T>` for the successful payload
  or a typed case of the local `closed record Failure`. Never wrap a failure in success, nest results or return
  `default(Result<T>)`. A missing optional projection can be a successful null only when absence is valid data.
  Use `Match` for both branches and `Map` or `Bind` for success-only composition. Preserve failures unchanged.
  Bind fixed codes to concrete cases. Keep HTTP and gRPC status mapping in the host.
- **Mediator pipeline.** Register application services, validators and scoped source-generated Mediator in
  `Add<App>Application`. Keep provider SDKs in adapters. Run request logging around sequential FluentValidation
  with a fresh context per validator. Use the typed `IResult<TResponse>` contract to return `Failure.Validation`
  before invoking the handler. For an invalid stream, yield one failure and stop. Return validation errors as
  safe property names and rule codes. Never throw `ValidationException` for Application validation, expose
  attempted values or convert cancellation and unexpected exceptions into business failures.
  Log one safe outcome per request or stream enumeration, with trace ID, message type, duration and optional
  domain code. Distinguish rejection, caller cancellation and failure. Never include request data, response
  data or exception contents in pipeline logs or spans. Preserve the response or exception on logging failure.
- **Hosts are thin.** Endpoints, pages, gRPC services, view models and jobs translate input, send one command or query,
  and map the outcome. `Program.cs` only composes registration and pipeline extensions.
- **Wire mapping at the edge.** Proto ↔ domain conversions live in a `partial class` of the generated message
  (`static Message From(T)`, `T ToDomain()`, `TryToDomain()`); invalid wire values become INVALID_ARGUMENT there.
- **Infrastructure layout.** Keep each service self-contained. The host calls `Add<App>Application` and
  `Add<App>Infrastructure` explicitly. Compose persistence, providers and caching in focused registration methods.
  HTTP handlers, request context and authorization policies belong to Api. Infrastructure must not reference a host.
  Use `Persistence/` for the context, `Configurations/`, `Converters/`, `Migrations/`, the database migrator, SQL,
  locks and unit of work. Put write adapters in `Repositories/`, read projections in `Readers/` and external
  providers in `Providers/` or their capability module. Create only the folders the service needs.
- **Transactions.** One local sealed `UnitOfWork` implements `IUnitOfWork`. Share execution between both steps.
  Only `TryExecuteAsync` can return `Refused`. Constrain `ExecuteAsync` to commitment or known conflicts at the
  type level. Keep factories on the concrete transaction steps. Preserve any final checks before commit.
  Use ReadCommitted by default, reject nesting, save the aggregate and any outbox events
  once, and distinguish `Committed` from `Refused`. A refusal rolls back all writes, including bulk SQL.
  Return typed conflicts only for expected version failures and recognized constraints for that operation.
  Propagate cancellation and unknown failures. Clean up the operation's tracked state without dropping unrelated
  changes. Keep exceptional intermediate saves within the same transaction and cover their rollback.
- **Database concurrency.** A successful child mutation must advance the root's `xmin`. A rejection or no-op must
  preserve it. Check tagged queries for an active transaction and a supported row-producing shape. Reject
  conflicting tags, scalar EXISTS, unsupported joins, multiple statements and existing locking clauses.
  Keep external network calls outside write transactions. Claim work in a short transaction with an expiring
  lease and accept completion only from the current unexpired owner. Preserve retry and idempotency semantics.
- **Persistence.** One `DbContext` owns the model; one entity configuration per file; every mapped property states
  `IsRequired(true)` or `IsRequired(false)` in its configuration; `snake_case` names through
  `UseSnakeCaseNamingConvention`; both are checked by model tests; enums stored with explicit numeric values; one
  current initial migration, regenerated with the model by `dotnet ef migrations add` and kept under the file and class
  names EF generates (timestamp prefix), never hand-edited except for documented `migrationBuilder.Sql` blocks.
  Queries and bulk changes go through EF Core (LINQ, `ExecuteUpdate`, `ExecuteDelete`). Row locks (`FOR UPDATE`,
  `FOR SHARE`, `SKIP LOCKED`) are LINQ queries marked with `TagWith` and completed by the one `RowLockInterceptor`
  (`DbCommandInterceptor`). Raw SQL is kept to the minimum, only for what EF Core cannot express (advisory locks,
  `ON CONFLICT`, session settings), and lives in `RawSql.cs`.
- **PostgreSQL JSON.** Map `jsonb` directly to typed CLR values. Let Npgsql serialize and deserialize them.
  Never store a JSON document as a CLR string or use an EF value converter to serialize it. For multiple payload
  shapes, declare `JsonPolymorphic` and `JsonDerivedType` on the mapped interface with explicit, stable discriminators.
  Use concrete types for single shapes. Configure `EnableDynamicJson` on the service's data sources for POCOs and
  `AllowOutOfOrderMetadataProperties` for polymorphic JSON. Verify each variant by saving and reloading it through
  EF Core on PostgreSQL with an empty change tracker.
- **Database connection.** One Npgsql connection string `ConnectionStrings:PostgreSQL` (environment
  `ConnectionStrings__PostgreSQL`) for every host and the migrator; no per-field database options. Helm assembles it
  from the database secrets. Validate database settings on startup. Require `Persistence:RootCertificatePem`
  and `SSL Mode=VerifyFull` outside Development and isolated Ci. A supplied PEM always enforces VerifyFull.
  Share parsing, trust configuration and JSON mappings between the application and the separate database migrator.
  Reuse one application data source per configuration. Keep migration timeouts separate.
- **Background work** runs in a Worker host on one Quartz.NET scheduler with a RAM job store. The Worker has no
  database, provider or Infrastructure access: each job calls the Api's internal maintenance gRPC service, and the Api
  sends the command. Commands are idempotent and claim their rows (`FOR UPDATE SKIP LOCKED`), so Api replicas are safe;
  the Worker runs one replica with the `Recreate` strategy.
- **Ports.** A host listens on one public HTTP port, the only one routed through Ingress, and one internal gRPC port
  that serves every gRPC service (maintenance, admin, integration) and is never exposed to the internet. Every gRPC
  call carries an Identity token checked by `[Authorize]` policies; no per-service ports.
- **Framework first.** Use the built-in ASP.NET Core, EF Core, Grpc and BCL feature before writing infrastructure:
  `[Authorize]` and policies, Request Timeouts, request size metadata, Output Caching, options binding and
  validation, `IExceptionHandler`, `Base64Url`, `HybridCache`. No side channels through `UserState` or
  `HttpContext.Items`, no reflection over attributes where endpoint metadata or options exist.
- **Errors over HTTP** are ProblemDetails (`AddProblemDetails`, a global `IExceptionHandler`) with a `code`
  extension; one edge extension turns both exceptions and result cases into the response. No per-endpoint
  helpers like `NotFound()` or hand-built `{ error = ... }` bodies.
- **SOLID.** One reason to change per type and file; extend with new types, not with flags and growing `switch`; no
  `NotSupportedException` stubs; constructor injection only; no static state or service locator.

### API and deployment

- **Host composition.** Program calls `builder.Add<App>Api()`, builds the host, calls `app.Use<App>Api()`,
  `app.Map<App>Endpoints()` and `RunAsync()`. Keep `public partial class Program` for host tests.
  Compose registrations in `Hosting/ApiExtensions.cs`. Group internal void extensions by responsibility.
  Keep options in Configuration, authentication schemes in Authentication and access policies in Authorization.
  Bind typed options once and validate them on start. Put each custom `IValidateOptions<T>` in its own options
  type as a nested `Validator`. Prefer DataAnnotations for simple constraints.
- **Transport.** Group routes and DTOs under `Endpoints/<Feature>`. Keep gRPC services and contracts under
  `Grpc/Services` and `Grpc/Contracts`. Bind typed IDs directly. Use `ToCommand`, `ToQuery` and `Response.From`
  when mapping is necessary. Send requests with `ISender` and propagate cancellation. Keep orchestration in
  Application. Keep persistence, `IMediator`, raw configuration and service location out of request handlers.
- **Failures.** Match application results at the edge. Map failures to ProblemDetails with a kebab-case code,
  traceId and safe validation fields. Preserve protocol-specific, HTML and signed responses. Use the global
  `IExceptionHandler` and a gRPC interceptor covering unary and streaming calls. Handle cancellation separately.
  Map gRPC failures to `RpcException` with `elwark-error-bin`, a SCREAMING_SNAKE_CASE code, traceId and at most
  16 fields. Distinguish stale writes (Aborted), unmet conditions (FailedPrecondition) and duplicates (AlreadyExists).
- **Access.** Deny by default. Declare anonymous access or authorization explicitly. Use ASP.NET Core authentication
  schemes, policies and handlers. Bind typed caller context from authenticated principals or features. Recheck
  mutable business conditions in Application. Validate distinct HTTP and gRPC ports through NetworkOptions.
  Before routing, admit only registered gRPC paths on the internal port. After routing, check GrpcMethodMetadata
  against the actual local port. Return 404 on the wrong port, including for probes.
- **Limits.** Configure TimeoutOptions, RateLimitOptions and RequestLimitOptions. Use ASP.NET Core request timeouts
  with a 30-second HTTP default and named policies. Preserve gRPC deadlines and streaming. Apply token buckets
  without queuing after trusted proxy handling and authentication. Partition by verified keys. Return 429 with
  Retry-After or ResourceExhausted. Bound Kestrel bodies, forms and gRPC messages. Limit probe concurrency separately
  and return 503 when saturated.
- **Observability.** LoggingRegistration configures Serilog for JSON on stdout in production and readable text in
  development. Emit one completion with ApplicationName, Environment, TraceId, RequestMethod, RoutePattern,
  StatusCode and ElapsedMilliseconds, plus method and status for gRPC. Exclude query strings, actual paths, caller
  addresses, secrets and raw exceptions. Use Debug for successful probes, Information for ordinary completions,
  denials and cancellations, Warning for limits and timeouts, Error for server errors and Fatal for startup failure.
  For the real entry point, emit a single safe Fatal event and exit with a nonzero code on startup failure.
  Keep HealthRegistration and CachedHealthCheck in Infrastructure. Validate HealthOptions for timeout and cache
  duration. Cache dependency checks with HybridCache. Short-circuit `/healthz` without dependencies and `/readyz`
  with ready-tagged checks. Return only Healthy or Unhealthy, with 503 on failure.
- **Database gate.** Only Cli runs `migrate`. Use a pre-install and pre-upgrade Helm Job with DDL credentials.
  Gate every Api replica on a Cli init container running `verify-database` with runtime credentials and SELECT
  on EF history. Pass the application role name via `Persistence__RuntimeRole` to the migration Job.
  The runtime role must have no write privileges on the history table. Before reporting migration
  success, verify the exact EF history even if an unchanged Deployment will reuse its existing pods.
  Require an exact match to the expected migration history without writing. Use the same order in
  Compose. Keep schema checks out of probes and Worker. Never reference Cli or Worker from Api.
- **Verification.** Keep isolated unit tests in Domain, Application, Infrastructure, Api, Worker and Cli test
  projects. They must run without Docker. Verify types, dependency boundaries and endpoint metadata with
  architecture tests. Keep Api.Tests free of references to other hosts. Check that Cli and Worker consume typed
  GUID identifiers from inner layers without declaring their own. Avoid source-text assertions.
  Put full DI and Mediator pipelines, WebApplicationFactory, Kestrel HTTP/gRPC, process tests and persistence
  scenarios in Integration.Tests under the relevant layer. Keep each host's configuration in its own output
  directory. A test that only needs the pipeline must not start a database.
- **CI triggers.** Run backend.yml for pull requests and pushes to master. Select affected components inside
  the workflow. Complete the required status even for docs-only changes. Account for deletions, renames,
  contracts, build inputs, analyzers, shared libraries, workflows, scripts and delivery files. When the base
  cannot be determined, run all applicable checks. Cancel stale PR runs. Run each affected component once.
- **Delivery.** Verify and publish on the same runner. Keep checkout credentials ephemeral. Give PRs read-only
  checks without publication credentials or cluster access. Only publish after successful checks on a trusted
  push to master with a configured registry. Serialize publication by service and SHA. Never transfer Docker
  archives between jobs. Never deploy from backend.yml.
- **Build.** Keep .NET analyzers at latest, enforce code style on build, treat warnings as errors and audit
  direct and transitive NuGet packages. Cache only the global package folder by OS, architecture, SDK and
  dependency inputs. Always restore. Run format with WHITESPACE and IMPORTS, then build Release once with
  -warnaserror and -p:EnforceCollectionEmptiness=true. Run the full Release tests once without rebuilding
  or restoring, in parallel with the three multi-stage Docker builds. Fail focused CI runs if their
  filter selects no tests. Keep BuildKit caches separate by
  service and role. Wait for both results, report timings and fail on either error. Keep bin and obj out
  of caches and image build inputs.
- **Helm.** Keep a standalone production chart with one values.yaml, no overlays or secret values. Use
  image.registry, image.tag and image.digests.api/worker/cli. Pin the complete digest set for a release.
  Preserve network restrictions during hooks. Install the migration policy before the migration Job.
  Use one migration Job with backoffLimit 0 and a 420-second deadline. Serialize changes to runtime grants.
  Roll out Api with zero unavailable pods. Use Recreate for the single Worker. Allow 60 seconds for shutdown.
  Use shared probe templates. Period, timeout and failure threshold are 2/3/60 for startup on /healthz,
  5/3/3 for readiness on /readyz and 15/3/4 for liveness on /healthz.
- **Smoke.** Lint and render Helm with representative values. Run the prebuilt SHA in Compose with
  --no-build --wait --wait-timeout 90. Poll readiness on both hosts every second with a three-second timeout.
  Verify authenticated Worker calls to Api within 30 seconds. On failure expose only bounded, sanitized
  diagnostics. Always remove the current Compose project and its own temporary volumes.
- **Publication.** Match local image IDs with all four Compose containers, including both Cli invocations.
  Only then authenticate and publish Api, Worker and Cli in parallel under one full commit SHA. Wait for
  all three registry manifest digests. Never substitute a current tag lookup for an accepted digest.
  Reject conflicting publications for the same SHA. Do not publish metadata for partial or failed pushes.
  Retain one release.json per successful publication for 90 days. Key the artifact by commit SHA, run ID and
  attempt. Protect all images referenced by available releases, the latest ten Helm revisions and the active
  revision. Include Cli even when no migration is running. Keep inventory read-only.
- **Production.** Only deploy.yml dispatched from master may deploy or roll back. Require DEPLOY_ENABLED=true,
  production approval and one non-cancelling concurrency group per service for both operations. Do not expose
  cluster credentials to backend.yml. Accept a full lowercase commit SHA for deploy or a positive Helm
  revision for rollback. Never rebuild or republish during delivery. Resolve only successful master pushes
  in this repository. Require the exact SHA, jobs, attempt, artifact ID, release.json and three pinned manifests.
  Use the release commit for the chart and the trusted master workflow for delivery logic. Require a
  fresh approval check in the current run attempt. Block unapproved environments and expired artifacts.
- **Rollback.** Require a successful historical revision, its original manifest and all three available images.
  Before changing the release, run the target Cli verify-database with runtime credentials in a short-lived
  Job. Fail closed on any mismatch. Never migrate, downgrade or change database grants during rollback.
  Helm upgrade uses --atomic --wait. Both operations use --timeout 8m and --history-max 10. Allow 35 minutes
  for the job, 1500 seconds for Helm and 1620 seconds for kubeconfig. Verify actual revision and host readiness,
  including after a failed upgrade. An automatic resource rollback never restores the earlier schema.

### C#

- Latest stable C# and .NET from `Directory.Build.props`; nullable enabled; Release builds with zero warnings. Use
  records, primary constructors and pattern matching. The single permitted result union is Application's
  `Result<T>`. Keep domain decisions, transaction outcomes and other distinct alternatives as `closed record`.
  Match the result itself, preserving exhaustive switches and the distinction between absent data and a failure.
- Extension members only at module boundaries: an outer layer extends a Domain or library type with an operation it
  needs often. Behavior of a type declared in the same project is a member of that type. Use generated members
  (`XxxId.TryParse`) instead of parallel helpers. No static helper classes: an operation on a type is its member or
  an extension member; a static class only hosts `extension` blocks, `[LoggerMessage]` methods or constants.
- Value objects and typed IDs travel as themselves. Their `.Value` is read only inside the type and in edge
  serializers (EF value converters, wire mapping, `RawSql` parameters); everywhere else pass, compare and log the
  value object, never the primitive it wraps.
- **Strings.** In backend sources and tests use only the `IsEmpty` and `IsNotEmpty` extensions for blank strings.
  They include null, empty and whitespace-only strings. Direct calls to `string.IsNullOrWhiteSpace` and
  `string.IsNullOrEmpty` are prohibited outside the extensions. Preserve exact length semantics for protocol
  and configuration values where whitespace must remain distinguishable from absence.
- **Collections.** Use the C# extension properties `IsEmpty` and `IsNotEmpty` on in-memory collections in
  backend sources and tests. Null and an empty sequence are empty. Do not enumerate a sequence twice.
  The ELW0001 analyzer checks parameterless `Any()` and size comparisons with zero. Keep predicate queries,
  IQueryable and EF expressions, exact sizes, native span checks and protocol-specific null semantics.
- **Interfaces declare, classes implement.** No default interface members, static interface methods with bodies or
  any other code in an interface. Shared behavior goes interface → abstract base class → concrete class.
- Store a method call's result in a local before using it in a switch expression or statement. This applies to
  synchronous and awaited calls. Write `var result = account.UpdateProfile(...);`, then a blank line and
  `return result switch { ... };`. Await into a local before branching. Never return an awaited call directly.
- A result factory belongs only to a concrete case carrying data and returns that case. Use `Create` for one
  construction path and named factories for distinct fixed values. Bind protocol codes inside the corresponding
  Application failure case. Pass only variable data at the call site. Exceptions stay one subclass
  per aggregate. Codes use the format of the protocol that carries them: `SCREAMING_SNAKE` in gRPC `ErrorDetail`
  (as published in Elwark.Contracts), `kebab-case` in HTTP ProblemDetails `code`; `DomainException.Code` is
  `nameof` of its factory and is mapped at the edge.
- A local collection is `var items = new List<Item>();` (with a comparer in the constructor when needed), never
  `List<Item> items = [];`. Collection expressions are for fields, properties, arguments and return values.
- Logging: `ILogger<T>` injected as the **last** constructor parameter (new dependencies go above it);
  `[LoggerMessage]` with safe structured fields. Pass exceptions only where their contents are safe.
  Never use static loggers or log secrets or personal data.
- Validate untrusted input once at the boundary; inside, trust non-nullable contracts and do not repeat guards.
- Format LINQ vertically, one operator per line. Parameter and argument lists stay on one line up to 120 characters,
  otherwise one per line with `(` ending the first line and `)` on its own line. Lines ≤ 120 characters. `using
  System.*` first. A handler's parameter is named `command` or `query` after its request type; handlers read
  `command.X`/`query.X` directly and never deconstruct it.
- **Caching:** every cache is `HybridCache`, registered once per host through the repository's
  `Add<App>HybridCache` (clock from `TimeProvider`, no L2 by default); no `IMemoryCache`, `AddMemoryCache`,
  `IDistributedCache` or hand-rolled caches (dictionaries or fields holding a value with an expiry). Cached values
  are immutable, serializable records with immutable collections; keys are named constants, hashed when unbounded;
  expiry comes from `HybridCacheEntryOptions`; the caller's token is never passed to `GetOrCreateAsync` — await it
  with `WaitAsync(ct)`.
- Central package versions in `Directory.Packages.props`; check `dotnet list package --vulnerable
  --include-transitive` after any package change. No NuGet lock files: `RestorePackagesWithLockFile` stays off,
  `packages.lock.json` is ignored by git and never committed.

### Tests

- **Test database.** Use one `Integration.Tests` project, one PostgreSQL 18 Testcontainer and one application
  database per backend test run. A single xUnit collection owns `PostgresFixture`. Run the built Cli in
  its own output directory with `migrate` under the DDL role, then `verify-database` as the application role.
  Stop setup on any failure. Do not use database clones, per-case databases, EnsureCreated, direct EF migration
  calls or hand-written table creation to prepare tests.
- **Isolation.** Serialize database cases. Before each, reset the ephemeral database with
  `TRUNCATE ... RESTART IDENTITY`, keeping EF history and restoring the initial seeds and sequences.
  Keep admin credentials inside the fixture. Use runtime permissions in application scenarios. Dispose clients,
  stop background work and undo schema or grant changes even on failure. Keep concurrent connections within
  race tests. Run unrelated collections in parallel.
- **Model and persistence.** Keep one offline ModelArchitectureTests suite in Infrastructure.Tests. Check
  relational names, typed jsonb, enum storage, constraints and the single HasPendingModelChanges comparison
  there. Test adapters against real PostgreSQL in Integration.Tests. Reload every JSON variant after clearing
  the change tracker or using a fresh context. Keep meaningful constraints, ownership, query counts, races,
  locks, transaction rollback and atomicity checks. Never mock EF or assert generated SQL text.
- **Migration coverage.** Fixture initialization proves migration of an empty database. Exercise missing and
  unknown history entries through the real Cli, verify runtime cannot change history and ensure a second
  migration preserves user data. Do not duplicate the happy path with schema creation tests.

- Test each business rule at its owner. For value objects, run the full validation matrix once and check
  success and rejection at each public entry point. Skip tests of external libraries, trivial properties,
  generated members, standard record equality and default serialization. Keep custom wire formats and mappings.
- Application.Tests checks message and handler shape, the single result union, its two cases and inward
  dependencies. Call Handle directly for outcomes and side effects. One ValidationBehavior suite covers no
  validator, success, aggregated errors, cancellation and short-circuiting invalid commands and queries.
  In Integration.Tests use ISender.Send and real registration to check meaningful invalid requests return
  failure without exceptions or handler effects. Cover both branches of composition and failure propagation.
- Use NSubstitute only where a simple substitute reduces test code. Keep stateful fakes for state changes and
  transactions. Prefer FakeTimeProvider and NullLogger unless logging itself is under test. Declare package
  versions centrally and reference them only from consumers. Audit direct and transitive dependencies.
- xUnit; unit tests per layer, integration tests on real PostgreSQL through Testcontainers; hosts tested through
  `WebApplicationFactory` or headless UI.
- Names `Method_Scenario_ExpectedBehavior`; Arrange/Act/Assert; one act; no logic; no magic values; never a custom
  display name. Delete empty tests and tests that assert nothing.
- A behavior change ships with the test that proves it; a refactor keeps existing expectations unchanged.
- Domain tests reference only their own Domain project. Keep the same architecture checks for inward dependencies,
  sealed roots, private state, result factories only on cases carrying data, and exceptions.
  Exercise invariants and unchanged state on rejection in unit tests. Use integration tests for persistence,
  concurrency, transport and host wiring.
  Do not repeat the entire domain case matrix through each outer layer.
- Keep equivalent Infrastructure architecture tests for layer boundaries, repository and reader roles, a single
  sealed unit of work and closed operation outcomes. Use PostgreSQL integration tests for commits, refusals,
  constraints, concurrency, locks, migrations and typed JSON where present. Reuse fixtures and CI jobs.
  Test behavior and dependencies without asserting file names or duplicating the full domain test matrix.

## Working rules

This section is identical in every Elwark repository.

- **Code style in every language:** no comments of any kind in code you write or change (`//`, `/* */`, `///`,
  `@* *@`, `<!-- -->`, CSS/JS comments); keep comments you did not write. A `return` on its own line after other
  statements gets one blank line above it, except as the first statement of a block, the body of a brace-less
  `if`/`else`/loop, a `case` statement or a one-line guard.
- **Owner:** the owner's newest instruction wins. Unclear or conflicting requirement: ask, never guess. Reply to the
  owner only in Russian, one question at a time; identifiers, paths and commands stay as they are.
- **Git:** without a direct instruction from the owner never create branches or worktrees, commit, push, stash or
  change the index. Restore a file with `git show HEAD:path > path`. Never create a nested repository.
- **Commands:** run every command plainly with `timeout <seconds>` (`timeout 900 dotnet test <solution>`), without
  environment prefixes or redirected home folders. No `sed -i`; no backup or stray files. If a tool cannot write where
  it needs, stop and ask.
- **Secrets** never go into sources, docs, images or logs.
- **Delegation:** the session model orchestrates and does not write code. Implementation goes to the model one tier
  below the orchestrator, review to the orchestrator's tier, a critical review (authentication, migrations, deleting
  user data) one tier above. Tiers: Fable → Opus → Sonnet → Haiku. At most three code-writing agents at once, each in
  its own copy; results merge with `git merge-file`. Every brief repeats this section and the engineering standard.
- **Done** means: Release build with zero warnings, all affected test suites green, the diff checked against these
  rules, and a short Russian report of what changed, what was run and what is not done.

## Project specifics

- **State now:** the .NET service skeleton (L1) is in place and the old React/Vite cabinet is gone. `Billing.Cli` and
  the standard delivery pipeline are a separate task, Billing-009 in the plan; until then the Api host applies
  migrations with `--migrate-database`.
- **Plan:** [docs/PLAN.md](docs/PLAN.md) holds the boundaries, owner decisions, target layout, data model, payment
  scenarios and stages L0–L7; create each part only in the stage that owns it. Cross-repository order:
  [ROADMAP.md](../Elwark.Folio/docs/tasks/ROADMAP.md).
- **Target:** `Elwark.Billing.slnx` with `src/Billing.{Domain,Application,Infrastructure,Api,Worker}`, tests
  under `tests/`, `global.json` SDK `11.0.100`:

```sh
timeout 600 dotnet build Elwark.Billing.slnx -c Release
timeout 900 dotnet test Elwark.Billing.slnx
```

- **Roles:** `billing.admin` and `billing.viewer` come from the Identity token; no role tables and no own audit.
- **Payments in tests and staging** go through `FakeProvider`; it is enabled by configuration in Development and
  staging, and the service refuses to start with it enabled in Production. Tests never call a real provider; provider
  credentials come only from the environment.
- **Contracts:** Billing protos live in `../Elwark.Contracts` under `proto/elwark/billing/`; the `contracts/` submodule
  is pinned to a release tag `vX.Y.Z` and bumped in a separate change. `AccountId` is an `int64` in
  `elwark.common.v1.AccountId`.
- **Crypto profile:** ES384 for Identity tokens, AES-256-GCM for stored secrets, TLS 1.3, OpenSSL 3.5 or newer in
  images: [CRYPTO-PROFILE.md](../Elwark.Contracts/docs/CRYPTO-PROFILE.md).
