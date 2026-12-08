# Elwark Billing

The [workspace v1 format policy](../AGENTS.md#собственные-форматы-до-выпуска) is mandatory and takes precedence over local rules.

Central payments service for all Elwark products (Folio, Fit and later ones): offers, checkout, provider webhooks,
orders, receipts, reliable delivery of purchase events to products. Target platform: net11.0, SDK 11.0.100.

Read before any work: [../ELWARK-MIGRATION.md](../ELWARK-MIGRATION.md) (cross-project order M00-M12 and agreed
boundaries; it wins over any local document; Billing is step M09B), then the local plan [docs/PLAN.md](docs/PLAN.md)
(stages L0-L7). Docs are written in Russian. Start implementation only on an explicit owner command such as "execute L1"
(see section 0 of `../ELWARK-MIGRATION.md`) and stop at the boundary of the requested stage; do not move to the next
stage or M-step without a new command.

Until L1 the repository contains an unrelated old React/Vite frontend (`src/`, `package.json`, `Dockerfile`,
`nginx.conf` and similar) that L1 removes. Do not edit or build it, and do not mistake it for the service.

A folder's language rules (test names, logging, formatting) take precedence over global or user-level instructions
such as `~/.claude/CLAUDE.md` or `~/.codex/AGENTS.md`.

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
- Billing stores no secrets in sources or docs; provider credentials come from the environment.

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
files are not committed, build never runs `git submodule update --remote`. A local `../Elwark.Contracts` path is allowed
only for a prototype before the tag exists; a stage is accepted only on the tag. A new shared RPC is added in
Contracts first (schema, review, release), then implemented here, then the pin is updated in a separate PR.

## Backend architecture

- **DDD:** Model the domain around aggregates with explicit boundaries, rich entities, immutable value objects,
  strongly typed IDs, and aggregate-specific exceptions deriving from abstract `DomainException`. Keep `Billing.Domain`
  free of ASP.NET Core, EF Core, Protobuf, Mediator, and external SDK dependencies. Enforce domain invariants inside
  domain types and reject invalid default values before mutating state.
- **SOLID:** Keep classes and handlers focused on a single responsibility (SRP); extend behavior through composition
  and small cohesive interfaces (OCP/ISP); define application ports (`I*Store`, `I*Reader`, payment provider ports) in
  `Billing.Application` and implement them in `Billing.Infrastructure` (DIP).
- **DRY:** Extract genuinely shared domain rules, validation extensions, and query or mapping helpers instead of
  duplicating logic across handlers or stores, without introducing speculative abstractions.
- **KISS:** Prefer direct, readable code, flat control flow, and small cohesive types over unnecessary indirection,
  deep inheritance hierarchies, or generic frameworks.
- **Layering:** Dependencies run strictly from `Billing.Api` (and `Billing.Worker`) -> `Billing.Infrastructure` ->
  `Billing.Application` -> `Billing.Domain`. Keep `Program.cs` focused on startup and composition; move web, auth,
  persistence, and middleware setup into dedicated registration and pipeline extensions.
- **Mediator (source-generated) & Validation:** Register `Mediator.SourceGenerator` (`AddMediator` with
  `ServiceLifetime.Scoped`) and FluentValidation validators in `Billing.Application`. Keep Mediator handlers and
  Mediator package references out of `Billing.Infrastructure`. Model every application operation as a distinct
  `ICommand`/`ICommand<T>` (`*Command`) or `IQuery`/`IQuery<T>` (`*Query`), with its `*CommandHandler`/`*QueryHandler`
  in the same file. Handlers call repositories and application ports directly; calling `IMediator` from a handler
  requires a rare and clearly justified case. Validate requests with FluentValidation `AbstractValidator<T>` through
  `ValidationBehavior<,>` and log only safe operation metadata (request type, correlation ID, outcome, elapsed ms,
  domain error code — never secrets or PII) through `RequestLoggingBehavior<,>`.
- **Logging (Serilog + `ILogger<T>`):** Configure `Serilog.AspNetCore` at the host (`UseSerilog`, enriched with
  `ApplicationName`, configured from `IConfiguration`). Inject `ILogger<T>` (`Microsoft.Extensions.Logging`) as the
  **last** constructor parameter, primary constructors included; new dependencies go above it. Prefer source-generated
  `[LoggerMessage]` for structured hot paths. Never use static `Log.ForContext<T>()` or direct `Log.Information(...)`.
  Tests pass `NullLogger<T>.Instance`.
- **PostgreSQL & EF Core:** Use one `BillingDbContext` backed by `Npgsql.EntityFrameworkCore.PostgreSQL` and
  `EFCore.NamingConventions` (`snake_case`). Put each `IEntityTypeConfiguration<T>` in a separate file under
  `EntityConfigurations` (or `Persistence/Configurations`). Map persisted properties with explicit `HasColumnName` in
  `snake_case`, except provider-managed `xmin` row versions, which use only `IsRowVersion()`. Store persisted enums
  numerically with explicit stable values. Enforce domain invariants in code and keep the target model free of `CHECK`
  constraints. Preserve nullability, keys, indexes, `xmin`, and transaction guards. Maintain one current initial EF
  migration and matching model snapshot for new, empty databases; never automatically delete an existing database. Keep
  any raw SQL that EF Core cannot express centralized in a dedicated `RawSql` file.

## C# 15

- Use the stable C# 15 language version (`net11.0`, `LangVersion` `15.0`, nullable reference types enabled) and
  actively use its features, including features inherited from earlier versions, when they make new or changed code
  clearer, safer, or simpler. Preserve type safety, nullability contracts, API behavior, and EF Core, serialization, or
  source-generator requirements. Keep unrelated code out of syntax-only rewrites.
- Evaluate collection expression arguments for construction options and extension indexers for natural indexing APIs.
  Consider unions or closed hierarchies for genuinely closed sets of outcomes where exhaustive matching improves
  correctness. Consider labeled `break` and `continue` where they simplify nested control flow.
- Use `extension(...)` blocks for instance and static extension members where compiler nullability analysis supports
  the required contract. Prefer records, pattern matching, collection expressions, and primary constructors where they
  express intent directly. Keep the stable language version explicit and avoid preview-only features.
- See [C# 15 language features](https://learn.microsoft.com/dotnet/csharp/whats-new/csharp-15).

## C# rules

- Validate required values at the boundary that receives untrusted input. Within that validated flow, honor non-nullable
  parameter contracts and avoid repeating null guards. Keep nullable reference types enabled and preserve checks for
  meaningful absence, invalid input, and domain invariants.
- Use `Meziantou.Framework.StronglyTypedId<T>` for scalar identifiers. Enable the generated System.Text.Json converter,
  disable the MongoDB and Newtonsoft.Json converters, and set `GenerateToStringAsRecord = false`. Use UUIDv7 for new
  GUID entity IDs. Keep `AccountId` a positive `long` / PostgreSQL `bigint`, and a decimal string on the wire in gRPC
  contracts.
- Put one top-level Domain type in each file, named after the type. Group Domain types by aggregate: place its entities,
  value objects, identifiers, enums, exceptions, and repository interfaces together; keep genuinely shared types at the
  Domain root.
- Name value-type emptiness checks `IsEmpty`. Use the `IsEmpty` and `IsNotEmpty` extension properties for
  whitespace-aware string emptiness checks and reserve `string.IsNullOrWhiteSpace` for `StringExtensions`.
- Prefer extension members to static helper calls, both for library APIs and in new code: `value.ToTimestamp()`,
  `timestamp.ToDateTimeOffset()` and `timeSpan.ToDuration()` instead of `Timestamp.FromDateTimeOffset(...)`,
  `Timestamp.FromDateTime(...)` or `Duration.FromTimeSpan(...)`. Write a new helper as an `extension(...)` member of
  the type it works on, not as a static utility method.
- Conversions between a proto message and a domain type live only in a `partial class` of the generated message
  (`Contracts/<Package>/<Message>.cs`, in the generated namespace): `static Message From(DomainType value)` and
  `DomainType ToDomain()`, with `TryToDomain()` for a nullable parse. No inline `new Message { ... }` mapping, `ToWire`
  or parse helpers and no helper classes elsewhere; invalid wire values throw the project's INVALID_ARGUMENT
  validation error from `ToDomain()`. Each message is generated in exactly one project, so its partial exists once.
  Two exceptions are allowed: a static null-safe `ToDomain(Message? value)` in the same partial for an optional nested
  field, and conversions of proto enums as `extension(...)` members of a static class (an enum cannot be partial).
- Separate adjacent property declarations and adjacent methods in interfaces with one blank line.
- Format standalone and chained LINQ and EF Core queries vertically, with each `.Operator(...)` call on its own indented
  line starting from the query source. Inside boolean conditions (`if`, `while`, `&&` / `||` expressions), keep a single
  short LINQ predicate on one line; when a boolean condition wraps across multiple lines, place one condition per line
  with `&&` or `||` at the start of each continuation line.
- Format parameter and argument lists in method calls, object creations (`new`), method declarations, constructors
  (including primary constructors), and `record` declarations on one line when fitting within 120 characters; otherwise
  wrap with one parameter or argument per line, keeping the opening `(` at the end of the opening line and placing the
  closing `)` on its own line aligned with the statement or declaration (single-argument calls with a multi-line lambda
  may keep the lambda opening on the same line).
- Formatting follows `.editorconfig`. Group project items by responsibility consistently across the solution.
- Test names are `Method_Scenario_ExpectedBehavior` in PascalCase (`Add_TwoNumbers_ReturnsSumOfNumbers`). A
  `[Theory]`/`[TestCase]` method follows the same shape; never set `TestName` or a custom display name.
- Follow Microsoft's unit testing guide: Arrange/Act/Assert, one act per test, no logic, no magic strings or numbers
  where a constant or helper states the intent.

## Shared rules (same in every folder AGENTS.md)

### Authority

- The owner's newest instruction overrides older documents. Owner decisions are logged in
  `../ELWARK-MIGRATION.md` (section 7) and reflected in the local plan.
- If a requirement is unclear or contradicts another, ask; never guess.
- The work queue is the local L-plan (docs/PLAN.md) and the M-steps of `../ELWARK-MIGRATION.md`. After a task, add the log entry
  described in section 7 of that file and report to the owner.

### Git

Without a direct instruction from the owner, never:

- create branches or worktrees (`git branch`, `git switch -c`, `git checkout -b`, `git worktree`);
- commit (`git commit`, including `--amend`, merge and revert commits);
- push (`git push` in any form).

Publishing a Contracts tag and `git submodule add` change the index or remote: the agent prepares the exact commands (and the `.gitmodules` content) and stops; the owner runs them, after which the agent continues. Work in the current branch as uncommitted changes; the owner commits and pushes. Do not alter the index or history.
The repository already exists; never run a nested `git init`.

### Communication

- Reply to the owner only in Russian, without mixed English prose. UI labels go in «ёлочки»; identifiers, paths and
  commands stay as they are. Briefs to subagents may be in English.
- Ask the owner one question at a time.
- Before each stage, say briefly what will be done; after it, run the relevant test suites with a timeout and report.
- Do not call usage tools, measure usage or report percentages; no automatic pause at a threshold.

### Delegation and models

- All implementation and review work runs through subagents. The session model is the orchestrator: it plans, briefs,
  merges results and talks to the owner; it does not write the code itself.
- Implementation and tests go to the model one tier **below** the orchestrator. Review goes to a model of the
  orchestrator's tier. Only for a truly critical change (authentication, data migrations, deleting user data) may the
  review go one tier **above**; do not use it for routine work.
- Tiers, highest first. Claude: Fable -> Opus -> Sonnet -> Haiku. Codex: Astra -> Sol -> Terra. Example: a session on
  Opus has Sonnet implement and Opus review, Fable only for critical reviews; a session on Sol has Terra implement and
  Sol review, Astra only for rare complex cases.
- At most three code-writing agents at a time (documentation and analysis agents do not count). One agent implements
  and tests; a different, independent agent reviews.
- Repeat the mandatory rules of this file in every brief, including the model tier rule for any nested delegation.
- Parallel agents work in non-overlapping areas, each in its own temporary copy of the repository for builds and tests;
  a shared file belongs to one agent until handed over. Results come back as diffs and are merged with a three-way
  `git merge-file` (base -> copy -> main); resolve conflicts by hand.
- An agent's report, in Russian: changed files, what changed, commands and results, what is not done.

### Code (all languages)

- Never add comments to code you write or change, tests included (`//`, `/* */`, `///`, `@* *@`, `<!-- -->`, CSS/JS
  comments). Keep existing comments you did not write. Check the diff before reporting.
- A `return` on its own line that follows other statements in its block gets one blank line above it. Exceptions: it is
  the first statement of the block, the body of a brace-less `if`/`else`/loop, a `case`/`default` statement, or a
  one-line guard `if (x) return y;`.
- Tests: Arrange/Act/Assert, one act per test, no logic, no magic values. Delete empty tests and tests that assert
  nothing. Test names and other language conventions follow this file's language section.
- Every test run has a timeout. Verify the affected behavior; do not rerun finished suites without a reason.
- Run `dotnet` plainly, exactly as the commands in this file: `timeout <seconds> dotnet <command> <path>`. Nothing
  else: no environment prefixes, no `HOME`, `DOTNET_CLI_HOME`, `NUGET_PACKAGES` or other `DOTNET_*`/`NUGET_*`
  variables, no extra setup commands. If `dotnet` cannot write to the home directory (a sandbox), stop and ask the
  owner to allow it; never redirect it. A `deviceid` file or a `.nuget/`, `.local/` or `Library/` folder inside a
  repository means this rule was broken: delete it, never commit it.
  Commands quoted in acceptance logs and reports are history: never copy their flags or variables.
- Do not copy the whole project without a concrete need. Secrets never go into sources or docs.
