using Dapper;
using Microsoft.Data.Sqlite;

namespace MyLittleRangeBook.Sqlite
{
    /// <summary>
    ///     DBUp script 00008: the range visit counts are gone.
    /// </summary>
    public sealed class DropRangeVisitCountsMigrationTests : SqliteConnectionTestBase
    {
        [Fact]
        public async Task FreshDatabase_HasNoRangeVisitCounts()
        {
            await using ScopedSqliteConnection scope = await GetSqliteConnectionAsync();

            (await CountTablesAsync(scope.Connection)).ShouldBe(0);
        }

        [Fact]
        public async Task ExistingRangeVisitCounts_AreDroppedAndRoundCountsAreKept()
        {
            await using ScopedSqliteConnection scope = await GetSqliteConnectionAsync();
            // The database as it was before script 00008.
            await scope.Connection.ExecuteAsync(
                """
                CREATE TABLE range_visit_counts (range_name TEXT PRIMARY KEY NOT NULL, visit_count INTEGER NOT NULL);
                INSERT INTO range_visit_counts (range_name, visit_count) VALUES ('North Range', 3);
                INSERT INTO firearm_round_counts (firearm_name, round_count) VALUES ('Rifle', 10);
                """);
            (await scope.Connection.ExecuteAsync(
                 "DELETE FROM SchemaVersions WHERE ScriptName LIKE '%00008-drop-range-visit-counts.sql';")).ShouldBe(1);

            (await SqliteHelper.ApplyDbupMigrationsAsync(TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

            (await CountTablesAsync(scope.Connection)).ShouldBe(0);
            (await scope.Connection.ExecuteScalarAsync<int>("SELECT round_count FROM firearm_round_counts;")).ShouldBe(10);
        }

        static Task<int> CountTablesAsync(SqliteConnection connection) =>
            connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sqlite_master WHERE name = 'range_visit_counts';");
    }
}
