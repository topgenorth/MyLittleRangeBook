# MyLittleRangeBook agent guide

This is the canonical repository guidance. `CLAUDE.md` and
`.github/copilot-instructions.md` defer to this file.

## Run the solution

- Solution: `src/mlrb/MyLittleRangeBook.slnx`
- Run .NET commands from `src/mlrb/`.
- `dotnet restore` is required before every build. It prevents stale Dapper.AOT
  state from producing misleading build failures.
- Build: `dotnet build`
- Test: `dotnet test`
- Target a test with:
  `dotnet test --filter "FullyQualifiedName~SqliteHelperTests"`

When Dapper.AOT or trimming reports stale generated state, run
`./purge-clean.ps1` on Windows or `./purge-clean.sh` on Linux/macOS.

## Change workflow

1. Identify the owning domain folder under `src/mlrb/MyLittleRangeBook/`.
2. Read the domain model and interface before changing its implementation.
3. Use the existing patterns for a small, focused change.
4. Add or update a focused test before considering the change complete.
5. Run `dotnet restore`, then the smallest relevant build/test command.

For database changes, see **Database work** below. For an implementation in
MyLittleRangeBook, use the repository's `mlrb-feature-implementation` guidance
when it is available.

## Architecture

- The core is organized by domain, not by technical layer. Relevant code lives
  beside its domain in folders such as `Firearms/`, `RangeSessions/`,
  `RangeSessions/`, and `Cartridges/`.
- SQLite is the only implemented database provider. Persistence lives inside
  `src/mlrb/MyLittleRangeBook/`; there is no separate provider project.
- The application uses Fisher/JasperFx for event-driven document and projection
  work, and Dapper for explicit SQL and read/write services.
- CLI entry/DI: `src/mlrb/MyLittleRangeBook.CLI/Program.cs`
- GUI entry/DI: `src/mlrb/MyLittleRangeBook.GUI/Program.cs`
- Main persistence registration: `MyLittleRangeBook/Sqlite/SqliteHelperExtensions.cs`
- Dapper context: `MyLittleRangeBook/Persistence/DapperCommandContext.cs`

## Code rules

- Use block-scoped namespaces.
- Use `async`/`await` for I/O; never introduce async void.
- Service methods should return `Result<T>` or `Result`.
- Preserve nullable reference types and cancellation tokens.
- Keep parameterized SQL explicit; do not build SQL with string concatenation.
- Do not reference concrete SQLite classes from CLI or GUI code. Use interfaces
  and scoped infrastructure, not direct connection construction.
- `MlrbId` is the cross-system identity type. `RowId` is a nullable SQLite
  `ROWID`. Store timestamps as UTC-aware `DateTimeOffset` values.

## Database work

Services should accept a `DapperCommandContext` or receive `ISqliteHelper` and
create a scoped connection through
`GetScopedDatabaseConnectionAsync(...)`. Disposing the context disposes the
scoped connection and handles transaction cleanup.

For schema changes:

1. Add the next numbered DBUp script under
   `MyLittleRangeBook/Sqlite/dbup_migration_scripts/`.
2. Update or add a migration/integration test.
3. Run the migration test through `SqliteConnectionTestBase`.
4. Verify that generated scripts and existing databases migrate cleanly.

SQLite test base: `MyLittleRangeBook.Tests/Sqlite/SqliteConnectionTestBase.cs`.
It creates a temporary on-disk database and applies DBUp migrations.

## Event sourcing

When changing aggregate behavior, follow the existing Firearm pattern:

- `MyLittleRangeBook/Firearms/Firearm.cs`
- `MyLittleRangeBook/Firearms/IFirearmsService.cs`
- `MyLittleRangeBook/Firearms/FisherFirearmsService.cs`

Keep aggregate state transitions in domain events and keep read-model updates in
projectors. Do not bypass the aggregate/service boundary just to update a
projection directly.

## CLI work

Before adding or changing a CLI command, read the project guidance at
`src/mlrb/.github/skills/add-cli-command/SKILL.md`. Follow ConsoleAppFramework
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
