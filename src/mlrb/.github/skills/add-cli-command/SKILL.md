---
name: add-cli-command
description: Add a new ConsoleAppFramework CLI command for MyLittleRangeBook using async patterns, Spectre.Console output, and DI.
---

Read the root [AGENTS.md](../../../../../AGENTS.md) first. It is the canonical guide for
architecture, persistence, migrations, build and test commands, and code rules.
If anything here disagrees with it, follow `AGENTS.md`.

# Purpose
Use this skill when asked to add or modify a CLI command in MyLittleRangeBook.

# Project context
- Solution contains two apps: Avalonia GUI and CLI.
- Prefer implementing features in CLI first.
- Target framework is .NET 10.
- CLI uses ConsoleAppFramework and Spectre.Console.
- Prefer async methods everywhere possible.
- SQLite is the only database. Fisher stores the events and documents; see "Database work" and "Event sourcing" in `AGENTS.md`.
- Domain includes range trips, Garmin Xero FIT files, shot/session logs, firearms, ammo, and related marksmanship records.

# Instructions
1. Find the CLI project and existing command organization.
2. Follow the existing namespace, DI, and command registration patterns.
3. Create async command handlers returning `Task` or `Task<int>`.
4. Keep command logic thin; move business logic into services.
5. Change data by appending events through `IDocumentSession` or an existing event writer.
6. Use Spectre.Console for user-facing output.
7. For persistence changes, follow "Database work" in `AGENTS.md`.
8. Add or update tests where the repo pattern suggests.
9. Keep changes minimal and consistent with existing naming.

# Output expectations
- Show files to add/change.
- Explain assumptions briefly.
- Prefer compilable code over pseudocode.

# Examples
- Add command: `mlrb rangetrip add`
- Add command: `mlrb fit import sqlite --fit-file "C:\Users\tom\Code\MyLittleRangeBook\src\mlrb\sample-fit\12-31-2025_12-19-19.fit"`
- Add command: `mlrb rangetrip list`
