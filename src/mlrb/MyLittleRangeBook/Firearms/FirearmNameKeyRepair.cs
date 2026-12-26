using MyLittleRangeBook.Persistence;
using MyLittleRangeBook.Sqlite;

namespace MyLittleRangeBook.Firearms
{
    public interface IFirearmNameKeyRepair
    {
        /// <summary>
        ///     Corrects the stored name keys of firearms saved before names were matched ignoring case.
        /// </summary>
        /// <returns>The number of firearms that were repaired.</returns>
        Task<Result<int>> RepairAsync(CancellationToken cancellationToken = default);
    }

    /// <summary>
    ///     Older databases hold firearm snapshots without a <see cref="Firearm.NameKey" />, and natural key rows with the
    ///     name as it was typed. Neither can be found by the normalized name.
    /// </summary>
    /// <remarks>
    ///     Only the derived keys are written, in one transaction. No events, revisions or timestamps change, which is why
    ///     this doesn't store the documents through a Fisher session. It is safe to run on every startup.
    /// </remarks>
    public sealed class FirearmNameKeyRepair : IFirearmNameKeyRepair
    {
        static readonly DapperCommand CountTables = new(
            """
            SELECT COUNT(*) FROM sqlite_master
            WHERE type = 'table' AND name IN ('fi_doc_firearm', 'fi_natural_key_firearm');
            """);

        static readonly DapperCommand SelectFirearms = new(
            """
            SELECT id AS Id, json_extract(data, '$.name') AS Name, json_extract(data, '$.nameKey') AS NameKey
            FROM fi_doc_firearm;
            """);

        static readonly DapperCommand SelectNaturalKeys = new(
            "SELECT stream_id AS StreamId, natural_key_value AS KeyValue FROM fi_natural_key_firearm;");

        static readonly DapperCommand UpdateNameKey = new(
            "UPDATE fi_doc_firearm SET data = json_set(data, '$.nameKey', @NameKey) WHERE id = @Id;");

        static readonly DapperCommand DeleteNaturalKeys = new(
            "DELETE FROM fi_natural_key_firearm WHERE stream_id = @Id;");

        static readonly DapperCommand InsertNaturalKey = new(
            "INSERT INTO fi_natural_key_firearm (natural_key_value, stream_id) VALUES (@NameKey, @Id);");

        readonly ILogger       _logger;
        readonly ISqliteHelper _sqliteHelper;

        public FirearmNameKeyRepair(ISqliteHelper sqliteHelper, ILogger logger)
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
                await using DapperCommandContext context = await DapperCommandContext.NewAsync(
                    _sqliteHelper, cancellationToken, withTransaction: true).ConfigureAwait(false);
                try
                {
                    int repaired = await RepairAsync(context).ConfigureAwait(false);
                    await context.CommitAsync().ConfigureAwait(false);
                    if (repaired > 0)
                    {
                        _logger.Information("Repaired the name keys of {Count} firearms.", repaired);
                    }

                    return Result.Ok(repaired);
                }
                catch
                {
                    // Disposing the context would otherwise commit a partial repair.
                    context.Rollback();

                    throw;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to repair firearm name keys.");

                return Result.Fail<int>(exception.ToError());
            }
        }

        async Task<int> RepairAsync(DapperCommandContext context)
        {
            // Fisher creates its tables on demand, so a new database doesn't have them yet.
            if (await CountTables.ExecuteScalarAsync<int>(context).ConfigureAwait(false) != 2)
            {
                return 0;
            }

            List<FirearmRow> firearms =
                (await SelectFirearms.QueryAsync<FirearmRow>(context).ConfigureAwait(false)).ToList();
            List<NaturalKeyRow> naturalKeys =
                (await SelectNaturalKeys.QueryAsync<NaturalKeyRow>(context).ConfigureAwait(false)).ToList();
            ILookup<string, string> keysByStream = naturalKeys.ToLookup(row => row.StreamId, row => row.KeyValue);
            Dictionary<string, string> streamByKey = naturalKeys.ToDictionary(row => row.KeyValue, row => row.StreamId);

            int repaired = 0;
            foreach (IGrouping<string, FirearmRow> group in firearms
                                                           .Where(firearm => !string.IsNullOrWhiteSpace(firearm.Name))
                                                           .GroupBy(firearm => Firearm.NormalizeName(firearm.Name!)))
            {
                string     nameKey = group.Key;
                FirearmRow firearm = group.First();
                bool heldByAnother = streamByKey.TryGetValue(nameKey, out string? holder) && holder != firearm.Id;
                if (group.Count() > 1 || heldByAnother)
                {
                    // Which firearm should keep the name is the user's decision.
                    _logger.Warning("More than one firearm is named {FirearmName}. Their name keys were not repaired.",
                                    firearm.Name);

                    continue;
                }

                bool snapshotIsCorrect   = firearm.NameKey == nameKey;
                bool naturalKeyIsCorrect = keysByStream[firearm.Id].SequenceEqual([nameKey]);
                if (snapshotIsCorrect && naturalKeyIsCorrect)
                {
                    continue;
                }

                DapperCommandContext arguments = context with { Arguments = new { firearm.Id, NameKey = nameKey } };
                if (!snapshotIsCorrect)
                {
                    await UpdateNameKey.ExecuteAsync(arguments).ConfigureAwait(false);
                }

                if (!naturalKeyIsCorrect)
                {
                    await DeleteNaturalKeys.ExecuteAsync(arguments).ConfigureAwait(false);
                    await InsertNaturalKey.ExecuteAsync(arguments).ConfigureAwait(false);
                }

                repaired++;
            }

            return repaired;
        }

        sealed class FirearmRow
        {
            public string  Id      { get; set; } = string.Empty;
            public string? Name    { get; set; }
            public string? NameKey { get; set; }
        }

        sealed class NaturalKeyRow
        {
            public string StreamId { get; set; } = string.Empty;
            public string KeyValue { get; set; } = string.Empty;
        }
    }
}
