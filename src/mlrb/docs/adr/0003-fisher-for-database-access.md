---
status: accepted
---

# Use Fisher for database access instead of Dapper

SQLite is the only database, and Fisher already owns the events, documents, and projections. Explicit SQL therefore also goes through Fisher (`AdvancedSql` to read, `QueueSqlCommand` to write), so it shares Fisher's connection settings and can commit with the events. Dapper was removed from production code because only three modules still queried through it, and its command context committed on disposal even after an exception.

Upkeep that Fisher cannot do, such as `VACUUM` and repairing Fisher's own tables, uses a plain `SqliteConnection`, and its transactions roll back unless they are committed explicitly.

## Consequences

- Fisher 1.29 cannot read events inside a transaction the caller opened. Recalculating round counts therefore holds the write lock on one connection while it reads the events on another.
- The test project still uses Dapper to arrange and check data.
