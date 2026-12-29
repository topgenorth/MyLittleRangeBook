using Microsoft.Data.Sqlite;

namespace MyLittleRangeBook.Sqlite
{
    public interface ISqliteHelper : ISqliteDatabaseInitializer
    {
        /// <summary>
        ///     Gets the path to the SQLite database file.
        ///     This property provides the location of the database file being used
        ///     by the implementation for database operations.
        /// </summary>
        public string DatabaseFile { get; }

        /// <summary>
        ///     Creates a new <see cref="SqliteConnection" /> and opens it for usage.
        /// </summary>
        /// <remarks>
        ///     Ensure that the connection is disposed of after use.
        /// </remarks>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        /// <param name="useTransaction">If true, a new <see cref="SqliteTransaction" /> will be created and exposed via the <see cref="ScopedSqliteConnection.Transaction" /> property. It is rolled back on disposal unless the caller commits it.</param>
        /// <returns>The opened connection.</returns>
        Task<ScopedSqliteConnection> GetScopedDatabaseConnectionAsync(CancellationToken cancellationToken = default, bool useTransaction = false);

        /// <summary>
        ///     Truncates the write-ahead log, vacuums the database, rebuilds its indexes, updates its statistics, and then
        ///     checks its integrity.
        /// </summary>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        /// <returns>A failure if a step fails, or if the integrity check finds problems.</returns>
        Task<Result> MaintainDatabaseAsync(CancellationToken cancellationToken = default);
    }
}
