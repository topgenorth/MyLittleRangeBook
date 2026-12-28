using Microsoft.Data.Sqlite;

namespace MyLittleRangeBook
{
    /// <summary>
    ///     Cleanup for the temporary SQLite database files that tests create. Also compiled into
    ///     MyLittleRangeBook.GUI.Tests.
    /// </summary>
    internal static class SqliteTestDatabase
    {
        const int MaxAttempts = 10;
        static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(100);

        /// <summary>
        ///     Deletes a test database. On Windows the file can stay locked for a moment after every connection is
        ///     closed, even with pooling off, so a locked file is retried for about a second. A file that stays locked
        ///     still throws, because that means a test leaked a connection.
        /// </summary>
        public static async Task DeleteAsync(string databasePath)
        {
            SqliteConnection.ClearAllPools();

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.Delete(databasePath);

                    return;
                }
                catch (IOException exception) when (IsFileLock(exception) && attempt < MaxAttempts)
                {
                    await Task.Delay(RetryDelay);
                }
            }
        }

        static bool IsFileLock(IOException exception)
        {
            // ERROR_SHARING_VIOLATION and ERROR_LOCK_VIOLATION
            return OperatingSystem.IsWindows() && (exception.HResult & 0xFFFF) is (32 or 33);
        }
    }
}
