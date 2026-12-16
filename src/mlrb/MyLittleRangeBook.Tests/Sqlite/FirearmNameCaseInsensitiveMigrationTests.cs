using Dapper;
using Microsoft.Data.Sqlite;

namespace MyLittleRangeBook.Sqlite
{
    /// <summary>
    ///     DBUp script 00005: the firearm name columns compare ignoring case.
    /// </summary>
    public sealed class FirearmNameCaseInsensitiveMigrationTests : SqliteConnectionTestBase
    {
        [Fact]
        public async Task FreshDatabase_RoundCountsTreatSpellingsAsOneFirearm()
        {
            await using ScopedSqliteConnection connection = await GetSqliteConnectionAsync();

            await connection.Connection.ExecuteAsync(
                "INSERT INTO firearm_round_counts (firearm_name, round_count) VALUES ('Glock 19', 10);");

            await Should.ThrowAsync<SqliteException>(() => connection.Connection.ExecuteAsync(
                                                         "INSERT INTO firearm_round_counts (firearm_name, round_count) VALUES ('GLOCK 19', 5);"));
            (await connection.Connection.QuerySingleAsync<int>(
                 "SELECT round_count FROM firearm_round_counts WHERE firearm_name = 'glock 19';")).ShouldBe(10);
        }

        [Fact]
        public async Task FreshDatabase_AmmoDescriptionsMatchTheFirearmNameIgnoringCase()
        {
            await using ScopedSqliteConnection connection = await GetSqliteConnectionAsync();

            await connection.Connection.ExecuteAsync(
                """
                INSERT INTO firearm_ammo_descriptions (id, firearm_name, ammo_description)
                VALUES ('a', 'Glock 19', '115gr FMJ');
                """);

            IEnumerable<string> descriptions = await connection.Connection.QueryAsync<string>(
                "SELECT ammo_description FROM firearm_ammo_descriptions WHERE firearm_name = 'GLOCK 19';");
            descriptions.ShouldBe(["115gr FMJ"]);
        }

        [Fact]
        public async Task ExistingRows_AreMergedUnderTheOldestSpelling()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
            string connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }
               .ToString();

            try
            {
                await using (SqliteConnection connection = new(connectionString))
                {
                    // The tables as scripts 00001 and 00002 created them, holding spellings that differ only by case.
                    await connection.ExecuteAsync(
                        """
                        CREATE TABLE firearm_round_counts
                        (
                            firearm_name TEXT NOT NULL PRIMARY KEY,
                            round_count INTEGER DEFAULT 0 NOT NULL
                        );
                        CREATE TABLE firearm_ammo_descriptions
                        (
                            id TEXT NOT NULL CONSTRAINT pk_firearm_ammo_descriptions PRIMARY KEY,
                            firearm_name TEXT NOT NULL,
                            ammo_description TEXT NOT NULL
                        );
                        INSERT INTO firearm_round_counts (firearm_name, round_count)
                        VALUES (' Glock 19', 10), ('Rifle', 20), ('glock 19', 3), ('GLOCK 19 ', 2);
                        INSERT INTO firearm_ammo_descriptions (id, firearm_name, ammo_description)
                        VALUES ('a', 'Glock 19', '115gr FMJ'),
                               ('b', 'glock 19 ', '115gr FMJ'),
                               ('c', 'GLOCK 19', '124gr JHP'),
                               ('d', 'Rifle', '115gr FMJ');
                        """);
                }

                SqliteHelper helper = new(Logger, connectionString);
                var migrationResult = await helper.ApplyDbupMigrationsAsync();
                migrationResult.IsSuccess.ShouldBeTrue(string.Join("; ", migrationResult.Errors.Select(e => e.Message)));

                await using (SqliteConnection connection = new(connectionString))
                {
                    IEnumerable<string> roundCounts = await connection.QueryAsync<string>(
                        "SELECT firearm_name || '=' || round_count FROM firearm_round_counts ORDER BY firearm_name;");
                    roundCounts.ShouldBe(["Glock 19=15", "Rifle=20"]);

                    IEnumerable<string> ammo = await connection.QueryAsync<string>(
                        """
                        SELECT id || ':' || firearm_name || ':' || ammo_description
                        FROM firearm_ammo_descriptions
                        ORDER BY id;
                        """);
                    ammo.ShouldBe(["a:Glock 19:115gr FMJ", "c:GLOCK 19:124gr JHP", "d:Rifle:115gr FMJ"]);

                    IEnumerable<string> glockAmmo = await connection.QueryAsync<string>(
                        """
                        SELECT ammo_description FROM firearm_ammo_descriptions
                        WHERE firearm_name = 'glock 19'
                        ORDER BY ammo_description;
                        """);
                    glockAmmo.ShouldBe(["115gr FMJ", "124gr JHP"]);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                try
                {
                    File.Delete(databasePath);
                }
                catch (IOException)
                {
                    // Windows can briefly hold the file; it's a temp file, so leave it.
                }
            }
        }
    }
}
