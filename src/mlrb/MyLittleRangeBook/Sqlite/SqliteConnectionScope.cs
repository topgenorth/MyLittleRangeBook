using System.Data;
using Microsoft.Data.Sqlite;

namespace MyLittleRangeBook.Sqlite
{
    /// <summary>
    ///     Represents a scoped connection to a SQLite database.
    ///     Ensures proper disposal of the SQLite connection and optimizations during disposal.
    /// </summary>
    /// <remarks>
    ///     A transaction is rolled back on disposal unless the caller committed it.
    /// </remarks>
    public sealed class ScopedSqliteConnection : IAsyncDisposable
    {
        SqliteConnection? _connection;
        SqliteTransaction? _transaction;
        bool _disposed;

        internal ScopedSqliteConnection(SqliteConnection connection, bool useTransaction = false)
        {
            _connection = connection ?? throw new ArgumentNullException(nameof(connection));
            if (useTransaction)
            {
                _transaction = _connection.BeginTransaction();
            }
        }

        public SqliteConnection Connection => _disposed || _connection is null
            ? throw new ObjectDisposedException(nameof(ScopedSqliteConnection))
            : _connection;

        public SqliteTransaction? Transaction => _transaction;

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (_transaction is not null)
            {
                // Rolls back if the transaction is still open.
                await _transaction.DisposeAsync();
                _transaction = null;
            }

            SqliteConnection? connection = _connection;
            _connection = null;

            if (connection is null)
            {
                return;
            }

            try
            {
                if (connection.State == ConnectionState.Open)
                {
                    await using SqliteCommand command = connection.CreateCommand();
                    command.CommandText = "PRAGMA optimize;";
                    await command.ExecuteNonQueryAsync();
                }
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}
