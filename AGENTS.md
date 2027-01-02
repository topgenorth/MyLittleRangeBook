# MyLittleRangeBook agent guide

This is the canonical repository guidance. `CLAUDE.md` and
`.github/copilot-instructions.md` defer to this file. If a skill disagrees with
it, follow this file.

Skills for coding agents are in `src/mlrb/.agents/skills/`, one folder per skill,
each with a `SKILL.md`: YAML frontmatter with a `name` and a `description` (when
to use it), then the instructions. This is the only full copy, both of the skills
for this project, such as `add-cli-command`, and of the general-purpose ones. If
you also have a personal skill with the same name, follow the one in this folder.

Claude Code doesn't read that folder, so `.claude/skills/` at the repository root
holds a short pointer to each skill that suits this project. Don't put
instructions in a pointer. When you add, rename, or remove a skill, or change its
frontmatter, update its pointer too.

Before any work, read the `description` of each skill, and read the whole
`SKILL.md` whenever it applies to your task.

## Run the solution

- Solution: `src/mlrb/MyLittleRangeBook.slnx`
- Run .NET commands from `src/mlrb/`.
- `dotnet restore` is required before every build. It prevents stale generated
  state from producing misleading build failures.
- Build: `dotnet build`
- Test: run the GUI tests separately from all the other tests. Don't run
  `dotnet test` on the whole solution, and don't start the GUI tests while the
  other tests are running.
  - All the other tests:
    `dotnet test --project MyLittleRangeBook.Tests/MyLittleRangeBook.Tests.csproj`
    and `dotnet test --project SharedControlsTests/SharedControlsTests.csproj`
  - GUI tests, on their own:
    `dotnet test --project MyLittleRangeBook.GUI.Tests/MyLittleRangeBook.GUI.Tests.csproj`
  - Known issue: a GUI test run intermittently reports one test fewer than the
    project contains. Which test is missing varies, and it isn't reported as
    failed. For now, accept this as a pass: if one test is missing and none
    failed, don't run the GUI tests again. A test that is reported as failed is
    still a failure.
- Target a test class with:
  `dotnet test --project MyLittleRangeBook.Tests/MyLittleRangeBook.Tests.csproj --filter-class '*SqliteHelperTests'`.
  The test runner is Microsoft.Testing.Platform, which doesn't accept `--filter`.

When a source generator or trimming reports stale generated state, run
`./purge-clean.ps1` on Windows or `./purge-clean.sh` on Linux/macOS.

## Branches, issues, and domain docs

- The primary branch is `master`. Use it in branch-specific guidance, examples,
  and commands.
- Issues and specs are in GitHub Issues. Use the `gh` CLI; see
  `src/mlrb/docs/agents/issue-tracker.md`.
- Triage labels: `needs-triage`, `needs-info`, `ready-for-agent`,
  `ready-for-human`, and `wontfix`. See `src/mlrb/docs/agents/triage-labels.md`.
- Domain docs: `GLOSSARY.md` at the repository root and the ADRs in
  `src/mlrb/docs/adr/`. See `src/mlrb/docs/agents/domain.md`.

## Change workflow

1. Identify the owning domain folder under `src/mlrb/MyLittleRangeBook/`.
2. Read the domain model and interface before changing its implementation.
3. Use the existing patterns for a small, focused change.
4. Add or update a focused test before considering the change complete.
5. Run `dotnet restore`, then the smallest relevant build/test command. Run the
   GUI tests separately (see **Run the solution**).

For database changes, see **Database work** below. For an implementation in
MyLittleRangeBook, use the repository's `mlrb-feature-implementation` guidance
when it is available.

## Architecture

- The core is organized by domain, not by technical layer. Relevant code lives
  beside its domain in folders such as `Firearms/`, `RangeSessions/`, and
  `Cartridges/`.
- SQLite is the implemented database provider. Persistence lives inside
  `src/mlrb/MyLittleRangeBook/`; there is no separate provider project.
- The application uses Fisher/JasperFx for events, documents, projections, and
  explicit SQL. Only database upkeep opens its own SQLite connection. See
  `src/mlrb/docs/adr/0003-fisher-for-database-access.md`.
- CLI entry/DI: `src/mlrb/MyLittleRangeBook.CLI/Program.cs`
- GUI entry/DI: `src/mlrb/MyLittleRangeBook.GUI/Program.cs`
- Main persistence registration:
  `MyLittleRangeBook/Sqlite/SqliteHelperExtensions.cs`
- Raw connection for upkeep: `MyLittleRangeBook/Sqlite/SqliteConnectionScope.cs`
- Events should be stored in the `MyLittleRangeBook` namespace. They should be in a file that starts with `domainEvents-<DOMAIN>.cs`. This is kind of like `domainEvents-Firearms.cs` for example.

## Code rules

- Use block-scoped namespaces.
- Related classes, structs, and records may share a file when they form a coherent
  group and co-location is convenient. Keep unrelated types separate.
