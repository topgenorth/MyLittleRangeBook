---
name: cli-command-logging
description: Use when adding, changing, or reviewing logging and exception handling for MyLittleRangeBook CLI commands, especially command start, completion, and failure.
---

Read the root [AGENTS.md](../../../../../AGENTS.md) first. It is the canonical guide for
architecture, persistence, migrations, build and test commands, and code rules.
If anything here disagrees with it, follow `AGENTS.md`.

# CLI Command Logging

Use this skill for ConsoleAppFramework command handlers in `MyLittleRangeBook.CLI`.

## Logger

- Use the injected Serilog `ILogger`. Commands inheriting from `MlrbCommandBase` should use its protected `Logger`; other command classes should inject `ILogger` following existing patterns.
- Log each command's start and completion at `Information` level. Include the command name and a structured outcome or return code in the completion event.
- Log the start before command work and put the completion log in `finally` so success, returned failures, and exceptions all produce it. Track the outcome before returning or rethrowing so the completion event reports the actual result, including cancellation and faults.
- Use structured message templates and avoid logging sensitive argument values.
- `SimpleAppHeaderWithLogging` records the action at `Debug` level; that is not a substitute for the command start and completion events.

## Exceptions

- Put a command-level `try`/`catch` around the handler's work so exceptions from command execution are handled at the boundary.
- Catch `OperationCanceledException` separately, log cancellation, and preserve the command's existing cancellation behavior (typically rethrowing it).
- Catch other `Exception` values, pass the exception object to `Logger.Error(exception, ...)`, show an appropriate user-facing failure through `ICliDisplay`, and return a descriptive `ReturnCodes` value.
- Keep expected validation and `Result` failures on normal return paths; they are not unhandled exceptions.
- Log an exception once at the boundary that handles it. If a lower-level operation catches and logs an exception before converting it to a failure result, avoid logging the same exception again in the command.
