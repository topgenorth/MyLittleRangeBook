---
name: mlrb-feature-implementation
description: Use this skill when implementing features in MyLittleRangeBook under src/mlrb, especially CLI commands, Garmin FIT import flows, event-sourced domain models, SQLite persistence, and Avalonia GUI features.
---

# MyLittleRangeBook Feature Implementation

Read the root [AGENTS.md](../../../../../AGENTS.md) first. It is the canonical guide for
architecture, persistence, migrations, build and test commands, and code rules.
If anything here disagrees with it, follow `AGENTS.md`.

MyLittleRangeBook is a marksman's log book. It records range sessions and firearms,
and imports Garmin Xero FIT files, Garmin ShotView CSV files, and pictures of targets.
Use the terms in the root `GLOSSARY.md`.

## Priorities

1. Prefer the CLI path first when implementing new functionality.
2. Reuse existing patterns before introducing new ones.
3. Keep the solution cross-platform for Windows, Ubuntu Linux, and macOS.
4. Preserve single-file, self-contained app compatibility.
5. Ensure that AOT will not break anything.

## Projects

- `MyLittleRangeBook`: domain folders, persistence, configuration, and shared models.
- `MyLittleRangeBook.CLI`: the ConsoleAppFramework and Spectre.Console app.
- `MyLittleRangeBook.GUI`: the Avalonia desktop app.
- `MyLittleRangeBook.FIT`: FIT and ShotView CSV parsing.
- `MyLittleRangeBook.Tests` and `MyLittleRangeBook.GUI.Tests`: tests.

## Workflow

Follow "Change workflow" in `AGENTS.md`. Read the section that fits the change:

- Aggregates, events, and projections: "Event sourcing" in `AGENTS.md`.
- Schema changes and explicit SQL: "Database work" in `AGENTS.md`.
- CLI commands: [add-cli-command](../add-cli-command/SKILL.md) and
  [cli-command-logging](../cli-command-logging/SKILL.md).
- FIT imports: [fit-import-pipeline](../fit-import-pipeline/SKILL.md).
- Icons and other visual assets: [mlrb-graphical-assets](../mlrb-graphical-assets/SKILL.md).

## Surface rules

- Keep command handlers and view models thin. Domain behavior belongs in `MyLittleRangeBook`.
- Extend the parsers in `MyLittleRangeBook.FIT` instead of parsing files elsewhere.
- Validate an input file, parse it, map it to domain models, then append events.
- Keep GUI logic in view models, not code-behind, unless it is truly view-specific.
- Return meaningful failures for expected user errors instead of throwing.

## Guardrails

- Do not introduce blocking `.Result` or `.Wait()` calls.
- Do not add platform-specific behavior unless it is required and isolated.
- Do not add large dependencies unless the feature clearly needs them.
- Do not rewrite unrelated code.

## When finished

Summarize the changed files, any schema or event changes, the tests that ran, and any
follow-up work that was deferred.
