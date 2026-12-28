using Fisher;

namespace MyLittleRangeBook.RangeSessions.GoogleSheets
{
    public static class GoogleSheetsSyncSchema
    {
        public const string EventIdColumnName = "mlrb_event_id";

        public static IReadOnlyList<string> Headers { get; } = Array.AsReadOnly<string>(
             [
                 "Id",
                 "RowId",
                 "EventDate",
                 "FirearmName",
                 "RangeName",
                 "RoundsFired",
                 "AmmoDescription",
                 "Notes",
                 "Created",
                 "Modified",
                 EventIdColumnName
             ]);
    }

    public static class GoogleSheetsSyncConfiguration
    {
        public const string SectionName      = "GoogleSheets";
        public const string SpreadsheetIdKey = "SpreadsheetId";

        public static bool TryNormalizeSpreadsheetId(string value, out string spreadsheetId)
        {
            spreadsheetId = string.Empty;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            string trimmed = value.Trim();
            if (Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri))
            {
                string[] segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
                int spreadsheetPathIndex = Array.FindIndex(
                                                           segments,
                                                           segment => string.Equals(segment, "spreadsheets", StringComparison.OrdinalIgnoreCase));
                int index = spreadsheetPathIndex < 0
                                ? -1
                                : Array.FindIndex(segments,
                                                  spreadsheetPathIndex + 1,
                                                  segment => string.Equals(segment, "d", StringComparison.OrdinalIgnoreCase));
                if (!string.Equals(uri.Host, "docs.google.com", StringComparison.OrdinalIgnoreCase) ||
                    index < 0                                                                       || index + 1 >= segments.Length)
                {
                    return false;
                }

                trimmed = segments[index + 1];
            }

            if (trimmed.Length == 0 ||
                trimmed.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('_' or '-')))
            {
                return false;
            }

            spreadsheetId = trimmed;
            return true;
        }
    }

    public enum GoogleSheetsSyncEventKind
    {
        RangeSession,
        RoundCountAdjustment
    }

    /// <param name="Id">
    ///     The range session's ID, or the event's ID for a round-count adjustment, which has no session.
    /// </param>
    /// <param name="EventId">The ID of the event that created the row.</param>
    public sealed record GoogleSheetsSyncEventRow(Guid                      Id,
                                                  Guid                      EventId,
                                                  int                       RowId,
                                                  DateOnly                  EventDate,
                                                  string                    FirearmName,
                                                  string                    RangeName,
                                                  int                       RoundsFired,
                                                  string?                   AmmoDescription,
                                                  string?                   Notes,
                                                  DateTimeOffset            Created,
                                                  DateTimeOffset            Modified,
                                                  bool                      IsActive,
                                                  GoogleSheetsSyncEventKind Kind);

    public sealed record GoogleSheetsWorksheet(int                                  SheetId,
                                               string                               Title,
                                               IReadOnlyList<IReadOnlyList<string>> Rows);

    public sealed record GoogleSheetsWorkbook(IReadOnlyList<GoogleSheetsWorksheet> Worksheets);

    public sealed record GoogleSheetsWorksheetUpdate(string                               Title,
                                                     int?                                 SheetId,
                                                     bool                                 Create,
                                                     int                                  ClearThroughRow,
                                                     IReadOnlyList<IReadOnlyList<string>> Rows);

    public interface IGoogleSheetsSyncClient
    {
        Task<Result<GoogleSheetsWorkbook>> ReadWorkbookAsync(string            spreadsheetId,
                                                             CancellationToken cancellationToken = default);

        Task<Result> ApplyUpdatesAsync(string                                     spreadsheetId,
                                       IReadOnlyList<GoogleSheetsWorksheetUpdate> updates,
                                       CancellationToken                          cancellationToken = default);
    }

    public interface IGoogleSheetsRangeSessionExporter
    {
        Task<Result<IReadOnlyList<GoogleSheetsSyncEventRow>>> ExportAsync(
            IDocumentSession  session,
            CancellationToken cancellationToken = default);
    }

    public interface IGoogleSheetsRangeSessionSyncService
    {
        Task<Result<GoogleSheetsSyncSummary>> SyncAsync(string            spreadsheetId,
                                                        CancellationToken cancellationToken = default);
    }

    public sealed record GoogleSheetsSyncSummary(int                   ExportedRangeSessions,
                                                 int                   ExportedRoundCountAdjustments,
                                                 int                   ImportedRangeSessions,
                                                 int                   ImportedRoundCountAdjustments,
                                                 int                   ReconciledRows,
                                                 IReadOnlyList<string> Warnings)
    {
        public bool IsComplete => Warnings.Count == 0;
    }
}