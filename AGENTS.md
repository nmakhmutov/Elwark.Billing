# Elwark Billing

The [workspace v1 format policy](../AGENTS.md#собственные-форматы-до-выпуска) is mandatory and takes precedence over
local rules.

Central payments service for all Elwark products (Folio, Fit and later ones): offers, checkout, provider webhooks,
orders, receipts, reliable delivery of purchase events to products. Target platform: net11.0, SDK 11.0.100.

Read before any work: [../ELWARK-MIGRATION.md](../ELWARK-MIGRATION.md) (order M00-M12 and agreed boundaries; it wins over
any local document; Billing is step M09B), then the local plan [docs/PLAN.md](docs/PLAN.md) (stages L0-L7). Docs are
written in Russian. Start implementation only on an explicit owner command such as "execute L1" (section 0 of
`../ELWARK-MIGRATION.md`) and stop at the boundary of the requested stage; do not move to the next stage or M-step
without a new command.

Until L1 the repository contains an unrelated old React/Vite frontend (`src/`, `package.json`, `Dockerfile`,
`nginx.conf` and similar) that L1 removes. Do not edit or build it, and do not mistake it for the service.

A folder's language rules (test names, logging, formatting) take precedence over global or user-level instructions such
as `~/.claude/CLAUDE.md` or `~/.codex/AGENTS.md`.

## DDD and SOLID (mandatory, highest priority)

Every change follows these rules. They override any other section of this file and any older document. A change that
breaks them is not done, whatever its tests say; reviewers reject it.

### DDD

- **Aggregates own their invariants.** Model the domain as aggregates with explicit boundaries. Each aggregate has one
  root; child entities are reachable and changeable only through root methods. Handlers, stores and jobs never mutate a
  child entity directly, never write child tables through their own `DbSet`, and never set revisions, timestamps or
  state flags by hand.
- **Rich model, not data bags.** Behavior lives on the entity or value object that owns the data. Setters are private;
  state changes go through intention-revealing methods (`ChangeStatus`, `AddContact`, `Revoke`) that validate input
  and reject invalid default values before mutating anything.
- **Value objects and typed IDs.** Every distinct validated value is an immutable value object; every identifier is a
  strongly typed ID. Raw `string`, `Guid` or `long` never cross a domain boundary.
- **One aggregate per transaction.** A command loads the aggregate it changes, calls its methods and saves it. Changing
  two aggregates in one transaction needs a stated reason and runs under the existing lock/transaction guard.
- **Concurrency on the root.** The root carries the concurrency token (`xmin` row version); children have none. Any
  change to the aggregate marks the root changed.
- **Domain errors.** Aggregate-specific exceptions derive from the abstract `DomainException` and carry a stable
  `Code`. Expected outcomes (not found, stale revision, already done) are return values, not exceptions used for flow.
- **Pure domain.** The Domain project references no ASP.NET Core, EF Core, Protobuf, Mediator, gRPC or external SDK.
  Repository (`I*Store`) and other port interfaces live in Application, never in Domain.
- **Reads are not aggregates.** Queries and read models use `AsNoTracking` projections and never load an aggregate to
  return data; an entity loaded with `AsNoTracking` is never mutated.

### SOLID

- **S:** one reason to change per class, handler and file. One command or query per handler; one entity configuration
  per file; one top-level domain type per file.
- **O:** extend through new types and composition (new handler, new strategy, new value object), not by growing
  `switch` blocks or flags in existing classes.
- **L:** a subtype or implementation honours the full contract of its base or interface; no `NotSupportedException`
  stubs.
- **I:** small cohesive interfaces shaped by the caller (`I*Store`, `I*Reader`, provider ports); no god repositories.
- **D:** Application defines ports, Infrastructure implements them; dependencies point only inward
  (Api/Worker → Infrastructure → Application → Domain). Constructor injection only; no service locator, no static
  state, `ILogger<T>` last.

### Patterns and practices

- CQRS through source-generated Mediator: `*Command`/`*Query` with the handler in the same file; validation through
  FluentValidation pipeline behaviors.
- Repository per aggregate root; unit of work is the `DbContext` inside the transaction guard.
- Prefer modern C# (the project's C# version): records and record structs for values, primary constructors,
  collection expressions, pattern matching, `extension(...)` members instead of static helpers, unions or closed
  hierarchies for closed sets of outcomes.
- DRY only for genuinely shared rules; KISS over speculative abstraction; YAGNI.

## Layout (target, created in L1 and later)

| Path | What |
|---|---|
| `Elwark.Billing.slnx` | Solution |
| `global.json` | SDK 11.0.100, `rollForward: disable` |
| `Directory.Packages.props` | Central package versions (EF Core, Npgsql, Grpc.Tools) |
| `src/Billing.Api` | Host: gRPC services, provider webhooks, FakeProvider checkout pages, health |
| `src/Billing.Worker` | Background jobs (outbox delivery, webhook retries) if separated from Api |
| `tests/Billing.Api.Tests` | API tests with PostgreSQL (Testcontainers) |
| `contracts/` | Submodule `Elwark.Contracts` pinned to a tag; added by the owner |
| `Dockerfile`, `.github/workflows/billing.yml` | Container image and CI (hosting provider deferred to O1) |
| `docs/PLAN.md` | The plan |

Create each item only in the stage that owns it.

## Boundaries

- Roles `billing.admin` and `billing.viewer` come from the Identity token; no role tables, no own audit (Backoffice
  audits administrative actions).
- No own legal documents: link to Identity `/legal/terms` and `/legal/privacy`.
- `FakeProvider` is enabled by configuration in Development and staging; the application must fail to start if it is
  enabled in Production.
- Provider credentials come from the environment.

## SDK, build, test

- Every command, of any kind (build, test, git read, scripts), runs with a timeout:

```sh
timeout 600 dotnet build Elwark.Billing.slnx
timeout 900 dotnet test Elwark.Billing.slnx
timeout 600 dotnet test tests/Billing.Api.Tests --filter <Name>
```

- Docker must be running: integration tests use Testcontainers with PostgreSQL. Tests never call real payment
  providers; they use FakeProvider.
- There is no `tools/run_with_timeout.py`; use plain `timeout`.

## Contracts

All `.proto` live only in `../Elwark.Contracts` (`proto/elwark/billing/...`). Billing consumes them through the
submodule `contracts/` pinned to a published tag `vX.Y.Z`; code is generated at build time (Grpc.Tools), generated
files are not committed, and the build never runs `git submodule update --remote`. A local `../Elwark.Contracts` path
is allowed only for a prototype before the tag exists; a stage is accepted only on the tag. A new shared RPC goes into
Contracts first (schema, review, release), then is implemented here, then the pin is updated in a separate PR.

## Backend architecture

- **Domain and ports:** `Billing.Domain` references no payment-provider or other external SDK. Repositories and ports:
  `I*Store`, `I*Reader` and payment provider ports live in `Billing.Application`, implemented in
  `Billing.Infrastructure`. `Billing.Worker` follows the same layering as `Billing.Api`.
- **Shared code and simplicity:** Extract shared validation extensions and query/mapping helpers instead of
  duplicating them across handlers or stores. Prefer direct code, flat control flow, small cohesive types; no deep
  inheritance hierarchies or generic frameworks.
- **Host:** `Program.cs` holds only startup and composition; web, auth, persistence and middleware setup go into
  registration and pipeline extensions. The worker is `Billing.Worker`; application ports include payment provider
  ports.
- **Mediator and validation:** Register `Mediator.SourceGenerator` (`AddMediator`, `ServiceLifetime.Scoped`) and
  FluentValidation validators in `Billing.Application`; no Mediator handlers or package references in
  `Billing.Infrastructure`. Operations are `*Command` (`ICommand`/`ICommand<T>`) or `*Query` (`IQuery`/`IQuery<T>`)
  with the `*CommandHandler`/`*QueryHandler` in the same file. Handlers call repositories and ports directly;
  `IMediator` from a handler needs a rare, clearly justified case. Validate with `AbstractValidator<T>` through
  `ValidationBehavior<,>`; `RequestLoggingBehavior<,>` logs only safe metadata (request type, correlation ID, outcome,
  elapsed ms, domain error code; never secrets or PII).
- **Logging:** `Serilog.AspNetCore` at the host (`UseSerilog`, enriched with `ApplicationName`, configured from
  `IConfiguration`). Inject `ILogger<T>` (`Microsoft.Extensions.Logging`) as the last constructor parameter, primary
  constructors included; new dependencies go above it. Prefer `[LoggerMessage]` for structured hot paths. Never use
  static `Log.ForContext<T>()` or `Log.Information(...)`. Tests pass `NullLogger<T>.Instance`.
- **PostgreSQL and EF Core:** One `BillingDbContext` (`Npgsql.EntityFrameworkCore.PostgreSQL`,
  `EFCore.NamingConventions` `snake_case`); entity configurations in `EntityConfigurations` (or
  `Persistence/Configurations`). Explicit `HasColumnName` in `snake_case` on persisted properties, except
  provider-managed `xmin` row versions, which use only `IsRowVersion()`. Persisted enums are numeric with explicit
  stable values. Domain invariants are enforced in code; the target model has no `CHECK` constraints. Preserve
  nullability, keys, indexes, `xmin` and transaction guards. Keep one current initial EF migration and matching model
  snapshot for new, empty databases; never automatically delete an existing database. Raw SQL that EF Core cannot
  express stays in a dedicated `RawSql` file.

## C# 15

- Use the stable C# 15 language version (`net11.0`, `LangVersion` `15.0`, nullable reference types enabled; no
  preview-only features) and actively use its features, including earlier ones, where they make new or changed code
  clearer, safer or simpler. Preserve type safety, nullability contracts, API behavior and EF Core, serialization or
  source-generator requirements. Keep unrelated code out of syntax-only rewrites.
