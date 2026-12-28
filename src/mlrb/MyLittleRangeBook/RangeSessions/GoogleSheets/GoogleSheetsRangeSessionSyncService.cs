using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using Fisher;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.RangeSessions.GoogleSheets
{
    public sealed class GoogleSheetsRangeSessionSyncService : IGoogleSheetsRangeSessionSyncService
    {
        const int EventIdColumnIndex = 10;
        const string EventDateFormat = "yyyy-MM-dd";
        readonly IGoogleSheetsRangeSessionExporter _exporter;
        readonly IGoogleSheetsSyncClient           _googleSheetsClient;
        readonly ILogger                          _logger;
        readonly IDocumentSession                 _session;
        readonly IRangeSessionEventWriter         _writer;

        public GoogleSheetsRangeSessionSyncService(IDocumentSession session,
                                                    IRangeSessionEventWriter writer,
                                                    IGoogleSheetsRangeSessionExporter exporter,
                                                    IGoogleSheetsSyncClient googleSheetsClient,
                                                    ILogger logger)
        {
            _session             = session;
            _writer              = writer;
            _exporter            = exporter;
            _googleSheetsClient  = googleSheetsClient;
            _logger              = logger;
        }

        public async Task<Result<GoogleSheetsSyncSummary>> SyncAsync(string spreadsheetId,
                                                                      CancellationToken cancellationToken = default)
        {
            GoogleSheetsAccessLog.BeginSync();
            _logger.Information("Starting Google Sheets range-session sync {GoogleSyncId} with workbook {SpreadsheetId}.",
                                GoogleSheetsAccessLog.SyncId, spreadsheetId);

            try
            {
                Result<GoogleSheetsSyncSummary> result = await SyncCoreAsync(spreadsheetId, cancellationToken)
                    .ConfigureAwait(false);
                LogSyncResult(result);
                return result;
            }
            catch (OperationCanceledException)
            {
                _logger.Information("Google Sheets range-session sync {GoogleSyncId} was canceled.",
                                    GoogleSheetsAccessLog.SyncId);
                throw;
            }
            catch (Exception ex)
            {
                LogException(ex);
                throw;
            }
            finally
            {
                _logger.Debug("Finished Google Sheets range-session sync {GoogleSyncId}.", GoogleSheetsAccessLog.SyncId);
            }
        }

        void LogSyncResult(Result<GoogleSheetsSyncSummary> result)
        {
            if (result.IsSuccess)
            {
                GoogleSheetsSyncSummary summary = result.Value;
                _logger.Information(
                    "Google Sheets range-session sync results: exported {ExportedRangeSessions} range sessions " +
                    "and {ExportedRoundCountAdjustments} round-count adjustments; imported {ImportedRangeSessions} " +
                    "range sessions and {ImportedRoundCountAdjustments} round-count adjustments; reconciled " +
                    "{ReconciledRows} rows; {WarningCount} warnings: {Warnings} (sync {GoogleSyncId})",
                    summary.ExportedRangeSessions,
                    summary.ExportedRoundCountAdjustments,
                    summary.ImportedRangeSessions,
                    summary.ImportedRoundCountAdjustments,
                    summary.ReconciledRows,
                    summary.Warnings.Count,
                    string.Join(Environment.NewLine, summary.Warnings),
                    GoogleSheetsAccessLog.SyncId);
                return;
            }

            _logger.Error("Google Sheets range-session sync results: failed with {ErrorCount} errors: {Errors} " +
                          "(sync {GoogleSyncId})",
                          result.Errors.Count,
                          string.Join(Environment.NewLine, result.Errors.Select(ToLogText)),
                          GoogleSheetsAccessLog.SyncId);
        }

        static string ToLogText(IError error) => error is SheetContentError
            ? "Details are not logged because they may contain sheet contents."
            : error.Message;

        // Exception messages can quote sheet contents, so only the type and location are logged.
        void LogException(Exception exception) =>
            _logger.Error("Google Sheets range-session sync {GoogleSyncId} failed with {ExceptionType}{NewLine}{StackTrace}",
                          GoogleSheetsAccessLog.SyncId, exception.GetType().Name, Environment.NewLine,
                          exception.StackTrace);

        static IEnumerable<IError> AsSheetContentErrors(IEnumerable<IError> errors) =>
            errors.Select(error => new SheetContentError(error.Message));

        async Task<Result<GoogleSheetsSyncSummary>> SyncCoreAsync(string spreadsheetId,
                                                                    CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(spreadsheetId))
            {
                return Result.Fail<GoogleSheetsSyncSummary>("A Google spreadsheet ID is required.");
            }

            try
            {
                Result<IReadOnlyList<GoogleSheetsSyncEventRow>> exportResult =
                    await _exporter.ExportAsync(_session, cancellationToken).ConfigureAwait(false);
                if (exportResult.IsFailed)
                {
                    return Result.Fail<GoogleSheetsSyncSummary>(AsSheetContentErrors(exportResult.Errors));
                }

                Result<GoogleSheetsWorkbook> workbookResult = await _googleSheetsClient
                    .ReadWorkbookAsync(spreadsheetId, cancellationToken)
                    .ConfigureAwait(false);
                if (workbookResult.IsFailed)
                {
                    return Result.Fail<GoogleSheetsSyncSummary>(workbookResult.Errors);
                }

                Guid correlationId = Guid.CreateVersion7();
                Result<SyncWorkspace> planResult = BuildWorkspace(workbookResult.Value,
                                                                  exportResult.Value,
                                                                  correlationId);
                if (planResult.IsFailed)
                {
                    return Result.Fail<GoogleSheetsSyncSummary>(planResult.Errors);
                }

                SyncWorkspace workspace = planResult.Value;
                IReadOnlyList<GoogleSheetsWorksheetUpdate> firstUpdates = workspace.GetUpdates();
                if (firstUpdates.Count > 0)
                {
                    Result applyResult = await _googleSheetsClient.ApplyUpdatesAsync(spreadsheetId,
                                                                                      firstUpdates,
                                                                                      cancellationToken)
                        .ConfigureAwait(false);
                    if (applyResult.IsFailed)
                    {
                        return Result.Fail<GoogleSheetsSyncSummary>(applyResult.Errors);
                    }
                }

                workspace.MarkApplied();

                int importedSessions = 0;
                int importedAdjustments = 0;
                if (workspace.Imports.Count > 0)
                {
                    Result<IReadOnlyList<RangeSessionImportOutcome>> importResult = await _writer
                        .ImportFromCsvAsync(workspace.Imports.Select(item => item.Request), cancellationToken)
                        .ConfigureAwait(false);
                    if (importResult.IsFailed)
                    {
                        return Result.Fail<GoogleSheetsSyncSummary>(AsSheetContentErrors(importResult.Errors));
                    }

                    // The rows are now permanent events. Cancelling before their IDs reach the workbook would make the
                    // next sync import them again, so the write-back always runs.
                    Result<IReadOnlyList<GoogleSheetsSyncEventRow>> updatedExportResult =
                        await _exporter.ExportAsync(_session, CancellationToken.None).ConfigureAwait(false);
                    if (updatedExportResult.IsFailed)
                    {
                        _logger.Error("Imported Google Sheets rows were committed to the event store, but their event " +
                                      "IDs could not be read back (sync {GoogleSyncId}).", GoogleSheetsAccessLog.SyncId);
                        return Result.Fail<GoogleSheetsSyncSummary>(new SheetContentError(
                            "Imported events were saved, but their IDs could not be read back for Sheets write-back. " +
                            "A retry may import the rows again. " +
                            string.Join(Environment.NewLine, updatedExportResult.Errors.Select(error => error.Message))));
                    }

                    Dictionary<Guid, GoogleSheetsSyncEventRow> updatedRows = updatedExportResult.Value
                        .ToDictionary(row => row.EventId);
                    IReadOnlyList<RangeSessionImportOutcome> outcomes = importResult.Value;
                    if (outcomes.Count != workspace.Imports.Count)
                    {
                        return Result.Fail<GoogleSheetsSyncSummary>(
                            "Imported events were saved, but the importer returned an unexpected number of outcomes. " +
                            "A retry may import the rows again.");
                    }

                    HashSet<Guid> returnedEventIds = [];
                    for (int i = 0; i < outcomes.Count; i++)
                    {
                        RangeSessionImportOutcome outcome = outcomes[i];
                        if (outcome.EventId == Guid.Empty || !returnedEventIds.Add(outcome.EventId))
                        {
                            return Result.Fail<GoogleSheetsSyncSummary>(
                                "Imported events were saved, but the importer returned an empty or repeated event ID. " +
                                "A retry may import the rows again.");
                        }

                        if (!outcome.Imported)
                        {
                            workspace.Warnings.Add(
                                $"Row {workspace.Imports[i].Row.DisplayLocation} was already imported and was not changed.");
                            continue;
                        }

                        RangeSessionImportKind expectedKind = workspace.Imports[i].Request.RangeSessionEvent.RoundsFired < 0
                            ? RangeSessionImportKind.RoundCountAdjustment
                            : RangeSessionImportKind.RangeSession;
                        if (outcome.Kind != expectedKind)
                        {
                            return Result.Fail<GoogleSheetsSyncSummary>(
                                "Imported events were saved, but the importer returned an unexpected event kind. " +
                                "A retry may import the rows again.");
                        }

                        if (!updatedRows.TryGetValue(outcome.EventId, out GoogleSheetsSyncEventRow? updatedRow))
                        {
                            return Result.Fail<GoogleSheetsSyncSummary>(
                                $"Imported event {outcome.EventId} was not found in the event stream projection. " +
                                "A retry may import the row again.");
                        }

                        workspace.Imports[i].Row.SetEvent(updatedRow);
                        if (outcome.Kind == RangeSessionImportKind.RoundCountAdjustment)
                        {
                            importedAdjustments++;
                        }
                        else
                        {
                            importedSessions++;
                        }
                    }

                    workspace.SortRows();
                    IReadOnlyList<GoogleSheetsWorksheetUpdate> finalUpdates = workspace.GetUpdates();
                    if (finalUpdates.Count > 0)
                    {
                        Result finalApplyResult = await _googleSheetsClient.ApplyUpdatesAsync(
                                spreadsheetId,
                                finalUpdates,
                                CancellationToken.None)
                            .ConfigureAwait(false);
                        if (finalApplyResult.IsFailed)
                        {
                            _logger.Error("Imported Google Sheets rows were committed to the event store, but the " +
                                          "event IDs could not be written back to the spreadsheet.");
                            return Result.Fail<GoogleSheetsSyncSummary>(
                                "Imported events were saved, but the spreadsheet could not be updated with their IDs. " +
                                "A retry may import the rows again. " +
                                string.Join(Environment.NewLine,
                                            finalApplyResult.Errors.Select(error => error.Message)));
                        }
                    }
                }

                int exportedSessions = exportResult.Value.Count(row =>
                    row.IsActive && row.Kind == GoogleSheetsSyncEventKind.RangeSession);
                int exportedAdjustments = exportResult.Value.Count(row =>
                    row.IsActive && row.Kind == GoogleSheetsSyncEventKind.RoundCountAdjustment);
                GoogleSheetsSyncSummary summary = new(exportedSessions,
                                                       exportedAdjustments,
                                                       importedSessions,
                                                       importedAdjustments,
                                                       workspace.ReconciledRows,
                                                       workspace.Warnings.ToArray());
                return Result.Ok(summary);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                LogException(ex);
                return Result.Fail<GoogleSheetsSyncSummary>(new SheetContentError(ex.ToError().Message));
            }
        }

        static Result<SyncWorkspace> BuildWorkspace(GoogleSheetsWorkbook workbook,
                                                     IReadOnlyList<GoogleSheetsSyncEventRow> eventRows,
                                                     Guid correlationId)
        {
            Dictionary<Guid, GoogleSheetsSyncEventRow> recordsByEventId = eventRows
                .GroupBy(row => row.EventId)
                .ToDictionary(group => group.Key, group => group.OrderByDescending(row => row.IsActive).First());
            Dictionary<Guid, GoogleSheetsSyncEventRow> recordsById = recordsByEventId.Values
                .GroupBy(row => row.Id)
                .ToDictionary(group => group.Key, group => group.OrderByDescending(row => row.IsActive).First());
            SyncWorkspace workspace = new(workbook.Worksheets.Select(worksheet => worksheet.SheetId));

            foreach (GoogleSheetsWorksheet worksheet in workbook.Worksheets.Where(sheet => IsYearTab(sheet.Title)))
            {
                WorksheetState state = new(worksheet.SheetId,
                                           worksheet.Title,
                                           worksheet.Rows.Select(NormalizeCells).ToArray());
                if (worksheet.Rows.Count > 0)
                {
                    IReadOnlyList<string> header = NormalizeCells(worksheet.Rows[0]);
                    if (worksheet.Rows[0].Count > GoogleSheetsSyncSchema.Headers.Count ||
                        !header.SequenceEqual(GoogleSheetsSyncSchema.Headers, StringComparer.Ordinal))
                    {
                        return Result.Fail<SyncWorkspace>(
                            $"Worksheet '{worksheet.Title}' has headers that do not match the CSV export schema. " +
                            "No spreadsheet changes were made.");
                    }

                    for (int rowIndex = 1; rowIndex < worksheet.Rows.Count; rowIndex++)
                    {
                        string[] cells = NormalizeCells(worksheet.Rows[rowIndex]);
                        if (cells.All(string.IsNullOrWhiteSpace))
                        {
                            continue;
                        }

                        state.Rows.Add(new PlannedRow(cells, worksheet.Title, rowIndex + 1));
                    }
                }

                workspace.Worksheets.Add(worksheet.Title, state);
            }

            List<PlannedRow> allRows = workspace.Worksheets.Values.SelectMany(sheet => sheet.Rows).ToList();
            HashSet<PlannedRow> duplicateRows = FindDuplicateMarkerRows(allRows, workspace.Warnings);
            HashSet<Guid> representedEventIds = [];

            foreach (PlannedRow row in allRows.OrderByDescending(row => row.HasExplicitIdentifier))
            {
                row.TryGetDate(out DateOnly eventDate);
                if (row.HasParsedDate)
                {
                    row.EventDate = eventDate;
                    row.TargetYear = eventDate.Year;
                }

                if (duplicateRows.Contains(row))
                {
                    if (TryParseGuid(row[EventIdColumnIndex], out Guid duplicateId) &&
                        recordsByEventId.ContainsKey(duplicateId))
                    {
                        representedEventIds.Add(duplicateId);
                    }

                    continue;
                }

                string marker = row[EventIdColumnIndex].Trim();
                if (marker.Length > 0)
                {
                    if (TryParseGuid(marker, out Guid markerId) && recordsByEventId.TryGetValue(markerId, out
                            GoogleSheetsSyncEventRow? markedRecord))
                    {
                        Result reconcileResult = ReconcileKnownRow(workspace,
                                                                   row,
                                                                   markedRecord,
                                                                   representedEventIds);
                        if (reconcileResult.IsFailed)
                        {
                            workspace.Conflicts.AddRange(reconcileResult.Errors.Select(error => error.Message));
                        }

                        continue;
                    }

                    TryQueueImport(workspace, row, correlationId);
                    continue;
                }

                string exportedId = row[0].Trim();
                // Workbooks synced by earlier versions hold the event ID in the Id column.
                if (TryParseExportedId(exportedId, out Guid parsedId) &&
                    (recordsById.TryGetValue(parsedId, out GoogleSheetsSyncEventRow? idRecord) ||
                     recordsByEventId.TryGetValue(parsedId, out idRecord)))
                {
                    Result reconcileResult = ReconcileKnownRow(workspace, row, idRecord, representedEventIds);
                    if (reconcileResult.IsFailed)
                    {
                        workspace.Conflicts.AddRange(reconcileResult.Errors.Select(error => error.Message));
                    }

                    continue;
                }

                if (exportedId.Length == 0)
                {
                    if (TryParseImportData(row, out ParsedImportData? parsedData, out _))
                    {
                        GoogleSheetsSyncEventRow[] matchingRows = recordsByEventId.Values
                            .Where(record => record.IsActive && Matches(record, parsedData!))
                            .ToArray();
                        if (matchingRows.Length == 1)
                        {
                            Result reconcileResult = ReconcileKnownRow(workspace,
                                                                       row,
                                                                       matchingRows[0],
                                                                       representedEventIds);
                            if (reconcileResult.IsFailed)
                            {
                                workspace.Conflicts.AddRange(reconcileResult.Errors.Select(error => error.Message));
                            }

                            continue;
                        }

                        if (matchingRows.Length > 1)
                        {
                            workspace.Warnings.Add(
                                $"Row {row.DisplayLocation} matches multiple local events and was skipped; assign an ID to resolve it.");
                            continue;
                        }
                    }
                }

                TryQueueImport(workspace, row, correlationId);
            }

            if (workspace.Conflicts.Count > 0)
            {
                return Result.Fail<SyncWorkspace>(string.Join(Environment.NewLine, workspace.Conflicts));
            }

            foreach (GoogleSheetsSyncEventRow record in eventRows.Where(row => row.IsActive))
            {
                if (!representedEventIds.Add(record.EventId))
                {
                    continue;
                }

                string title = record.EventDate.Year.ToString("D4", CultureInfo.InvariantCulture);
                WorksheetState target = workspace.Worksheets.TryGetValue(title, out WorksheetState? existing)
                    ? existing!
                    : AddWorksheet(workspace, record.EventDate.Year);
                target.Rows.Add(new PlannedRow(Serialize(record), target.Title, 0, record));
            }

            MoveRowsToEventYear(workspace);
            workspace.SortRows();
            return Result.Ok(workspace);
        }

        static Result ReconcileKnownRow(SyncWorkspace workspace,
                                        PlannedRow row,
                                        GoogleSheetsSyncEventRow record,
                                        HashSet<Guid> representedEventIds)
        {
            if (!representedEventIds.Add(record.EventId))
            {
                workspace.Warnings.Add(
                    $"Row {row.DisplayLocation} identifies an event already represented by another row and was skipped.");
                return Result.Ok();
            }

            if (!record.IsActive)
            {
                workspace.RemoveRow(row);
                workspace.ReconciledRows++;
                return Result.Ok();
            }

            if (!TryParseImportData(row, out ParsedImportData? parsedData, out _) ||
                !Matches(record, parsedData))
            {
                return Result.Fail(
                    $"Worksheet row {row.DisplayLocation} conflicts with local event {record.EventId}; " +
                    "correct the sheet row to match the app and rerun sync.");
            }

            row.SetEvent(record);
            row.TargetYear = record.EventDate.Year;
            workspace.ReconciledRows++;
            return Result.Ok();
        }

        static void TryQueueImport(SyncWorkspace workspace, PlannedRow row, Guid correlationId)
        {
            if (!TryParseImportData(row, out ParsedImportData? parsed, out string error))
            {
                workspace.Warnings.Add($"Row {row.DisplayLocation} was skipped: {error}");
                return;
            }

            DateTimeOffset occurredUtc = DateTimeOffset.UtcNow;
            SimpleRangeSessionCreatedFromCli rangeSessionEvent = new(Guid.Empty,
                                                                     correlationId,
                                                                     correlationId,
                                                                     parsed.EventDate,
                                                                     parsed.FirearmName,
                                                                     parsed.RangeName,
                                                                     parsed.RoundsFired,
                                                                     parsed.AmmoDescription,
                                                                     parsed.Notes,
                                                                     occurredUtc);
            workspace.Imports.Add(new PlannedImport(row,
                                                    new RangeSessionImportRequest(null, rangeSessionEvent)));
            row.TargetYear = parsed.EventDate.Year;
            row.EventDate = parsed.EventDate;
        }

        static bool TryParseImportData(PlannedRow row,
                                       [NotNullWhen(true)] out ParsedImportData? parsed,
                                       out string error)
        {
            parsed = null;
            if (!row.TryGetDate(out DateOnly eventDate))
            {
                error = "EventDate is missing or invalid.";
                return false;
            }

            string firearmName = row[3].Trim();
            if (firearmName.Length == 0)
            {
                error = "FirearmName is required.";
                return false;
            }

            if (!int.TryParse(row[5].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int roundsFired))
            {
                error = "RoundsFired must be a whole number.";
                return false;
            }

            parsed = new ParsedImportData(eventDate,
                                         firearmName,
                                         row[4].Trim(),
                                         roundsFired,
                                         NormalizeOptional(row[6]),
                                         NormalizeOptional(row[7]));
            error = string.Empty;
            return true;
        }

        static bool Matches(GoogleSheetsSyncEventRow record, ParsedImportData data)
        {
            return record.EventDate == data.EventDate &&
                   string.Equals(record.FirearmName.Trim(), data.FirearmName, StringComparison.Ordinal) &&
                   record.RoundsFired == data.RoundsFired &&
                   string.Equals(NormalizeOptional(record.AmmoDescription), data.AmmoDescription,
                                 StringComparison.Ordinal) &&
                   string.Equals(NormalizeOptional(record.Notes), data.Notes, StringComparison.Ordinal) &&
                   (record.Kind == GoogleSheetsSyncEventKind.RoundCountAdjustment ||
                    string.Equals(record.RangeName.Trim(), data.RangeName, StringComparison.Ordinal));
        }

        static HashSet<PlannedRow> FindDuplicateMarkerRows(IEnumerable<PlannedRow> rows,
                                                            List<string> warnings)
        {
            IGrouping<string, PlannedRow>[] duplicateGroups = rows
                .Where(row => !string.IsNullOrWhiteSpace(row[EventIdColumnIndex]))
                .GroupBy(row => GetMarkerKey(row[EventIdColumnIndex]), StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1)
                .ToArray();
            HashSet<PlannedRow> duplicateRows = [];
            foreach (IGrouping<string, PlannedRow> group in duplicateGroups)
            {
                PlannedRow[] duplicates = group.ToArray();
                foreach (PlannedRow row in duplicates)
                {
                    duplicateRows.Add(row);
                }

                warnings.Add($"Duplicate ID rows were skipped: {string.Join(", ", duplicates.Select(row => row.DisplayLocation))}.");
            }

            return duplicateRows;
        }

        static string GetMarkerKey(string marker) => TryParseGuid(marker, out Guid eventId)
            ? eventId.ToString("N")
            : marker.Trim();

        static void MoveRowsToEventYear(SyncWorkspace workspace)
        {
            foreach (WorksheetState source in workspace.Worksheets.Values.ToArray())
            {
                foreach (PlannedRow row in source.Rows.ToArray())
                {
                    if (row.TargetYear is not int targetYear ||
                        string.Equals(source.Title, targetYear.ToString("D4", CultureInfo.InvariantCulture),
                                      StringComparison.Ordinal))
                    {
                        continue;
                    }

                    source.Rows.Remove(row);
                    WorksheetState target = TryGetWorksheet(workspace, targetYear, out WorksheetState? existing)
                        ? existing!
                        : AddWorksheet(workspace, targetYear);
                    target.Rows.Add(row);
                    row.SheetTitle = target.Title;
                }
            }
        }

        static WorksheetState AddWorksheet(SyncWorkspace workspace, int year)
        {
            string title = year.ToString("D4", CultureInfo.InvariantCulture);
            int sheetId;
            do
            {
                sheetId = RandomNumberGenerator.GetInt32(1, int.MaxValue);
            } while (!workspace.SheetIds.Add(sheetId));

            WorksheetState state = new(sheetId, title, [], true);
            workspace.Worksheets.Add(title, state);
            return state;
        }

        static bool TryGetWorksheet(SyncWorkspace workspace, int year, out WorksheetState? worksheet) =>
            workspace.Worksheets.TryGetValue(year.ToString("D4", CultureInfo.InvariantCulture), out worksheet);

        static bool IsYearTab(string title) => title.Length == 4 &&
                                               int.TryParse(title, NumberStyles.None, CultureInfo.InvariantCulture,
                                                            out int year) &&
                                               year is >= 1 and <= 9999;

        static string[] Serialize(GoogleSheetsSyncEventRow row) =>
        [
            MlrbId.FromExistingGuid(row.Id).ToUlidString(),
            row.RowId.ToString(CultureInfo.InvariantCulture),
            row.EventDate.ToString(EventDateFormat, CultureInfo.InvariantCulture),
            row.FirearmName,
            row.RangeName,
            row.RoundsFired.ToString(CultureInfo.InvariantCulture),
            row.AmmoDescription ?? string.Empty,
            row.Notes ?? string.Empty,
            row.Created.ToString("O", CultureInfo.InvariantCulture),
            row.Modified.ToString("O", CultureInfo.InvariantCulture),
            row.EventId.ToString("D")
        ];

        static string[] NormalizeCells(IReadOnlyList<string> cells)
        {
            string[] normalized = new string[GoogleSheetsSyncSchema.Headers.Count];
            for (int i = 0; i < normalized.Length && i < cells.Count; i++)
            {
                normalized[i] = cells[i];
            }

            return normalized;
        }

        static string? NormalizeOptional(string? value)
        {
            string trimmed = value?.Trim() ?? string.Empty;
            return trimmed.Length == 0 ? null : trimmed;
        }

        static bool TryParseGuid(string value, out Guid eventId) =>
            Guid.TryParse(value.Trim(), out eventId) && eventId != Guid.Empty;

        static bool TryParseExportedId(string value, out Guid id)
        {
            if (Guid.TryParse(value, out id) && id != Guid.Empty)
            {
                return true;
            }

            try
            {
                MlrbId parsed = MlrbId.FromString(value);
                if (string.Equals(parsed.ToUlidString(), value.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    id = parsed.ToGuid();
                    return id != Guid.Empty;
                }
            }
            catch (ArgumentException)
            {
                // A non-ULID Id value is treated as an external source ID.
            }

            id = Guid.Empty;
            return false;
        }

        sealed record ParsedImportData(DateOnly EventDate,
                                       string FirearmName,
                                       string RangeName,
                                       int RoundsFired,
                                       string? AmmoDescription,
                                       string? Notes);

        sealed class PlannedImport(PlannedRow row, RangeSessionImportRequest request)
        {
            public PlannedRow Row { get; } = row;
            public RangeSessionImportRequest Request { get; } = request;
        }

        sealed class PlannedRow(string[] cells, string sheetTitle, int originalRowNumber,
                                GoogleSheetsSyncEventRow? eventRow = null)
        {
            readonly string[] _cells = cells;

            public string SheetTitle { get; set; } = sheetTitle;
            public int OriginalRowNumber { get; } = originalRowNumber;
            public DateOnly? EventDate { get; set; } = eventRow?.EventDate;
            public int? TargetYear { get; set; } = eventRow?.EventDate.Year;
            public int OriginalOrder { get; set; } = originalRowNumber;
            public string DisplayLocation => $"'{SheetTitle}'!row {OriginalRowNumber}";
            public bool HasExplicitIdentifier =>
                !string.IsNullOrWhiteSpace(this[0]) || !string.IsNullOrWhiteSpace(this[EventIdColumnIndex]);
            public string this[int index] => _cells[index];
            public IReadOnlyList<string> Cells => _cells;
            public bool HasParsedDate { get; private set; }

            public bool TryGetDate(out DateOnly eventDate)
            {
                string value = this[2].Trim();
                if (DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out eventDate))
                {
                    HasParsedDate = true;
                    return true;
                }

                if (DateTime.TryParse(value,
                                      CultureInfo.InvariantCulture,
                                      DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.RoundtripKind,
                                      out DateTime parsedDate))
                {
                    eventDate = DateOnly.FromDateTime(parsedDate);
                    HasParsedDate = true;
                    return true;
                }

                if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double serialDate) &&
                    serialDate is >= 0 and <= 2958465)
                {
                    eventDate = DateOnly.FromDateTime(DateTime.FromOADate(serialDate));
                    HasParsedDate = true;
                    return true;
                }

                eventDate = default;
                HasParsedDate = false;
                return false;
            }

            public void SetEvent(GoogleSheetsSyncEventRow row)
            {
                EventDate = row.EventDate;
                TargetYear = row.EventDate.Year;
                string[] serialized = Serialize(row);
                Array.Copy(serialized, _cells, serialized.Length);
            }
        }

        sealed class WorksheetState(int? sheetId,
                                    string title,
                                    IReadOnlyList<IReadOnlyList<string>> originalRows,
                                    bool isNew = false)
        {
            public int? SheetId { get; } = sheetId;
            public string Title { get; } = title;
            public bool IsNew { get; private set; } = isNew;
            public IReadOnlyList<IReadOnlyList<string>> OriginalRows { get; private set; } = originalRows;
            public List<PlannedRow> Rows { get; } = [];

            public void MarkApplied(IReadOnlyList<IReadOnlyList<string>> rows)
            {
                OriginalRows = rows.Select(row => (IReadOnlyList<string>)row.ToArray()).ToArray();
                IsNew = false;
            }
        }

        sealed class SyncWorkspace(IEnumerable<int> existingSheetIds)
        {
            public Dictionary<string, WorksheetState> Worksheets { get; } = new(StringComparer.Ordinal);
            public HashSet<int> SheetIds { get; } = existingSheetIds.ToHashSet();
            public List<PlannedImport> Imports { get; } = [];
            public List<string> Warnings { get; } = [];
            public List<string> Conflicts { get; } = [];
            public int ReconciledRows { get; set; }
            public void RemoveRow(PlannedRow row)
            {
                if (Worksheets.TryGetValue(row.SheetTitle, out WorksheetState? worksheet))
                {
                    worksheet.Rows.Remove(row);
                }
            }

            public void SortRows()
            {
                foreach (WorksheetState worksheet in Worksheets.Values)
                {
                    worksheet.Rows.Sort((left, right) =>
                    {
                        int dateCompare = Nullable.Compare(left.EventDate, right.EventDate);
                        if (dateCompare != 0)
                        {
                            if (left.EventDate is null)
                            {
                                return 1;
                            }

                            if (right.EventDate is null)
                            {
                                return -1;
                            }

                            return dateCompare;
                        }

                        int rowIdCompare = ParseRowId(left[1]).CompareTo(ParseRowId(right[1]));
                        return rowIdCompare != 0 ? rowIdCompare : left.OriginalOrder.CompareTo(right.OriginalOrder);
                    });
                }
            }

            public IReadOnlyList<GoogleSheetsWorksheetUpdate> GetUpdates()
            {
                List<GoogleSheetsWorksheetUpdate> updates = [];
                foreach (WorksheetState worksheet in Worksheets.Values)
                {
                    IReadOnlyList<IReadOnlyList<string>> rows = BuildRows(worksheet);
                    if (!worksheet.IsNew && RowsEqual(worksheet.OriginalRows, rows))
                    {
                        continue;
                    }

                    updates.Add(new GoogleSheetsWorksheetUpdate(worksheet.Title,
                                                               worksheet.SheetId,
                                                               worksheet.IsNew,
                                                               Math.Max(worksheet.OriginalRows.Count, rows.Count),
                                                               rows));
                }

                return updates;
            }

            public void MarkApplied()
            {
                foreach (WorksheetState worksheet in Worksheets.Values)
                {
                    worksheet.MarkApplied(BuildRows(worksheet));
                }
            }

            static IReadOnlyList<IReadOnlyList<string>> BuildRows(WorksheetState worksheet)
            {
                List<IReadOnlyList<string>> rows = [GoogleSheetsSyncSchema.Headers];
                rows.AddRange(worksheet.Rows.Select(row => row.Cells));
                return rows;
            }

            static bool RowsEqual(IReadOnlyList<IReadOnlyList<string>> left,
                                  IReadOnlyList<IReadOnlyList<string>> right)
            {
                if (left.Count != right.Count)
                {
                    return false;
                }

                for (int row = 0; row < left.Count; row++)
                {
                    if (!left[row].SequenceEqual(right[row], StringComparer.Ordinal))
                    {
                        return false;
                    }
                }

                return true;
            }

            static int ParseRowId(string value) =>
                int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int rowId)
                    ? rowId
                    : int.MaxValue;
        }
    }
}