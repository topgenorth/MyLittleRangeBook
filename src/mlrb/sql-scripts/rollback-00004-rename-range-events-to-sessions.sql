-- Manual rollback for DBUp migration 00004.
-- Revert the application code, stop it, and back up the database before running this script.
-- This restores the Range Events table/document names; it does not rewrite event-store rows.

BEGIN IMMEDIATE;

CREATE TABLE IF NOT EXISTS fi_doc_simplerangeevent
(
    id             TEXT PRIMARY KEY,
    data           TEXT NOT NULL,
    revision       INTEGER NOT NULL DEFAULT 1,
    dotnet_type    TEXT,
    last_modified  TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
    is_deleted     INTEGER NOT NULL DEFAULT 0,
    deleted_at     TEXT,
    created_at     TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
    correlation_id TEXT,
    causation_id   TEXT,
    headers        TEXT
);

INSERT INTO fi_doc_simplerangeevent
    (id, data, revision, dotnet_type, last_modified, is_deleted, deleted_at, created_at, correlation_id,
     causation_id, headers)
SELECT id,
       data,
       revision,
       'MyLittleRangeBook.RangeEvents.SimpleRangeEvent',
       last_modified,
       is_deleted,
       deleted_at,
       created_at,
       correlation_id,
       causation_id,
       headers
FROM fi_doc_simplerangesession
WHERE 1
ON CONFLICT (id) DO UPDATE SET
    data = excluded.data,
    revision = excluded.revision,
    dotnet_type = excluded.dotnet_type,
    last_modified = excluded.last_modified,
    is_deleted = excluded.is_deleted,
    deleted_at = excluded.deleted_at,
    created_at = excluded.created_at,
    correlation_id = excluded.correlation_id,
    causation_id = excluded.causation_id,
    headers = excluded.headers;

DROP TABLE fi_doc_simplerangesession;

CREATE INDEX IF NOT EXISTS idx_fi_doc_simplerangeevent_event_date
    ON fi_doc_simplerangeevent (strftime('%Y-%m-%dT%H:%M:%f', json_extract(data, '$.eventDate')));
CREATE INDEX IF NOT EXISTS idx_fi_doc_simplerangeevent_firearm_name
    ON fi_doc_simplerangeevent (json_extract(data, '$.firearmName'));
CREATE UNIQUE INDEX IF NOT EXISTS idx_fi_doc_simplerangeevent_id
    ON fi_doc_simplerangeevent (json_extract(data, '$.id'));

DROP INDEX IF EXISTS idx_simple_range_sessions_id;
DROP INDEX IF EXISTS idx_simple_range_sessions_event_date_firearm_name_range_name;
DROP INDEX IF EXISTS idx_simple_range_sessions_firearm_date;
DROP INDEX IF EXISTS idx_simple_range_sessions_range_date;
DROP INDEX IF EXISTS idx_firearms_simple_range_sessions_session_id;

ALTER TABLE firearms_simple_range_sessions
    RENAME COLUMN simple_range_session_id TO simple_range_event_id;
ALTER TABLE firearms_simple_range_sessions RENAME TO firearms_simple_range_events;
ALTER TABLE simple_range_sessions RENAME TO simple_range_events;

CREATE UNIQUE INDEX IF NOT EXISTS idx_simple_range_events_id
    ON simple_range_events (id);
CREATE INDEX IF NOT EXISTS idx_simple_range_events_event_date_firearm_name_range_name
    ON simple_range_events (event_date, firearm_name, range_name);
CREATE INDEX IF NOT EXISTS idx_simple_range_events_firearm_date
    ON simple_range_events (firearm_name, event_date);
CREATE INDEX IF NOT EXISTS idx_simple_range_events_range_date
    ON simple_range_events (range_name, event_date);

COMMIT;
