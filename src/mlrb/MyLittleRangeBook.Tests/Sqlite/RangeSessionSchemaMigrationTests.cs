using Dapper;
using Microsoft.Data.Sqlite;
using Xunit;

namespace MyLittleRangeBook.Sqlite
{
    public sealed class RangeSessionSchemaMigrationTests : SqliteConnectionTestBase
    {
        [Fact]
        public async Task FreshDatabaseCreatesRangeSessionTables()
        {
            await using ScopedSqliteConnection connection = await GetSqliteConnectionAsync();

            IEnumerable<string> tableNames = await connection.Connection.QueryAsync<string>(
                "SELECT name FROM sqlite_master WHERE type = 'table'");

            Assert.Contains("simple_range_sessions", tableNames);
            Assert.Contains("firearms_simple_range_sessions", tableNames);
            Assert.Contains("fi_doc_simplerangesession", tableNames);
            Assert.Contains("media_assets", tableNames);
            Assert.DoesNotContain("range_session_images", tableNames);
            Assert.DoesNotContain("simple_range_events", tableNames);
            Assert.DoesNotContain("firearms_simple_range_events", tableNames);
            Assert.DoesNotContain("fi_doc_simplerangeevent", tableNames);
        }

        [Fact]
        public async Task LegacyRangeSessionImageTableIsRenamedAndKeepsItsData()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
            string connectionString = new SqliteConnectionStringBuilder
                                      {
                                          DataSource = databasePath,
                                          Pooling = false
                                      }.ToString();
            byte[] imageBytes = [1, 2, 3, 4, 5];

            try
            {
                SqliteHelper helper = new(Logger, connectionString);
                var existingMigrationsResult = await helper.ApplyDbupMigrationsAsync();
                Assert.True(existingMigrationsResult.IsSuccess,
                            string.Join("; ", existingMigrationsResult.Errors.Select(error => error.Message)));

                await using (SqliteConnection connection = new(connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync("ALTER TABLE media_assets RENAME TO range_session_images;");
                    int removedMigrationRecord = await connection.ExecuteAsync(
                        "DELETE FROM SchemaVersions WHERE ScriptName LIKE @ScriptName;",
                        new { ScriptName = "%00007-rename-range-session-images-to-media-assets.sql" });
                    Assert.Equal(1, removedMigrationRecord);
                    await connection.ExecuteAsync(
                        "INSERT INTO range_session_images (image_id, image_data) VALUES (@ImageId, @ImageData);",
                        new { ImageId = "image-1", ImageData = imageBytes });
                }

                var migrationResult = await helper.ApplyDbupMigrationsAsync();
                Assert.True(migrationResult.IsSuccess,
                            string.Join("; ", migrationResult.Errors.Select(error => error.Message)));

                await using SqliteConnection migratedConnection = new(connectionString);
                await migratedConnection.OpenAsync();
                byte[] migratedImage = await migratedConnection.QuerySingleAsync<byte[]>(
                    "SELECT image_data FROM media_assets WHERE image_id = 'image-1'");
                long oldTableCount = await migratedConnection.QuerySingleAsync<long>(
                    "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'range_session_images'");

                Assert.Equal(imageBytes, migratedImage);
                Assert.Equal(0, oldTableCount);
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }
            }
        }

        [Fact]
        public async Task LegacyRangeEventTablesAreRenamedAndKeepTheirData()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
            string connectionString = new SqliteConnectionStringBuilder
                                      {
                                          DataSource = databasePath,
                                          Pooling = false
                                      }.ToString();

            try
            {
                await using (SqliteConnection connection = new(connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync(
                        """
                        CREATE TABLE simple_range_events
                        (
                            id TEXT NOT NULL PRIMARY KEY,
                            event_date TEXT NOT NULL,
                            firearm_name TEXT NOT NULL,
                            range_name TEXT,
                            rounds_fired INTEGER NOT NULL,
                            created TEXT NOT NULL,
                            modified TEXT NOT NULL
                        );
                        CREATE TABLE firearms_simple_range_events
                        (
                            firearm_id TEXT NOT NULL,
                            simple_range_event_id TEXT NOT NULL,
                            PRIMARY KEY (firearm_id, simple_range_event_id)
                        );
                        CREATE TABLE fi_doc_simplerangeevent
                        (
                            id TEXT PRIMARY KEY,
                            data TEXT NOT NULL,
                            revision INTEGER NOT NULL DEFAULT 1,
                            dotnet_type TEXT,
                            last_modified TEXT NOT NULL,
                            is_deleted INTEGER NOT NULL DEFAULT 0,
                            deleted_at TEXT,
                            created_at TEXT NOT NULL,
                            correlation_id TEXT,
                            causation_id TEXT,
                            headers TEXT
                        );
                        INSERT INTO simple_range_events
                            (id, event_date, firearm_name, range_name, rounds_fired, created, modified)
                        VALUES
                            ('session-1', '2026-12-13', 'Test Firearm', 'Test Range', 10,
                             '2026-12-13T00:00:00Z', '2026-12-13T00:00:00Z');
                        INSERT INTO firearms_simple_range_events (firearm_id, simple_range_event_id)
                        VALUES ('firearm-1', 'session-1');
                        INSERT INTO fi_doc_simplerangeevent
                            (id, data, dotnet_type, last_modified, created_at)
                        VALUES
                            ('session-1', '{"id":"session-1","eventDate":"2026-12-13T00:00:00","firearmName":"Test Firearm","rangeName":"Test Range","roundsFired":10}',
                             'MyLittleRangeBook.RangeEvents.SimpleRangeEvent', '2026-12-13T00:00:00Z',
                             '2026-12-13T00:00:00Z');
                        """
                    );
                }

                SqliteHelper helper = new(Logger, connectionString);
                var migrationResult = await helper.ApplyDbupMigrationsAsync();
                Assert.True(migrationResult.IsSuccess, string.Join("; ", migrationResult.Errors.Select(error => error.Message)));

                {
                    await using SqliteConnection migratedConnection = new(connectionString);
                    await migratedConnection.OpenAsync();

                    string sessionId = await migratedConnection.QuerySingleAsync<string>(
                        "SELECT id FROM simple_range_sessions WHERE firearm_name = 'Test Firearm'");
                    string relatedSessionId = await migratedConnection.QuerySingleAsync<string>(
                        "SELECT simple_range_session_id FROM firearms_simple_range_sessions WHERE firearm_id = 'firearm-1'");
                    string migratedDocumentType = await migratedConnection.QuerySingleAsync<string>(
                        "SELECT dotnet_type FROM fi_doc_simplerangesession WHERE id = 'session-1'");
                    long oldTableCount = await migratedConnection.QuerySingleAsync<long>(
                        """
                        SELECT COUNT(*)
                        FROM sqlite_master
                        WHERE type = 'table'
                          AND name IN ('simple_range_events', 'firearms_simple_range_events', 'fi_doc_simplerangeevent')
                        """);

                    Assert.Equal("session-1", sessionId);
                    Assert.Equal("session-1", relatedSessionId);
                    Assert.Equal("MyLittleRangeBook.RangeSessions.SimpleRangeSession", migratedDocumentType);
                    Assert.Equal(0, oldTableCount);
                }
            }
            finally
            {
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }
            }
        }
    }
}
