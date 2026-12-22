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
- **Value objects and typed IDs.** Every validated value is an immutable value object; every identifier is a strongly
  typed ID (`Meziantou.Framework.StronglyTypedId`). Raw `string`, `Guid` or `long` never cross a domain boundary. New
  GUIDs are UUIDv7 from the injected clock; time comes from the injected `TimeProvider` through its `clock.UtcNow` and
  `clock.NewGuid()` extensions; `GetUtcNow()` is called only inside them.
- **One aggregate per transaction.** A command loads the aggregate, calls its methods and saves it. The root carries
  the concurrency token. Domain events and an outbox exist only in a service whose events have a consumer in another
  service (today Identity and Billing): there the root raises them and persistence writes them to the outbox in the
  same transaction; a service without such a consumer raises no domain events and has no outbox.
- **Locking.** The root's `xmin` row version is always the concurrency token. A command whose invariant depends on
  child rows under contention (seats, one active item per key) loads the root `FOR UPDATE`; other aggregates it only
  reads are taken `FOR SHARE` without tracking; advisory locks (`AdvisoryLockKey`) only serialize first creation by a
  natural key. Lock order is fixed per repository and documented next to `AdvisoryLockKey`.
- **Outcomes, not exceptions, for expected cases.** Not found, conflict, stale revision, already done, forbidden are
  values of a closed union returned by the handler. `DomainException` (closed, with a stable `Code`; one subclass per
  aggregate) is only for broken invariants.
- **Ports in Application, adapters in Infrastructure.** Four kinds, no other port suffixes (`Store`, `Transaction`):
  `I{Root}Repository` per aggregate root and `I{Name}Repository` for every other write (rows without invariants, bulk
  `ExecuteUpdate`/`ExecuteDelete`); one `IUnitOfWork` runs a command's step in a transaction and commits the root with
  its events, if any; `I*Reader` for read models; ports to external systems are named by capability (`*Signer`,
  `*Verifier`, `*Storage`). The adapter, not the port, picks the lock. Interfaces are small and shaped by the caller.
- **CQRS through source-generated Mediator.** One folder per scenario; the `*Command`/`*Query` record and its handler
  live in one file, the validator (if any) and the result union next to it in the same folder; validation by
  FluentValidation behaviors. Handlers call ports directly, never `ISender` from a handler. Reads are `AsNoTracking`
  projections and never load an aggregate.
- **Hosts are thin.** Endpoints, pages, gRPC services, view models and jobs translate input, send one command or query,
  and map the outcome. `Program.cs` only composes registration and pipeline extensions.
- **Wire mapping at the edge.** Proto ↔ domain conversions live in a `partial class` of the generated message
  (`static Message From(T)`, `T ToDomain()`, `TryToDomain()`); invalid wire values become INVALID_ARGUMENT there.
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
  from the database secrets.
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
  extension; one edge extension turns both exceptions and result-union cases into the response. No per-endpoint
  helpers like `NotFound()` or hand-built `{ error = ... }` bodies.
- **SOLID.** One reason to change per type and file; extend with new types, not with flags and growing `switch`; no
  `NotSupportedException` stubs; constructor injection only; no static state or service locator.

### C#

- Latest stable C# and .NET from `Directory.Build.props`; nullable enabled; Release builds with zero warnings. Use
  records, primary constructors, pattern matching, unions and `closed` hierarchies for closed sets of outcomes.
- Extension members only at module boundaries: an outer layer extends a Domain or library type with an operation it
  needs often. Behavior of a type declared in the same project is a member of that type. Use generated members
  (`XxxId.TryParse`) instead of parallel helpers. No static helper classes: an operation on a type is its member or
  an extension member; a static class only hosts `extension` blocks, `[LoggerMessage]` methods or constants.
- Value objects and typed IDs travel as themselves. Their `.Value` is read only inside the type and in edge
  serializers (EF value converters, wire mapping, `RawSql` parameters); everywhere else pass, compare and log the
  value object, never the primitive it wraps.
- **Interfaces declare, classes implement.** No default interface members, static interface methods with bodies or
  any other code in an interface. Shared behavior goes interface → abstract base class → concrete class.
