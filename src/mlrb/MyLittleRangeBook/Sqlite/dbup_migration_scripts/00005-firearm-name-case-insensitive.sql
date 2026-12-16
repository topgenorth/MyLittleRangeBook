-- Firearm names are compared ignoring case and surrounding whitespace (see Firearm.NormalizeName).
-- Rebuild the read-model tables keyed by firearm name so the column itself compares with NOCASE.
-- SQLite cannot change a column's collation in place, so each table is copied into a new one.
-- NOCASE folds ASCII letters only.

-- firearm_round_counts ------------------------------------------------------------------------------------------------
-- Rows that differ only by case or whitespace are merged: their round counts are summed under the
-- oldest row's spelling (trimmed).

CREATE TABLE firearm_round_counts_new
(
    firearm_name TEXT COLLATE NOCASE NOT NULL
        PRIMARY KEY,
    round_count  INTEGER DEFAULT 0   NOT NULL
);

WITH counts AS (SELECT rowid AS row_order, TRIM(firearm_name) AS firearm_name, round_count
                FROM firearm_round_counts)
INSERT
INTO firearm_round_counts_new (firearm_name, round_count)
SELECT (SELECT oldest.firearm_name
        FROM counts oldest
        WHERE oldest.firearm_name = c.firearm_name COLLATE NOCASE
        ORDER BY oldest.row_order
        LIMIT 1),
       SUM(c.round_count)
FROM counts c
GROUP BY c.firearm_name COLLATE NOCASE;

DROP TABLE firearm_round_counts;
ALTER TABLE firearm_round_counts_new RENAME TO firearm_round_counts;

CREATE INDEX IF NOT EXISTS idx_firearm_round_counts_firearm_name
    ON firearm_round_counts (firearm_name);

-- firearm_ammo_descriptions -------------------------------------------------------------------------------------------
-- Names are trimmed. Where one firearm has the same ammo description under several spellings, the oldest row is kept.

CREATE TABLE firearm_ammo_descriptions_new
(
    id               TEXT                NOT NULL
        CONSTRAINT pk_firearm_ammo_descriptions
            PRIMARY KEY,
    firearm_name     TEXT COLLATE NOCASE NOT NULL,
    ammo_description TEXT                NOT NULL
);

INSERT INTO firearm_ammo_descriptions_new (id, firearm_name, ammo_description)
SELECT a.id, TRIM(a.firearm_name), a.ammo_description
FROM firearm_ammo_descriptions a
WHERE NOT EXISTS (SELECT 1
                  FROM firearm_ammo_descriptions older
                  WHERE TRIM(older.firearm_name) = TRIM(a.firearm_name) COLLATE NOCASE
                    AND older.ammo_description = a.ammo_description
                    AND older.rowid < a.rowid);

DROP TABLE firearm_ammo_descriptions;
ALTER TABLE firearm_ammo_descriptions_new RENAME TO firearm_ammo_descriptions;

CREATE INDEX IF NOT EXISTS idx_firearm_ammo_descriptions_firearm_name
    ON firearm_ammo_descriptions (firearm_name, ammo_description);
