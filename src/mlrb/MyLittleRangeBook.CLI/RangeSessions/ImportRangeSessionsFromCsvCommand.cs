using System.Globalization;
using System.Text;
using ConsoleAppFramework;
using CsvHelper;
using CsvHelper.Configuration;
using FluentResults;
using Fisher;
using JetBrains.Annotations;
using MyLittleRangeBook.Console;

namespace MyLittleRangeBook.RangeSessions
{
    [RegisterCommands("rangesessions")]
    [UsedImplicitly]
    public sealed class ImportRangeSessionsFromCsvCommand
    {
        const string ImportEventIdColumnName = "mlrb_event_id";

        readonly ICliDisplay              _cliDisplay;
        readonly ILogger                  _logger;
        readonly IRangeSessionEventWriter _rangeSessionEventWriter;

        public ImportRangeSessionsFromCsvCommand(ILogger logger,
                                               ICliDisplay display,
                                               IRangeSessionEventWriter rangeSessionEventWriter)
        {
            _logger     = logger;
            _rangeSessionEventWriter = rangeSessionEventWriter;
            _cliDisplay = display;
        }

        /// <summary>
        ///     Imports range sessions and signed round-count adjustments from a CSV file, creating only rows without a stored event ID.
        /// </summary>
        /// <param name="file">The file path to the CSV file containing range session.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <returns>An integer indicating the result code of the operation.</returns>
        [Command("import-from-csv")]
        [UsedImplicitly]
        public async Task<int> ImportFromCsvFile(string file, CancellationToken cancellationToken = default)
        {
            _cliDisplay.PrintCommandHeader("Import range sessions from CSV");
            if (!File.Exists(file))
            {
                _cliDisplay.PrintFailure("The CSV file was not found.");
                _logger.Error("The CSV file '{csvFileName}' was not found.", file);
                return ReturnCodes.RANGE_SESSION_CSV_FILE_NOT_FOUND;
            }

            _cliDisplay.PrintInfo($"Processing CSV file {file}...");
            try
            {
                CsvDocument csvDocument = await LoadCsvAsync(file, cancellationToken).ConfigureAwait(false);
                string[] headers = csvDocument.Headers;
                List<string[]> rows = csvDocument.Rows;
                int importEventIdColumnIndex = csvDocument.ImportEventIdColumnIndex;
                bool addedImportEventIdColumn = importEventIdColumnIndex < 0;
                if (addedImportEventIdColumn)
                {
                    importEventIdColumnIndex = headers.Length;
                    headers = headers.Append(ImportEventIdColumnName).ToArray();
                    rows = rows.Select(row => row.Append(string.Empty).ToArray()).ToList();
                }

                int eventDateColumnIndex = GetRequiredColumnIndex(headers, "EventDate");
                int firearmNameColumnIndex = GetRequiredColumnIndex(headers, "FirearmName");
                int rangeNameColumnIndex = GetRequiredColumnIndex(headers, "RangeName");
                int roundsFiredColumnIndex = GetRequiredColumnIndex(headers, "RoundsFired");
                int ammoDescriptionColumnIndex = GetOptionalColumnIndex(headers, "AmmoDescription");
                int notesColumnIndex = GetOptionalColumnIndex(headers, "Notes");

                Guid correlationId = Guid.CreateVersion7();
                HashSet<Guid> seenImportEventIds = [];
                List<RangeSessionImportRequest> importRequests = new(rows.Count);
                for (int i = 0; i < rows.Count; i++)
                {
                    string[] row = rows[i];
                    Guid? importEventId = null;
                    string idValue = row[importEventIdColumnIndex].Trim();
                    if (idValue.Length > 0)
                    {
                        if (!Guid.TryParse(idValue, out Guid parsedImportEventId) ||
                            parsedImportEventId == Guid.Empty)
                        {
                            _logger.Error("The CSV contains an invalid import event ID in record {RecordNumber}.",
                                          i + 2);
                            _cliDisplay.PrintFailure(
                                $"The CSV contains an invalid {ImportEventIdColumnName} value.");
                            return ReturnCodes.RANGE_SESSION_CSV_FILE_READ_FAILURE;
                        }

                        if (!seenImportEventIds.Add(parsedImportEventId))
                        {
                            _logger.Error("The CSV repeats import event ID {ImportEventId}.", parsedImportEventId);
                            _cliDisplay.PrintFailure(
                                $"The CSV contains a repeated {ImportEventIdColumnName} value.");
                            return ReturnCodes.RANGE_SESSION_CSV_FILE_READ_FAILURE;
                        }

                        importEventId = parsedImportEventId;
                    }

                    DateOnly eventDate = DateOnly.FromDateTime(
                        DateTime.Parse(row[eventDateColumnIndex], CultureInfo.InvariantCulture));
                    int roundsFired = int.Parse(row[roundsFiredColumnIndex], CultureInfo.InvariantCulture);
                    SimpleRangeSessionCreatedFromCli rangeSessionEvent = new(
                        Guid.Empty,
                        correlationId,
                        correlationId,
                        eventDate,
                        row[firearmNameColumnIndex].Trim(),
                        row[rangeNameColumnIndex].Trim(),
                        roundsFired,
                        GetOptionalField(row, ammoDescriptionColumnIndex)?.Trim(),
                        GetOptionalField(row, notesColumnIndex)?.Trim(),
                        DateTimeOffset.UtcNow);
                    importRequests.Add(new RangeSessionImportRequest(importEventId, rangeSessionEvent));
                }

                Result<IReadOnlyList<RangeSessionImportOutcome>> result = await _rangeSessionEventWriter
                    .ImportFromCsvAsync(importRequests, cancellationToken)
                    .ConfigureAwait(false);
                if (result.IsFailed)
                {
                    _logger.Error("Could not import range sessions: {Errors}", result.Errors);
                    _cliDisplay.PrintFailure("An error occurred while importing range sessions.");
                    return ReturnCodes.RANGE_SESSION_CSV_FILE_READ_FAILURE;
                }

                if (result.Value.Count != rows.Count)
                {
                    throw new InvalidOperationException("The writer returned an unexpected number of import outcomes.");
                }

                HashSet<Guid> returnedEventIds = [];
                bool csvChanged = addedImportEventIdColumn;
                for (int i = 0; i < rows.Count; i++)
                {
                    RangeSessionImportRequest request = importRequests[i];
                    RangeSessionImportOutcome outcome = result.Value[i];
                    if (outcome.EventId == Guid.Empty || !returnedEventIds.Add(outcome.EventId))
                    {
                        throw new InvalidOperationException("The writer returned an invalid or repeated event ID.");
                    }

                    if (!outcome.Imported)
                    {
                        if (request.EventId is not Guid existingEventId || outcome.EventId != existingEventId)
                        {
                            throw new InvalidOperationException("The writer returned an inconsistent skip outcome.");
                        }

                        continue;
                    }

                    RangeSessionImportKind expectedKind = request.RangeSessionEvent.RoundsFired < 0
                        ? RangeSessionImportKind.RoundCountAdjustment
                        : RangeSessionImportKind.RangeSession;
                    if (outcome.Kind != expectedKind)
                    {
                        throw new InvalidOperationException("The writer returned an inconsistent import event kind.");
                    }

                    rows[i][importEventIdColumnIndex] = outcome.EventId.ToString("D");
                    csvChanged = true;
                }

                if (csvChanged)
                {
                    try
                    {
                        await ReplaceCsvAtomicallyAsync(file, headers, rows, cancellationToken)
                            .ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.Error(ex,
                                      "The import completed, but event IDs could not be saved to CSV '{csvFileName}'.",
                                      file);
                        _cliDisplay.PrintFailure(
                            $"The import completed, but CSV '{file}' could not be updated with event IDs. Retrying may create duplicates.");
                        return ReturnCodes.RANGE_SESSION_CSV_FILE_READ_FAILURE;
                    }
                }

                int importedSessionCount = result.Value.Count(outcome =>
                    outcome.Imported && outcome.Kind == RangeSessionImportKind.RangeSession);
                int importedAdjustmentCount = result.Value.Count(outcome =>
                    outcome.Imported && outcome.Kind == RangeSessionImportKind.RoundCountAdjustment);
                int skippedCount = result.Value.Count(outcome => !outcome.Imported);
                _cliDisplay.PrintSuccess(
                    $"Imported {importedSessionCount} range sessions and {importedAdjustmentCount} round-count adjustments; skipped {skippedCount} previously imported rows from '{file}'.");
                _logger.Information(
                    "Imported {importedSessionCount} range sessions and {importedAdjustmentCount} round-count adjustments; skipped {skippedCount} previously imported rows from '{csvFileName}'.",
                    importedSessionCount,
                    importedAdjustmentCount,
                    skippedCount,
                    file);
                return ReturnCodes.SUCCESS;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _cliDisplay.PrintFailure($"An error occurred while importing range sessions from '{file}'.");
                _logger.Error(ex, "An error occurred while importing range sessions from '{csvFileName}'.", file);
                return ReturnCodes.RANGE_SESSION_CSV_FILE_READ_FAILURE;
            }
        }

