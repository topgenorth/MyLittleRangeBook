using DbUp;
using DbUp.Builder;
using DbUp.Engine;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using MyLittleRangeBook.Config;

namespace MyLittleRangeBook.Sqlite
{
    /// <summary>
    ///     A helper class for managing SQLite database connections, initialization, and configuration.
    ///     Provides methods for setting up the database environment, getting connections, and generating connection strings.
    /// </summary>
    public class SqliteHelper : ISqliteHelper
    {
        readonly string  _connectionString;
        readonly ILogger _logger;

        public SqliteHelper(ILogger logger, IConfiguration configuration) :
            this(logger, configuration.GetSqliteConnectionString()) { }

        public SqliteHelper(ILogger logger, string connectionString)
        {
            _logger = logger;

            if (string.IsNullOrEmpty(connectionString))
            {
                _logger.Warning("SQLite connection string is empty!");
                DatabaseFile      = string.Empty;
                _connectionString = string.Empty;
            }
            else
            {
                SqliteConnectionStringBuilder builder = new(connectionString)
                                                        {
                                                            Mode = SqliteOpenMode.ReadWriteCreate, ForeignKeys = true,
                                                        };
                _connectionString = builder.ConnectionString;
                DatabaseFile      = builder.DataSource;
            }
        }

        /// <summary>
        ///     Creates a new scoped SQLite connection and initializes it for usage.
        /// </summary>
        /// <remarks>
        ///     The returned connection allows for optional transaction management. Ensure that the scoped connection is properly
        ///     disposed of after use to release database resources.
        /// </remarks>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        /// <param name="useTransaction">Specifies whether a transaction should be started with the scoped connection.</param>
        /// <returns>A scoped SQLite connection, optionally with an active transaction.</returns>
        public async Task<ScopedSqliteConnection> GetScopedDatabaseConnectionAsync(CancellationToken cancellationToken =
            default, bool useTransaction = false)
        {
            SqliteConnection connection = new(_connectionString);
            connection.AddFunctions();
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await InitializeConnectionAsync(connection).ConfigureAwait(false);
            ScopedSqliteConnection scoped = new(connection, useTransaction);

            return scoped;
        }


        public string DatabaseFile { get; }

        /// <summary>
        /// </summary>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        // ReSharper disable once AsyncMethodWithoutAwait
        public async Task<Result> ApplyDbupMigrationsAsync(CancellationToken cancellationToken = default)
        {
            Result result;
            try
            {
                UpgradeEngineBuilder? ueb = DeployChanges.To
                                                         .SqliteDatabase(_connectionString)
                                                         .WithScriptsEmbeddedInAssembly(GetType().Assembly);
                if (!EnvironmentExtensions.IsProduction)
                {
                    ueb.LogToConsole();
                    ueb.LogScriptOutput();
                }

                UpgradeEngine? upgrader = ueb.Build();

                DatabaseUpgradeResult? migrationResult = upgrader.PerformUpgrade();
                if (migrationResult.Successful)
                {
                    // TODO [TO20260419] Include a reason.
                    result = new Result();
                }
                else
                {
                    Error? err = new Error("Could not apply database migrations.")
                                .WithMetadata("Errors",   migrationResult.Error)
                                .WithMetadata("Database", _connectionString);

                    result = new Result().WithError(err);
                }
            }
            catch (Exception e)
            {
                _logger.Error(e, "Unexpected error occurred while applying database migrations.");
                Error? err = new Error("Unexpected error occurred while applying database migrations.")
                            .CausedBy(e)
                            .WithMetadata("Exception", e)
                            .WithMetadata("Database",  _connectionString)
                    ;

                result = new Result().WithError(err);
            }

            return result;
        }

        public async Task<Result> MaintainDatabaseAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                await using ScopedSqliteConnection scope =
                    await GetScopedDatabaseConnectionAsync(cancellationToken).ConfigureAwait(false);

                // VACUUM must run outside an explicit transaction.
                foreach (string sql in (string[])
                         ["PRAGMA wal_checkpoint(TRUNCATE);", "VACUUM;", "REINDEX;", "ANALYZE;"])
                {
                    await ExecuteAsync(scope.Connection, sql, cancellationToken).ConfigureAwait(false);
                }

                IReadOnlyList<string> problems =
                    await FindIntegrityProblemsAsync(scope.Connection, cancellationToken).ConfigureAwait(false);
                if (problems.Count == 0)
                {
                    return Result.Ok();
                }

                _logger.Error("The database integrity check found problems: {Problems}", problems);

                return Result.Fail($"The database integrity check found problems: {string.Join("; ", problems)}");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to maintain SQLite database.");
                return Result.Fail(new Error("Failed to maintain SQLite database.").CausedBy(exception));
            }
        }

        public override string ToString() => _connectionString;

        static async Task InitializeConnectionAsync(SqliteConnection connection)
        {
            await ExecuteAsync(connection, "PRAGMA journal_mode = WAL;");
            await ExecuteAsync(connection, "PRAGMA synchronous = NORMAL;");
            await ExecuteAsync(connection, "PRAGMA busy_timeout = 5000;");
            await ExecuteAsync(connection, "PRAGMA optimize = 0x10002;");
        }

        static async Task<IReadOnlyList<string>> FindIntegrityProblemsAsync(
            SqliteConnection connection, CancellationToken cancellationToken)
        {
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "PRAGMA integrity_check;";
            await using SqliteDataReader reader =
                await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

            List<string> rows = [];
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                rows.Add(reader.GetString(0));
            }

            // A sound database gives the single row "ok".
            return rows is ["ok"] ? [] : rows;
        }

        static async Task ExecuteAsync(SqliteConnection  connection, string sql,
                                       CancellationToken cancellationToken = default)
        {
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}