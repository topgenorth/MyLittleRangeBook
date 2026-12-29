using Fisher;
using JasperFx.Events;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Firearms;

namespace MyLittleRangeBook.Sqlite
{
    public sealed class SqliteFirearmRoundCountService : IFirearmRoundCountService
    {
        const int EventPageSize = 500;

        const string SelectRoundCountsSql = """
                                            SELECT firearm_name, round_count
                                            FROM firearm_round_counts
                                            ORDER BY firearm_name COLLATE NOCASE;
                                            """;

        const string SelectRowsSql = """
                                     SELECT firearm_name, round_count
                                     FROM firearm_round_counts
                                     ORDER BY rowid;
                                     """;

        const string DeleteRowSql = "DELETE FROM firearm_round_counts WHERE firearm_name = ?;";

        const string InsertRowSql = "INSERT INTO firearm_round_counts (firearm_name, round_count) VALUES (?, ?);";

        readonly IDocumentStore _documentStore;
        readonly ILogger        _logger;
        readonly ISqliteHelper  _sqliteHelper;

        public SqliteFirearmRoundCountService(ISqliteHelper  sqliteHelper,
                                              IDocumentStore documentStore,
                                              ILogger        logger)
        {
            _sqliteHelper  = sqliteHelper;
            _documentStore = documentStore;
            _logger        = logger;
        }

        public async Task<Result<IReadOnlyList<FirearmRoundCount>>> GetRoundCountsAsync(
            CancellationToken cancellationToken = default)
        {
            try
            {
                await using IQuerySession session = _documentStore.QuerySession();

                return Result.Ok(await ReadAsync(session, SelectRoundCountsSql, cancellationToken)
                                    .ConfigureAwait(false));
            }
            catch (Exception ex)
            {
                return Result.Fail<IReadOnlyList<FirearmRoundCount>>(ex.ToError());
            }
        }

        public async Task<Result<IReadOnlyList<FirearmRoundCountCorrection>>> RecalculateRoundCountsAsync(
            CancellationToken cancellationToken = default)
        {
            try
            {
                // The transaction takes SQLite's write lock up front, so no event can be recorded between reading the
                // events and storing the counts.
                await using ScopedSqliteConnection scope =
                    await _sqliteHelper.GetScopedDatabaseConnectionAsync(cancellationToken, useTransaction: true)
                                       .ConfigureAwait(false);
                IReadOnlyDictionary<string, int> roundCounts =
                    await ReplayAsync(cancellationToken).ConfigureAwait(false);
                IReadOnlyList<FirearmRoundCountCorrection> corrections =
                    await StoreAsync(roundCounts, scope.Transaction!, cancellationToken).ConfigureAwait(false);
                await scope.Transaction!.CommitAsync(cancellationToken).ConfigureAwait(false);

                _logger.Information("Recalculated the round counts of all firearms; {CorrectionCount} were wrong.",
                                    corrections.Count);
                foreach (FirearmRoundCountCorrection correction in corrections)
                {
                    _logger.Information(
                        "Corrected the round count of {FirearmName} from {PreviousRoundCount} to {RoundCount}.",
                        correction.FirearmName, correction.PreviousRoundCount, correction.RoundCount);
                }

                return Result.Ok(corrections);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to recalculate the round counts.");
                return Result.Fail<IReadOnlyList<FirearmRoundCountCorrection>>(ex.ToError());
            }
        }

        /// <remarks>
        ///     Reads on Fisher's own connection, because Fisher 1.29 can't query events inside a caller's transaction. The
        ///     caller holds the write lock, so this still sees every recorded event. The session is closed before the
        ///     caller commits.
        /// </remarks>
        async Task<IReadOnlyDictionary<string, int>> ReplayAsync(CancellationToken cancellationToken)
        {
            await using IQuerySession session = _documentStore.QuerySession();

            FirearmRoundCountReplay replay = new();
            long totalCount;
            int pageNumber = 1;
            do
            {
                // Pages are in the order the events were recorded.
                var page = await session.Events.QueryEventsAsync(
                                             new EventQuery { PageNumber = pageNumber, PageSize = EventPageSize },
                                             cancellationToken)
                                        .ConfigureAwait(false);
                totalCount = page.TotalCount;
                foreach (IEvent @event in page.Events)
                {
                    replay.Apply(@event.Data);
                }

                pageNumber++;
            } while ((long)(pageNumber - 1) * EventPageSize < totalCount);

            return replay.RoundCounts;
        }

        /// <summary>
        ///     Stores the round counts, leaving correct rows alone. Several spellings of one firearm are merged into one row
        ///     that keeps the oldest spelling, and firearms without a round count lose their row. The caller commits.
        /// </summary>
        /// <returns>The counts that changed, ordered by firearm name.</returns>
        async Task<IReadOnlyList<FirearmRoundCountCorrection>> StoreAsync(
            IReadOnlyDictionary<string, int> roundCounts, SqliteTransaction transaction,
            CancellationToken cancellationToken)
        {
            await using IDocumentSession session =
                _documentStore.OpenSession(SessionOptions.ForTransaction(transaction));

            // Matched here because SQLite's NOCASE only folds ASCII letters.
            ILookup<string, FirearmRoundCount> storedRows =
                (await ReadAsync(session, SelectRowsSql, cancellationToken).ConfigureAwait(false))
               .ToLookup(row => row.Name.Trim(), StringComparer.OrdinalIgnoreCase);
            IEnumerable<string> firearmNames = storedRows.Select(rows => rows.Key)
                                                         .Union(roundCounts.Keys, StringComparer.OrdinalIgnoreCase)
                                                         .Order(StringComparer.OrdinalIgnoreCase);

            List<FirearmRoundCountCorrection> corrections = [];
            foreach (string firearmName in firearmNames)
            {
                List<FirearmRoundCount> rows = storedRows[firearmName].ToList();
                int previousRoundCount = rows.Sum(row => row.RoundCount);
                bool hasRoundCount = roundCounts.TryGetValue(firearmName, out int roundCount);
                if (hasRoundCount && rows.Count == 1 && previousRoundCount == roundCount)
                {
                    continue;
                }

                foreach (FirearmRoundCount row in rows)
                {
                    session.QueueSqlCommand(DeleteRowSql, row.Name);
                }

                if (hasRoundCount)
                {
                    session.QueueSqlCommand(InsertRowSql, firearmName, roundCount);
                }

                if (previousRoundCount != roundCount)
                {
                    corrections.Add(new FirearmRoundCountCorrection(firearmName, previousRoundCount, roundCount));
                }
            }

            await session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return corrections;
        }

        static async Task<IReadOnlyList<FirearmRoundCount>> ReadAsync(IQuerySession     session, string sql,
                                                                      CancellationToken cancellationToken) =>
            (await session.AdvancedSql.QueryAsync<string, int>(sql, cancellationToken).ConfigureAwait(false))
           .Select(row => new FirearmRoundCount { Name = row.Item1, RoundCount = row.Item2 })
           .ToList();
    }
}