- Evaluate collection expression arguments, extension indexers, labeled `break`/`continue` and `extension(...)` blocks
  (where nullability analysis supports the contract).

- See [C# 15 features](https://learn.microsoft.com/dotnet/csharp/whats-new/csharp-15).

## C# rules

- Validate required values at the boundary that receives untrusted input; inside that flow honor non-nullable
  contracts and do not repeat null guards, but keep checks for meaningful absence, invalid input and domain
  invariants.
- `Meziantou.Framework.StronglyTypedId<T>` for scalar identifiers: enable the System.Text.Json converter, disable the
  MongoDB and Newtonsoft.Json converters, `GenerateToStringAsRecord = false`. UUIDv7 for new GUID entity IDs.
  `AccountId` is a typed ID over a positive `long` / PostgreSQL `bigint`, a decimal string on the wire in gRPC
  contracts.
- One top-level Domain type per file, named after the type. Group Domain types by aggregate (entities, value objects,
  identifiers, enums, exceptions together); genuinely shared types stay at the Domain root.
- Name value-type emptiness checks `IsEmpty`. Use the `IsEmpty`/`IsNotEmpty` extension properties for whitespace-aware
  string checks; `string.IsNullOrWhiteSpace` only inside `StringExtensions`.
- Prefer extension members to static helper calls, for library APIs and new code: `value.ToTimestamp()`,
  `timestamp.ToDateTimeOffset()`, `timeSpan.ToDuration()` instead of `Timestamp.FromDateTimeOffset(...)`,
  `Timestamp.FromDateTime(...)`, `Duration.FromTimeSpan(...)`. A new helper is an `extension(...)` member of the type
  it works on, never a static utility method.
- Extension members serve module boundaries: an outer layer (Application, Infrastructure, Api, Worker) extends a
  Domain or library type with an operation it needs often. Behavior a type needs inside its own project belongs on
  the type itself (instance or static member), never in an extension declared in the same project. Use the generated
  members of strongly typed IDs (`XxxId.TryParse`) instead of parallel parse helpers.
- A local collection variable is declared with `var` and an explicit constructor: `var items = new List<Item>();`,
  `var ids = new HashSet<string>(StringComparer.Ordinal);`, never `List<Item> items = [];`. Collection expressions
  stay for fields, properties, arguments and return values, where the target type is already stated.
- Proto/domain conversions live only in a `partial class` of the generated message
  (`Contracts/<Package>/<Message>.cs`, generated namespace): `static Message From(DomainType value)`, `DomainType
  ToDomain()`, `TryToDomain()` for a nullable parse. No inline `new Message { ... }` mapping, `ToWire` or parse
  helpers, no helper classes elsewhere; invalid wire values throw the project's INVALID_ARGUMENT validation error from
  `ToDomain()`. Each message is generated in exactly one project, so its partial exists once. Exceptions: a static
  null-safe `ToDomain(Message? value)` in the same partial for an optional nested field, and proto enum conversions as
  `extension(...)` members of a static class (an enum cannot be partial).
- Separate adjacent property declarations and adjacent methods in interfaces with one blank line.
- Format LINQ and EF Core queries vertically, each `.Operator(...)` on its own indented line from the query source. In
  boolean conditions keep a single short LINQ predicate on one line; a wrapped condition has one condition per line
  with `&&` or `||` starting each continuation line.
- Parameter and argument lists (calls, `new`, declarations, constructors including primary, `record`) stay on one line
  within 120 characters; otherwise one item per line, `(` ends the opening line, `)` on its own line aligned with the
  statement (a single-argument call with a multi-line lambda may keep the lambda opening on the same line).
- Formatting follows `.editorconfig`. Group project items by responsibility consistently across the solution.
- Test names are `Method_Scenario_ExpectedBehavior` in PascalCase (`Add_TwoNumbers_ReturnsSumOfNumbers`). A
  `[Theory]`/`[TestCase]` method follows the same shape; never set `TestName` or a custom display name.

## Shared rules

### Authority

- The owner's newest instruction overrides older documents. Owner decisions are logged in `../ELWARK-MIGRATION.md`
  (section 7) and reflected in the local plan.
- If a requirement is unclear or contradicts another, ask; never guess.
- The work queue is the local L-plan (docs/PLAN.md) and the M-steps of `../ELWARK-MIGRATION.md`. After a task, add the
  log entry described in section 7 of that file and report to the owner.

### Git

Without a direct instruction from the owner, never:

- create branches or worktrees (`git branch`, `git switch -c`, `git checkout -b`, `git worktree`);
- commit (`git commit`, including `--amend`, merge and revert commits);
- push (`git push` in any form).

Publishing a Contracts tag and `git submodule add` change the index or remote: the agent prepares the exact commands
(and the `.gitmodules` content) and stops; the owner runs them, after which the agent continues. Work in the current
branch as uncommitted changes; the owner commits and pushes. Do not alter the index or history. The repository already
exists; never run a nested `git init`.

### Communication

- Reply to the owner only in Russian, without mixed English prose. UI labels go in «ёлочки»; identifiers, paths and
  commands stay as they are. Briefs to subagents may be in English.
- Ask the owner one question at a time.
- Before each stage, say briefly what will be done; after it, run the relevant test suites and report.
- Do not call usage tools, measure usage or report percentages; no automatic pause at a threshold.

### Delegation and models

- All implementation and review runs through subagents. The session model orchestrates: it plans, briefs, merges
  results and talks to the owner; it does not write the code itself.
- Implementation and tests go to the model one tier **below** the orchestrator. Review goes to a model of the
  orchestrator's tier. Only for a truly critical change (authentication, data migrations, deleting user data) may the
  review go one tier **above**; not for routine work.
- Tiers, highest first. Claude: Fable -> Opus -> Sonnet -> Haiku. Codex: Astra -> Sol -> Terra.
- At most three code-writing agents at a time (documentation and analysis agents do not count). One agent implements
  and tests; a different, independent agent reviews.
- Repeat the mandatory rules of this file in every brief, including the model tier rule for any nested delegation.
- Parallel agents work in non-overlapping areas, each in its own temporary copy of the repository for builds and
  tests; a shared file belongs to one agent until handed over. Results return as diffs merged with a three-way `git
  merge-file` (base -> copy -> main); resolve conflicts by hand.
- An agent's report, in Russian: changed files, what changed, commands and results, what is not done.

### Code (all languages)

- Never add comments to code you write or change, tests included (`//`, `/* */`, `///`, `@* *@`, `<!-- -->`, CSS/JS
  comments). Keep existing comments you did not write. Check the diff before reporting.
- A `return` on its own line that follows other statements in its block gets one blank line above it. Exceptions: it
  is the first statement of the block, the body of a brace-less `if`/`else`/loop, a `case`/`default` statement, or a
  one-line guard `if (x) return y;`.
- Tests: Arrange/Act/Assert, one act per test, no logic, no magic values. Delete empty tests and tests that assert
  nothing. Test names and other language conventions follow this file's language section.
- Every test run has a timeout. Verify the affected behavior; do not rerun finished suites without a reason.
- Run `dotnet` plainly, exactly as the commands in this file: `timeout <seconds> dotnet <command> <path>`. Nothing
  else: no environment prefixes, no `HOME`, `DOTNET_CLI_HOME`, `NUGET_PACKAGES` or other `DOTNET_*`/`NUGET_*`
  variables, no extra setup commands. If `dotnet` cannot write to the home directory (a sandbox), stop and ask the
  owner to allow it; never redirect it. A `deviceid` file or a `.nuget/`, `.local/` or `Library/` folder inside a
  repository means this rule was broken: delete it, never commit it. Commands quoted in acceptance logs and reports
  are history: never copy their flags or variables.
- Do not copy the whole project without a concrete need. Secrets never go into sources or docs.

