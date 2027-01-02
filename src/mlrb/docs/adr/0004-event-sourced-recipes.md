---
status: accepted
---

# Event-source recipes, with revisions inside a stream and variants as new streams

A recipe is refined over time, and a measured result only means something for the exact charge and dimensions that produced it. Each recipe is therefore an event stream, replacing the directly stored `Recipe` document. This supersedes what [ADR-0002](0002-cartridge-catalog.md) says about keeping `Recipe` directly stored and backfilling its cartridge names; the rest of that ADR stands.

Changing the charge weight, case, or measurements adds a numbered revision to the same stream. Changing the projectile, powder, or primer product starts a new stream that records the recipe it was forked from.

## Considered Options

- **A new stream for every change, linked to its parent.** Rejected because a charge ladder would create many near-identical recipes, and archiving or linking a firearm would have to be repeated for each one.
- **One stream containing the variants too.** Rejected because variants are archived, linked to firearms, and measured independently.

## Consequences

- Velocities must refer to a recipe revision, not only to a recipe.
- The contents of an attached file are stored apart from the events, so that reading a recipe doesn't read its files. They are saved in the same transaction as the event, which has their hash.
- Removing an attachment only records an event. Its stored file is kept, so that every event still refers to a file that exists, and removed files keep taking up space.
- Existing directly stored recipes are not migrated, because there are none to keep.
