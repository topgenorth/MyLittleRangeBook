CREATE TABLE IF NOT EXISTS fi_doc_simplerangeevent
(
    id            TEXT PRIMARY KEY,
    data          TEXT NOT NULL,
    revision      INTEGER NOT NULL DEFAULT 1,
    dotnet_type   TEXT,
    last_modified TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
    is_deleted    INTEGER NOT NULL DEFAULT 0,
    deleted_at    TEXT,
    created_at    TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
    correlation_id TEXT,
    causation_id   TEXT,
    headers        TEXT
);

CREATE TABLE IF NOT EXISTS fi_doc_simplerangesession
(
    id            TEXT PRIMARY KEY,
    data          TEXT NOT NULL,
    revision      INTEGER NOT NULL DEFAULT 1,
    dotnet_type   TEXT,
    last_modified TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
    is_deleted    INTEGER NOT NULL DEFAULT 0,
    deleted_at    TEXT,
    created_at    TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
    correlation_id TEXT,
    causation_id   TEXT,
    headers        TEXT
);

CREATE INDEX IF NOT EXISTS idx_fi_doc_simplerangesession_event_date
    ON fi_doc_simplerangesession (strftime('%Y-%m-%dT%H:%M:%f', json_extract(data, '$.eventDate')));
CREATE INDEX IF NOT EXISTS idx_fi_doc_simplerangesession_firearm_name
    ON fi_doc_simplerangesession (json_extract(data, '$.firearmName'));
CREATE UNIQUE INDEX IF NOT EXISTS idx_fi_doc_simplerangesession_id
    ON fi_doc_simplerangesession (json_extract(data, '$.id'));

INSERT INTO fi_doc_simplerangesession
    (id, data, revision, dotnet_type, last_modified, is_deleted, deleted_at, created_at, correlation_id, causation_id,
     headers)
SELECT id,
       data,
       revision,
       'MyLittleRangeBook.RangeSessions.SimpleRangeSession',
       last_modified,
       is_deleted,
       deleted_at,
       created_at,
       correlation_id,
       causation_id,
       headers
FROM fi_doc_simplerangeevent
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

DROP TABLE fi_doc_simplerangeevent;

CREATE TABLE IF NOT EXISTS simple_range_events
(
    row_id           INTEGER PRIMARY KEY AUTOINCREMENT,
    id               TEXT NOT NULL UNIQUE,
    event_date       TEXT NOT NULL,
    firearm_name     TEXT NOT NULL,
    range_name       TEXT,
    rounds_fired     INTEGER NOT NULL DEFAULT 0,
    ammo_description TEXT,
    notes            TEXT,
    created          TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
    modified         TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE IF NOT EXISTS firearms_simple_range_events
(
    firearm_id           TEXT NOT NULL,
    simple_range_event_id TEXT NOT NULL,
    PRIMARY KEY (firearm_id, simple_range_event_id)
);

ALTER TABLE simple_range_events RENAME TO simple_range_sessions;
ALTER TABLE firearms_simple_range_events RENAME TO firearms_simple_range_sessions;
ALTER TABLE firearms_simple_range_sessions RENAME COLUMN simple_range_event_id TO simple_range_session_id;

DROP INDEX IF EXISTS idx_simple_range_events_id;
DROP INDEX IF EXISTS idx_simple_range_events_event_date_firearm_name_range_name;
DROP INDEX IF EXISTS idx_simple_range_events_firearm_date;
DROP INDEX IF EXISTS idx_simple_range_events_range_date;

CREATE UNIQUE INDEX IF NOT EXISTS idx_simple_range_sessions_id
    ON simple_range_sessions (id);
CREATE INDEX IF NOT EXISTS idx_simple_range_sessions_event_date_firearm_name_range_name
    ON simple_range_sessions (event_date, firearm_name, range_name);
CREATE INDEX IF NOT EXISTS idx_simple_range_sessions_firearm_date
    ON simple_range_sessions (firearm_name, event_date);
CREATE INDEX IF NOT EXISTS idx_simple_range_sessions_range_date
    ON simple_range_sessions (range_name, event_date);
CREATE INDEX IF NOT EXISTS idx_firearms_simple_range_sessions_session_id
    ON firearms_simple_range_sessions (simple_range_session_id);
