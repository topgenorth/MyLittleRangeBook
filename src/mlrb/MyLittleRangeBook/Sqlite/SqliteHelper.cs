using System.Text.Json.Nodes;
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

        public async Task<Result> RunSqlOnDatabaseAsync(string sql, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(sql))
            {
                _logger.Information("There is no SQL - nothing to do.");

                return Result.Ok();
            }

            await using ScopedSqliteConnection conn =
                await GetScopedDatabaseConnectionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                await using SqliteCommand cmd = new(sql, conn.Connection);
                await cmd.ExecuteNonQueryAsync(cancellationToken);

                return Result.Ok();
            }
            catch (SqliteException sqe)
            {
                Error? err = new Error(sqe.Message)
                            .CausedBy(sqe)
                            .WithMetadata("SQL",                     sql)
                            .WithMetadata("SQLiteErrorCode",         sqe.ErrorCode)
                            .WithMetadata("SQLiteExtendedErrorCode", sqe.SqliteExtendedErrorCode)
                            .WithMetadata("Connection",              _connectionString);

                return Result.Fail(err);
            }
            catch (Exception e)
            {
                Error? err = new Error("Unexpected error running SQL on database..").CausedBy(e);
                err.Metadata.Add("SQL",        sql);
                err.Metadata.Add("Connection", _connectionString);

                return Result.Fail(err);
            }
        }

        public async Task OptimizeAsync(SqliteConnection connection)
        {
            ArgumentNullException.ThrowIfNull(connection);

            await ExecuteAsync(connection, "PRAGMA optimize;");
        }

        public async Task<IReadOnlyList<string>> IntegrityCheckAsync(SqliteConnection connection)
        {
            ArgumentNullException.ThrowIfNull(connection);

            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "PRAGMA integrity_check;";
            await using SqliteDataReader reader = await command.ExecuteReaderAsync();

            List<string> rows = [];
            while (await reader.ReadAsync())
            {
                rows.Add(reader.GetString(0));
            }

            return rows;
        }

        public async Task CheckpointWalAsync(SqliteConnection connection, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(connection);

            await ExecuteAsync(connection, "PRAGMA wal_checkpoint(TRUNCATE);", cancellationToken);
        }

        public async Task VacuumAync(SqliteConnection connection, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(connection);
            // VACUUM must run outside an explicit transaction.
            await using (SqliteCommand vacuum = connection.CreateCommand())
            {
                vacuum.CommandText = "VACUUM;";
                await vacuum.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        public async Task<Result> MaintainDatabaseAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                await using ScopedSqliteConnection scope =
                    await GetScopedDatabaseConnectionAsync(cancellationToken).ConfigureAwait(false);

                await CheckpointWalAsync(scope.Connection, cancellationToken).ConfigureAwait(false);
                await VacuumAync(scope.Connection, cancellationToken).ConfigureAwait(false);

                await using SqliteCommand command = scope.Connection.CreateCommand();
                command.CommandText = "REINDEX;";
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

                command.CommandText = "ANALYZE;";
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

                return Result.Ok();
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

        /// <summary>
        ///     Creates the SQlite database if it does not exist. Applies migrations if necessary.
        /// </summary>
        /// <param name="sqliteDatabaseFile"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        public async Task<Result<bool>> CreateSqliteDatabaseAsync(string            sqliteDatabaseFile,
                                                                  CancellationToken cancellationToken = default)
        {
            if (File.Exists(sqliteDatabaseFile))
            {
                _logger.Verbose("Database exists {0}", sqliteDatabaseFile);
            }
            else
            {
                await using ScopedSqliteConnection conn =
                    await GetScopedDatabaseConnectionAsync(cancellationToken).ConfigureAwait(false);
                _logger.Debug("Created database {0}", sqliteDatabaseFile);
            }

            Result<bool> result = await ApplyDbupMigrationsAsync(cancellationToken);

            return result.IsSuccess ? Result.Ok(true) : result;
        }

        public async Task<Result<bool>> RunSqlOnDatabaseAsync(SqliteTransaction trans,
                                                              SqliteCommand     sqliteCommand,
                                                              CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(trans);

            try
            {
                sqliteCommand.Transaction = trans;
                await sqliteCommand.ExecuteNonQueryAsync(cancellationToken);

                return Result.Ok(true);
            }
            catch (SqliteException sqe)
            {
                Error? err = new Error(sqe.Message)
                            .CausedBy(sqe)
                            .WithMetadata("SQL",                     sqliteCommand.CommandText)
                            .WithMetadata("SQLiteErrorCode",         sqe.ErrorCode)
                            .WithMetadata("SQLiteExtendedErrorCode", sqe.SqliteExtendedErrorCode)
                            .WithMetadata("Connection",              _connectionString);

                return Result.Fail<bool>(err).WithValue(false);
            }
            catch (Exception e)
            {
                Error? err = new Error("Unexpected error running SQL on database.").CausedBy(e);
                err.Metadata.Add("SQL",        sqliteCommand.CommandText);
                err.Metadata.Add("Connection", _connectionString);

                return Result.Fail<bool>(err).WithValue(false);
            }
        }

        public async Task<Result<bool>> UpdateSqliteDatabasePathAsync(string            sqliteDatabaseName,
                                                                      string?           appSettingsFile   = null,
                                                                      CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sqliteDatabaseName))
            {
                Error err = new("SQLite database name is empty.");

                return Result.Fail<bool>(err).WithValue(false);
            }

            if (string.IsNullOrWhiteSpace(appSettingsFile))
            {
                appSettingsFile = DatabaseFile;
            }

            FileInfo appSettings = new(appSettingsFile);
            if (!appSettings.Exists)
            {
                Error err = new($"Could not find appsettings.json at {appSettingsFile}.");

                return Result.Fail<bool>(err).WithValue(false);
            }

            using StreamReader reader   = appSettings.OpenText();
            string             jsonBody = await reader.ReadToEndAsync(cancellationToken);

            JsonNode? node = JsonNode.Parse(jsonBody);
            if (node is null)
            {
                Error? err = new Error($"Could not parse appsettings.json at {appSettingsFile}.")
                            .WithMetadata("Json", jsonBody)
                            .WithMetadata("File", appSettingsFile);

                return Result.Fail<bool>(err).WithValue(false);
            }

            SqliteConnectionStringBuilder b = new()
                                              {
                                                  DataSource = sqliteDatabaseName,
                                                  Mode       = SqliteOpenMode.ReadWriteCreate,
                                              };

            // [TO20260414] Just wondering if the Mode should be set to ReadWriteCreate?
            node["ConnectionStrings"]!["SqliteConnection"] = b.ConnectionString;

            Success success = new("Updated appsettings.json with SQLite database connection string.");
            success.Metadata.Add("File",             appSettingsFile);
            success.Metadata.Add("ConnectionString", b.ConnectionString);

            return Result.Ok(true).WithSuccess(success);
        }

        public override string ToString() => _connectionString;

        static async Task InitializeConnectionAsync(SqliteConnection connection)
        {
            await ExecuteAsync(connection, "PRAGMA journal_mode = WAL;");
            await ExecuteAsync(connection, "PRAGMA synchronous = NORMAL;");
            await ExecuteAsync(connection, "PRAGMA busy_timeout = 5000;");
            await ExecuteAsync(connection, "PRAGMA optimize = 0x10002;");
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