using Microsoft.Data.Sqlite;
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
        const string CountTablesSql = """
                                      SELECT COUNT(*) FROM sqlite_master
                                      WHERE type = 'table' AND name IN ('fi_doc_firearm', 'fi_natural_key_firearm');
                                      """;

        const string SelectFirearmsSql = """
                                         SELECT id, json_extract(data, '$.name'), json_extract(data, '$.nameKey')
                                         FROM fi_doc_firearm;
                                         """;

        const string SelectNaturalKeysSql = "SELECT stream_id, natural_key_value FROM fi_natural_key_firearm;";

        const string UpdateNameKeySql =
            "UPDATE fi_doc_firearm SET data = json_set(data, '$.nameKey', @NameKey) WHERE id = @Id;";

        const string ReplaceNaturalKeySql = """
                                            DELETE FROM fi_natural_key_firearm WHERE stream_id = @Id;
                                            INSERT INTO fi_natural_key_firearm (natural_key_value, stream_id)
                                            VALUES (@NameKey, @Id);
                                            """;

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
                await using ScopedSqliteConnection scope =
                    await _sqliteHelper.GetScopedDatabaseConnectionAsync(cancellationToken, useTransaction: true)
                                       .ConfigureAwait(false);
                int repaired = await RepairAsync(scope.Transaction!, cancellationToken).ConfigureAwait(false);
                await scope.Transaction!.CommitAsync(cancellationToken).ConfigureAwait(false);
                if (repaired > 0)
                {
                    _logger.Information("Repaired the name keys of {Count} firearms.", repaired);
                }

                return Result.Ok(repaired);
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

        async Task<int> RepairAsync(SqliteTransaction transaction, CancellationToken cancellationToken)
        {
            // Fisher creates its tables on demand, so a new database doesn't have them yet.
            await using (SqliteCommand countTables = CreateCommand(transaction, CountTablesSql))
            {
                if (await countTables.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not 2L)
                {
                    return 0;
                }
            }

            List<FirearmRow> firearms = await ReadAsync(
                transaction, SelectFirearmsSql,
                reader => new FirearmRow(reader.GetString(0), GetNullableString(reader, 1), GetNullableString(reader, 2)),
                cancellationToken).ConfigureAwait(false);
            List<NaturalKeyRow> naturalKeys = await ReadAsync(
                transaction, SelectNaturalKeysSql,
                reader => new NaturalKeyRow(reader.GetString(0), reader.GetString(1)),
                cancellationToken).ConfigureAwait(false);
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

                if (!snapshotIsCorrect)
                {
                    await WriteAsync(transaction, UpdateNameKeySql, firearm.Id, nameKey, cancellationToken)
                       .ConfigureAwait(false);
                }

                if (!naturalKeyIsCorrect)
                {
                    await WriteAsync(transaction, ReplaceNaturalKeySql, firearm.Id, nameKey, cancellationToken)
                       .ConfigureAwait(false);
                }

                repaired++;
            }

            return repaired;
        }

        static SqliteCommand CreateCommand(SqliteTransaction transaction, string sql) =>
            new(sql, transaction.Connection, transaction);

        static async Task<List<T>> ReadAsync<T>(SqliteTransaction         transaction, string sql,
                                                Func<SqliteDataReader, T> readRow, CancellationToken cancellationToken)
        {
            await using SqliteCommand    command = CreateCommand(transaction, sql);
            await using SqliteDataReader reader  = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

            List<T> rows = [];
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                rows.Add(readRow(reader));
            }

            return rows;
        }

        static async Task WriteAsync(SqliteTransaction transaction, string sql, string id, string nameKey,
                                     CancellationToken cancellationToken)
        {
            await using SqliteCommand command = CreateCommand(transaction, sql);
            command.Parameters.AddWithValue("@Id", id);
            command.Parameters.AddWithValue("@NameKey", nameKey);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        static string? GetNullableString(SqliteDataReader reader, int ordinal) =>
            reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

        sealed record FirearmRow(string Id, string? Name, string? NameKey);

        sealed record NaturalKeyRow(string StreamId, string KeyValue);
    }
}
