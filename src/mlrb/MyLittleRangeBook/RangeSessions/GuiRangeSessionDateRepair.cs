using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Sqlite;

namespace MyLittleRangeBook.RangeSessions
{
    public interface IGuiRangeSessionDateRepair
    {
        /// <summary>
        ///     Corrects the stored dates of range sessions created by older versions of the GUI.
        /// </summary>
        /// <returns>The number of range sessions that were repaired.</returns>
        Task<Result<int>> RepairAsync(CancellationToken cancellationToken = default);
    }

    /// <summary>
    ///     Older versions stored the time a session was recorded in the GUI as its date. The date the user entered is
    ///     still in the event that created the session, so it is copied from there.
    /// </summary>
    /// <remarks>
    ///     Only the date is written. Fisher can rebuild the whole snapshot from its events, but that also changes its
    ///     revision and when it was last modified. It is safe to run on every startup.
    /// </remarks>
    public sealed class GuiRangeSessionDateRepair : IGuiRangeSessionDateRepair
    {
        const string CountTablesSql = """
                                      SELECT COUNT(*) FROM sqlite_master
                                      WHERE type = 'table' AND name IN ('fi_events', 'fi_doc_simplerangesession');
                                      """;

        // Editing or deleting a session records a date of its own, which replaces the one from its creation.
        const string RepairSql = """
                                 UPDATE fi_doc_simplerangesession
                                 SET data = json_set(fi_doc_simplerangesession.data, '$.eventDate',
                                                     substr(json_extract(created.data, '$.eventDate'), 1, 10) || 'T00:00:00')
                                 FROM fi_events AS created
                                 WHERE created.stream_id = fi_doc_simplerangesession.id
                                   AND created.type = 'simple_range_session_created_from_gui'
                                   AND substr(json_extract(fi_doc_simplerangesession.data, '$.eventDate'), 1, 10)
                                       <> substr(json_extract(created.data, '$.eventDate'), 1, 10)
                                   AND NOT EXISTS (
                                       SELECT 1 FROM fi_events AS later
                                       WHERE later.stream_id = created.stream_id
                                         AND later.type IN ('simple_range_session_modified_from_gui',
                                                            'simple_range_session_deleted_from_gui'));
                                 """;

        readonly ILogger       _logger;
        readonly ISqliteHelper _sqliteHelper;

        public GuiRangeSessionDateRepair(ISqliteHelper sqliteHelper, ILogger logger)
        {
            _sqliteHelper = sqliteHelper;
            _logger       = logger;
        }

        public async Task<Result<int>> RepairAsync(CancellationToken cancellationToken = default)
        {
            // Opening a connection would create the file.
            if (!File.Exists(_sqliteHelper.DatabaseFile))
            {
                return Result.Ok(0);
            }

            try
            {
                await using ScopedSqliteConnection scope =
                    await _sqliteHelper.GetScopedDatabaseConnectionAsync(cancellationToken, useTransaction: true)
                                       .ConfigureAwait(false);
                SqliteTransaction transaction = scope.Transaction!;

                // Fisher creates its tables on demand, so a new database doesn't have them yet.
                await using (SqliteCommand countTables = new(CountTablesSql, transaction.Connection, transaction))
                {
                    if (await countTables.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not 2L)
                    {
                        return Result.Ok(0);
                    }
                }

                await using SqliteCommand repair = new(RepairSql, transaction.Connection, transaction);
                int repaired = await repair.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                if (repaired > 0)
                {
                    _logger.Information("Repaired the dates of {Count} range sessions.", repaired);
                }

                return Result.Ok(repaired);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to repair range session dates.");

                return Result.Fail<int>(exception.ToError());
            }
        }
    }
}
