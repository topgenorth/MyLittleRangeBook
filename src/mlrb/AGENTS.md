## C# code style

- Use block-scoped namespaces in C# files.
- Related classes, structs, and records may share a file when they form a coherent group and co-location is convenient; keep unrelated types separate.

## Event sourcing

- Treat event streams as the authoritative history. Rebuild model snapshots, projections, and Fisher documents derived from events by replaying those streams.
- Events are immutable and streams are append-only. Change state by appending events; retain existing events except for explicitly authorized maintenance.
- `CorrelationId` groups events belonging to the same workflow. `CausationId` identifies the immediate command or event that caused an event. They may be equal when one identifier appropriately represents both roles.

## Current scope

Firearm and simple range-session models are event-sourced, with snapshots and read models maintained from their events. `Recipe` and `Cartridge` are work in progress and remain directly stored until their event-sourcing work is implemented. Work on that migration only when a task explicitly requests it.

## Branch convention

The repository's primary branch is `master`; use `master` in branch-specific guidance, examples, and commands.

## Agent skills

### Issue tracker

Issues and specs live in GitHub Issues; use the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Triage labels

Use the canonical labels `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, and `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: root `GLOSSARY.md` and `docs/adr/`. See `docs/agents/domain.md`.