        static async Task<CsvDocument> LoadCsvAsync(string csvFileName, CancellationToken cancellationToken)
        {
            CsvConfiguration config = new(CultureInfo.InvariantCulture);
            using StreamReader reader = new(csvFileName);
            using CsvReader csv = new(reader, config);
            if (!await csv.ReadAsync().ConfigureAwait(false))
            {
                throw new InvalidDataException("The CSV file does not contain a header row.");
            }

            csv.ReadHeader();
            string[] headers = csv.HeaderRecord ?? [];
            if (headers.Length == 0)
            {
                throw new InvalidDataException("The CSV file does not contain any columns.");
            }

            int importEventIdColumnIndex = GetExactColumnIndex(headers, ImportEventIdColumnName);
            List<string[]> rows = [];
            while (await csv.ReadAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (csv.Parser.Count != headers.Length)
                {
                    throw new InvalidDataException("A CSV record does not match the header column count.");
                }

                string[] fields = new string[headers.Length];
                for (int i = 0; i < headers.Length; i++)
                {
                    fields[i] = csv.GetField(i) ?? string.Empty;
                }

                rows.Add(fields);
            }

            return new CsvDocument(headers, rows, importEventIdColumnIndex);
        }

        static int GetRequiredColumnIndex(string[] headers, string columnName)
        {
            int index = GetOptionalColumnIndex(headers, columnName);
            return index >= 0
                ? index
                : throw new InvalidDataException($"The CSV is missing the required '{columnName}' column.");
        }

