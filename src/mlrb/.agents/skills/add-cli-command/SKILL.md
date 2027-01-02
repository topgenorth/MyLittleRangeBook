---
name: add-cli-command
description: Add or modify a ConsoleAppFramework CLI command for MyLittleRangeBook using async patterns, Spectre.Console output, and DI.
---

Read the root [AGENTS.md](../../../../../AGENTS.md) first. It is the canonical guide for
architecture, persistence, migrations, build and test commands, and code rules.
If anything here disagrees with it, follow `AGENTS.md`.

# Purpose
Use this skill when asked to add or modify a CLI command in MyLittleRangeBook.

# Project context
- The solution contains two apps: the CLI and an Avalonia GUI.
- Prefer implementing features in the CLI first.
- The CLI project is `MyLittleRangeBook.CLI`. Core logic belongs in the `MyLittleRangeBook` project.
- Target framework is .NET 10.
- The CLI uses ConsoleAppFramework and Spectre.Console.
- SQLite is the only database. Fisher stores the events and documents; see "Database work" and "Event sourcing" in `AGENTS.md`.
- Use the Result pattern (via `FluentResults`) for service and logic methods.

# Instructions
1. Find the existing command organization. Commands are in directories named after the domain, such as `Firearms`, `RangeSessions`, `Recipes`, and `Cartridges`.
2. Follow the existing namespace, DI, and command registration patterns.
3. Put commands in their own sealed class.
4. Create async command handlers returning `Task<int>`.
5. Keep command logic thin; move business logic into services.
6. Change data by appending events through `IDocumentSession` or an existing event writer.
7. Use Spectre.Console (via `CliDisplay`) for user-facing output.
8. Return an integer for each kind of failure. Add a descriptive constant to `MyLittleRangeBook/ReturnCodes.cs` when no existing one fits.
9. For persistence changes, follow "Database work" in `AGENTS.md`.
10. Add or update tests where the repo pattern suggests.
11. Keep changes minimal and consistent with existing naming.

## Command logging

Follow [`cli-command-logging`](../cli-command-logging/SKILL.md) for command start and completion logs and exception handling.

# Output expectations
- Show files to add/change.
- Explain assumptions briefly.
- Prefer compilable code over pseudocode.

# Examples of existing commands
- `mlrb firearms add`
- `mlrb rangesessions list`
- `mlrb cartridges alias-add`
