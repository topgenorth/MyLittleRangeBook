---
name: dapper-repository-pattern
description: Refactor ad hoc SQLite SQL in MyLittleRangeBook into the domain folder that owns it.
---

Read the root [AGENTS.md](../../../../../AGENTS.md) first. It is the canonical guide for
architecture, persistence, migrations, build and test commands, and code rules.
If anything here disagrees with it, follow `AGENTS.md`.

# When to use
Use this skill when explicit SQL in a command or view model should move beside its domain.

Do not use this skill for events, documents, or aggregate changes. Fisher owns
those: use `IDocumentSession` directly, as "Event sourcing" in `AGENTS.md` describes.

# Rules
Follow "Code rules" and "Database work" in `AGENTS.md` for connections, transactions,
migrations, and results. In addition:

- SQLite is the only database. Do not add PostgreSQL support or provider abstractions.
- Check whether a Fisher query already covers the read before writing SQL.
- Do not write to a projection's table directly to skip appending an event.
- Give every query that returns a list an explicit `ORDER BY`.
- Select only the columns that are needed.
- Roll back explicitly on failure. Disposing a `DapperCommandContext` that was not
  rolled back commits its transaction.
- Test against a migrated database with `SqliteConnectionTestBase`, including a failure path.