        static int GetOptionalColumnIndex(string[] headers, string columnName)
        {
            string normalizedColumnName = NormalizeHeader(columnName);
            int[] matches = headers.Select((header, index) => (header, index))
                .Where(header => NormalizeHeader(header.header) == normalizedColumnName)
                .Select(header => header.index)
                .ToArray();
            return matches.Length switch
            {
                0 => -1,
                1 => matches[0],
                _ => throw new InvalidDataException($"The CSV contains multiple '{columnName}' columns.")
            };
        }

        static int GetExactColumnIndex(string[] headers, string columnName)
        {
            int[] matches = headers.Select((header, index) => (header, index))
                .Where(header => string.Equals(header.header, columnName, StringComparison.OrdinalIgnoreCase))
                .Select(header => header.index)
                .ToArray();
            return matches.Length switch
            {
                0 => -1,
                1 => matches[0],
                _ => throw new InvalidDataException($"The CSV contains multiple '{columnName}' columns.")
            };
        }

        static string NormalizeHeader(string header) => header.Replace("_", string.Empty).ToLowerInvariant();

        static string? GetOptionalField(string[] row, int columnIndex) =>
            columnIndex >= 0 ? row[columnIndex] : null;

        static async Task ReplaceCsvAtomicallyAsync(string file,
                                                    string[] headers,
                                                    IReadOnlyList<string[]> rows,
                                                    CancellationToken cancellationToken)
        {
            string fullPath = Path.GetFullPath(file);
            string directory = Path.GetDirectoryName(fullPath)!;
            string temporaryFile = Path.Combine(directory, $".{Path.GetFileName(file)}.{Path.GetRandomFileName()}.tmp");
            try
            {
                await using (FileStream stream = new(temporaryFile, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    using StreamWriter writer = new(stream, new UTF8Encoding(false), leaveOpen: true);
                    using (CsvWriter csv = new(writer, new CsvConfiguration(CultureInfo.InvariantCulture), leaveOpen: true))
                    {
                        foreach (string header in headers)
                        {
                            csv.WriteField(header);
                        }

                        csv.NextRecord();
                        foreach (string[] row in rows)
                        {
                            foreach (string field in row)
                            {
                                csv.WriteField(field);
                            }

                            csv.NextRecord();
                        }
                    }

                    await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
                    await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                }

                File.Move(temporaryFile, fullPath, true);
            }
            finally
            {
                if (File.Exists(temporaryFile))
                {
                    File.Delete(temporaryFile);
                }
            }
        }

        sealed record CsvDocument(string[] Headers, List<string[]> Rows, int ImportEventIdColumnIndex);
    }
}