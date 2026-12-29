using System.Text.Json.Nodes;
using Dapper;
using FluentResults;
using Microsoft.Data.Sqlite;

namespace MyLittleRangeBook.Sqlite
{
    public class SqliteHelperTests
    {
        const string InMemoryConnectionString = "Data Source=:memory:";

        const string AppSettingsWithConnectionString = """
                                                       {
                                                         "ConnectionStrings": {
                                                           "SqliteConnection": "Data Source=mlrb.db"
                                                         },
                                                         "Logging": {
                                                           "LogLevel": {
                                                             "Default": "Error",
                                                             "Microsoft.Hosting.Lifetime": "Error"
                                                           }
                                                         }
                                                       }
                                                       """;

        const string AppSettingsWithOutConnectionString = """
                                                          {
                                                            "Logging": {
                                                              "LogLevel": {
                                                                "Default": "Error",
                                                                "Microsoft.Hosting.Lifetime": "Error"
                                                              }
                                                            }
                                                          }
                                                          """;

        readonly ILogger _logger;

        public SqliteHelperTests()
        {
            _logger = Substitute.For<ILogger>();
        }

        [Fact(Skip = "Switching to Fisher, might not be needed.")]
        // ReSharper disable once AsyncMethodWithoutAwait
        public async Task Should_Append_ReadWriteCreate_To_ConnectionString()
        {
            var helper = new SqliteHelper(_logger, InMemoryConnectionString);

            var connectionString = helper.ToString();

            connectionString.ShouldNotBeNullOrWhiteSpace();
            connectionString.ShouldBe("Data Source=:memory:;Mode=ReadWriteCreate;Foreign Keys=True");
        }

        [Fact(Skip = "Switching to Fisher, might not be needed.")]
        public async Task Should_Apply_DbUp_Migrations()
        {
            // [TO20260419] Not a very good test - we just assume that the migrations will run if the result is success.
            var helper = new SqliteHelper(_logger, InMemoryConnectionString);
            Result<bool> result = await helper.ApplyDbupMigrationsAsync();

            result.IsSuccess.ShouldBeTrue();
        }

        [Fact]
        public async Task MaintainDatabase_VacuumsRebuildsIndexesAndAnalyzes()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-maintenance-{Guid.NewGuid():N}.db");
            SqliteHelper helper = new(_logger, $"Data Source={databasePath};Pooling=False");

            try
            {
                await using (ScopedSqliteConnection scope =
                             await helper.GetScopedDatabaseConnectionAsync(TestContext.Current.CancellationToken))
                {
                    CancellationToken cancellationToken = TestContext.Current.CancellationToken;
                    await scope.Connection.ExecuteAsync(new CommandDefinition(
                        "CREATE TABLE MaintenanceTest (Id INTEGER PRIMARY KEY, Value TEXT);",
                        cancellationToken: cancellationToken));
                    await scope.Connection.ExecuteAsync(new CommandDefinition(
                        "CREATE INDEX IX_MaintenanceTest_Value ON MaintenanceTest (Value);",
                        cancellationToken: cancellationToken));
                    await scope.Connection.ExecuteAsync(new CommandDefinition(
                        "INSERT INTO MaintenanceTest (Value) VALUES ('value');",
                        cancellationToken: cancellationToken));
                }

                Result result = await helper.MaintainDatabaseAsync(TestContext.Current.CancellationToken);

                result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
                await using ScopedSqliteConnection verificationScope =
                    await helper.GetScopedDatabaseConnectionAsync(TestContext.Current.CancellationToken);
                string integrityCheck = await verificationScope.Connection.QuerySingleAsync<string>(
                    new CommandDefinition("PRAGMA integrity_check;",
                        cancellationToken: TestContext.Current.CancellationToken));
                int analyzedIndexes = await verificationScope.Connection.ExecuteScalarAsync<int>(
                    new CommandDefinition("SELECT COUNT(*) FROM sqlite_stat1 WHERE tbl = 'MaintenanceTest';",
                        cancellationToken: TestContext.Current.CancellationToken));

                integrityCheck.ShouldBe("ok");
                analyzedIndexes.ShouldBeGreaterThan(0);
            }
            finally
            {
                await SqliteTestDatabase.DeleteAsync(databasePath);
            }
        }

        [Fact]
        public async Task MaintainDatabase_WhenTheIntegrityCheckFindsProblems_Fails()
        {
            CancellationToken cancellationToken = TestContext.Current.CancellationToken;
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-maintenance-{Guid.NewGuid():N}.db");
            SqliteHelper helper = new(_logger, $"Data Source={databasePath};Pooling=False");

            try
            {
                await using (ScopedSqliteConnection scope =
                             await helper.GetScopedDatabaseConnectionAsync(cancellationToken))
                {
                    // Vacuuming and reindexing don't repair a row that breaks a constraint.
                    await scope.Connection.ExecuteAsync(new CommandDefinition(
                        """
                        CREATE TABLE MaintenanceTest (Id INTEGER PRIMARY KEY, Value INTEGER CHECK (Value > 0));
                        PRAGMA ignore_check_constraints = ON;
                        INSERT INTO MaintenanceTest (Value) VALUES (-1);
                        """,
                        cancellationToken: cancellationToken));
                }

                Result result = await helper.MaintainDatabaseAsync(cancellationToken);

                result.IsFailed.ShouldBeTrue();
                result.Errors.Single().Message.ShouldContain("MaintenanceTest");
            }
            finally
            {
                await SqliteTestDatabase.DeleteAsync(databasePath);
            }
        }

        [Theory(Skip="Switching to Fisher, might not be needed")]
        [InlineData("{}", true)]
        [InlineData(AppSettingsWithConnectionString, false)]
        [InlineData(AppSettingsWithOutConnectionString, true)]
        public void SqliteExtensions_EnsureSqliteConnectionString(string? json, bool wasUpdated)
        {
            var n = JsonNode.Parse(json ?? "{}");
            n.ShouldNotBeNull();

            var expected = json switch
            {
                AppSettingsWithConnectionString => "Data Source=mlrb.db",
                _ => new SqliteConnectionStringBuilder
                {
                    DataSource = SqliteHelperExtensions.DefaultSqliteDatabaseName(),
                    Mode = SqliteOpenMode.ReadWriteCreate
                }.ConnectionString
            };

            n.EnsureDefaultSqliteConnectionString().ShouldBe(wasUpdated);
            n["ConnectionStrings"].ShouldNotBeNull();
            n["ConnectionStrings"]!["SqliteConnection"].ShouldNotBeNull();
            n["ConnectionStrings"]!["SqliteConnection"]!.GetValue<string>().ShouldBe(expected);
        }
    }
}