- Await into a local before branching on it: `var result = await unitOfWork.TryExecuteAsync(...);`, then
  `return result switch { ... };`; never `switch` or `return` directly on an awaited call.
- A result or failure union is one closed type with nested `sealed record` cases and static factories that
  carry the code (`Failure.AccountNotFound()`); no separate code-constant classes. Exceptions stay one subclass
  per aggregate. Codes use the format of the protocol that carries them: `SCREAMING_SNAKE` in gRPC `ErrorDetail`
  (as published in Elwark.Contracts), `kebab-case` in HTTP ProblemDetails `code`; `DomainException.Code` is
  `nameof` of its factory and is mapped at the edge.
- A local collection is `var items = new List<Item>();` (with a comparer in the constructor when needed), never
  `List<Item> items = [];`. Collection expressions are for fields, properties, arguments and return values.
- Logging: `ILogger<T>` injected as the **last** constructor parameter (new dependencies go above it);
  `[LoggerMessage]` with the exception passed; never static loggers, never secrets or personal data in logs.
- Validate untrusted input once at the boundary; inside, trust non-nullable contracts and do not repeat guards.
- Format LINQ vertically, one operator per line. Parameter and argument lists stay on one line up to 120 characters,
  otherwise one per line with `(` ending the first line and `)` on its own line. Lines ≤ 120 characters. `using
  System.*` first. A handler's parameter is named `command` or `query` after its request type; handlers read
  `command.X`/`query.X` directly and never deconstruct it.
- Central package versions in `Directory.Packages.props`; check `dotnet list package --vulnerable
  --include-transitive` after any package change. No NuGet lock files: `RestorePackagesWithLockFile` stays off,
  `packages.lock.json` is ignored by git and never committed.

### Tests

- xUnit; unit tests per layer, integration tests on real PostgreSQL through Testcontainers; hosts tested through
  `WebApplicationFactory` or headless UI.
- Names `Method_Scenario_ExpectedBehavior`; Arrange/Act/Assert; one act; no logic; no magic values; never a custom
  display name. Delete empty tests and tests that assert nothing.
- A behavior change ships with the test that proves it; a refactor keeps existing expectations unchanged.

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

- **State now:** the repository holds only the old React/Vite cabinet (`src/`, `package.json`, `Dockerfile`,
  `nginx.conf`, `.github/workflows/deploy.yml`) and the `contracts/` submodule. The .NET service does not exist yet;
  the old cabinet is removed when the service skeleton lands. Do not extend the old cabinet or mistake it for the
  service.
- **Plan:** [docs/PLAN.md](docs/PLAN.md) holds the boundaries, owner decisions, target layout, data model, payment
  scenarios and stages L0–L7; create each part only in the stage that owns it. Cross-repository order:
  [ROADMAP.md](../Elwark.Folio/docs/tasks/ROADMAP.md).
- **Target:** `Elwark.Billing.slnx` with `src/Billing.{Domain,Application,Infrastructure,Api}` (and `Billing.Worker`
  if the plan separates it), tests under `tests/`, `global.json` SDK `11.0.100`. Commands once it exists:

```sh
timeout 600 dotnet build Elwark.Billing.slnx -c Release
timeout 900 dotnet test Elwark.Billing.slnx
```

- **Roles:** `billing.admin` and `billing.viewer` come from the Identity token; no role tables and no own audit.
- **Payments in tests and staging** go through `FakeProvider`; it is enabled by configuration in Development and
  staging, and the service refuses to start with it enabled in Production. Tests never call a real provider; provider
  credentials come only from the environment.
- **Contracts:** Billing protos live in `../Elwark.Contracts` under `proto/elwark/billing/`; the `contracts/` submodule
  is pinned to a release tag `vX.Y.Z` and bumped in a separate change. `AccountId` is a decimal string on the wire.
- **Crypto profile:** ES384 for Identity tokens, AES-256-GCM for stored secrets, TLS 1.3, OpenSSL 3.5 or newer in
  images: [CRYPTO-PROFILE.md](../Elwark.Contracts/docs/CRYPTO-PROFILE.md).