- Use `async`/`await` for I/O; never introduce async void.
- Service methods should return `Result<T>` or `Result`.
- Preserve nullable reference types and cancellation tokens.
- Keep parameterized SQL explicit; do not build SQL with string concatenation.
- Do not reference concrete SQLite classes from CLI or GUI code. Use interfaces
  and scoped infrastructure, not direct connection construction.
- `MlrbId` is the cross-system identity type. `RowId` is a nullable SQLite
  `ROWID`. Store timestamps as UTC-aware `DateTimeOffset` values.

## Database work

Use Fisher first. Do not add Dapper or another data access library to production
code; only `MyLittleRangeBook.Tests` uses Dapper.

- Read events and documents through a Fisher session.
- Read other tables with `session.AdvancedSql.QueryAsync`. Outside a unit of work,
  open a short-lived `QuerySession` from `IDocumentStore` for each call.
- Write other tables with `session.QueueSqlCommand`, which commits with the
  session's events.
- Both use `?` for each parameter.

Only upkeep that Fisher cannot do, such as `VACUUM` or repairing Fisher's own
tables, opens a connection through
`ISqliteHelper.GetScopedDatabaseConnectionAsync(...)` and uses `SqliteCommand`.
With `useTransaction: true`, commit `Transaction` explicitly: disposing the scope
rolls back an uncommitted transaction. To run a Fisher session inside that
transaction, use `SessionOptions.ForTransaction`. Fisher 1.29 cannot read events
in such a session.

For schema changes:

1. Add the next numbered DBUp script under
   `MyLittleRangeBook/Sqlite/dbup_migration_scripts/`.
2. Update or add a migration/integration test.
3. Run the migration test through `SqliteConnectionTestBase`.
4. Verify that generated scripts and existing databases migrate cleanly.

Never create a DBUp migration for a table that Fisher manages. Fisher manages:

- every `fi_*` table, including events, streams, natural keys, and documents
  (`fi_doc_*`) with their indexes
- every table that a Fisher projection declares, such as a
  `FlatTableProjection`

Change those through the Fisher configuration in
`RegisterFisherForMyLittleRangeBook` (`Sqlite/SqliteHelperExtensions.cs`).
Fisher updates each table the first time a session uses it after the app starts,
even for a read. Raw SQL through `AdvancedSql` or `QueueSqlCommand` doesn't
trigger the update. Nothing updates these tables at startup, because neither app
starts a .NET host, so a schema change that fails only shows up on first use. If
DBUp also changes one of these tables, Fisher's schema comparison can fight it,
for example by rebuilding the table each time the app runs.

DBUp migrations are only for tables that the application writes with explicit
SQL, such as tables an `EventProjection` writes through `QueueSqlCommand`.
Script `00004` predates this rule. Do not copy it.

SQLite test base: `MyLittleRangeBook.Tests/Sqlite/SqliteConnectionTestBase.cs`.
It creates a temporary on-disk database and applies DBUp migrations.

## Event sourcing

When changing aggregate behavior, follow the existing Firearm pattern:

- `MyLittleRangeBook/Firearms/Firearm.cs`: the aggregate, its natural key
  (`NameKey`), and the name rule (`Firearm.NormalizeName`).
- `MyLittleRangeBook/Firearms/FirearmStreams.cs`: `IDocumentSession` extensions
  that find or start a stream. They queue events but never save; the caller
  appends its own events and calls `SaveChangesAsync`.

There is no service layer over Fisher. Callers use `IDocumentSession` directly.
Put reusable stream rules in a static helper beside the aggregate.

Event streams are the authoritative history. Rebuild snapshots, projections, and
Fisher documents derived from events by replaying those streams. Events are
immutable and streams are append-only: change state by appending events, and keep
existing events except for explicitly authorized maintenance.

`CorrelationId` groups events that belong to the same workflow. `CausationId`
identifies the immediate command or event that caused an event. They may be equal
when one identifier appropriately represents both roles.

Firearm, simple range-session, and recipe models are event-sourced. `Cartridge` is
work in progress and is still stored directly. Work on that migration only when a
task explicitly requests it.

Keep aggregate state transitions in domain events and keep read-model updates in
projectors. Do not update a projection's table directly to skip appending an
event.

## CLI work

Before adding or changing a CLI command, read the project guidance at
`src/mlrb/.agents/skills/add-cli-command/SKILL.md`. Follow ConsoleAppFramework
attribute routing and Spectre.Console output conventions rather than introducing
a separate command mechanism.

## Test conventions

- Framework: xUnit
- Mocking: NSubstitute
- Assertions: Shouldly
- Use `MyLittleRangeBook.Tests/Sqlite/SqliteConnectionTestBase` for migrated
  SQLite integration tests.
- Add focused tests for behavior changed by the patch, including failure paths
  for database operations.
