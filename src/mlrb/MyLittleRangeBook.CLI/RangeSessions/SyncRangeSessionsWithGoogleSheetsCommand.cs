using ConsoleAppFramework;
using FluentResults;
using JetBrains.Annotations;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.RangeSessions.GoogleSheets;

namespace MyLittleRangeBook.RangeSessions
{
    [RegisterCommands("rangesessions")]
    [UsedImplicitly]
    public sealed class SyncRangeSessionsWithGoogleSheetsCommand
    {
        readonly IGoogleSheetsAuthorization           _authorization;
        readonly ICliDisplay                          _cliDisplay;
        readonly IGoogleSheetsRangeSessionSyncService _syncService;
        readonly IGoogleSheetsWorkbookSettings        _workbookSettings;

        public SyncRangeSessionsWithGoogleSheetsCommand(ICliDisplay                          cliDisplay,
                                                        IGoogleSheetsRangeSessionSyncService syncService,
                                                        IGoogleSheetsAuthorization           authorization,
                                                        IGoogleSheetsWorkbookSettings        workbookSettings)
        {
            _cliDisplay       = cliDisplay;
            _syncService      = syncService;
            _authorization    = authorization;
            _workbookSettings = workbookSettings;
        }

        /// <summary>
        ///     Synchronizes range sessions with the configured Google Sheets workbook.
        /// </summary>
        [Command("sync-google-sheets")]
        [UsedImplicitly]
        public async Task<int> SyncAsync(CancellationToken cancellationToken = default)
        {
            _cliDisplay.PrintCommandHeader("Sync range sessions with Google Sheets");
            string spreadsheetId = _workbookSettings.SpreadsheetId;
            Result<GoogleSheetsAuthorizationStatus> status =
                await _authorization.GetStatusAsync(cancellationToken).ConfigureAwait(false);
            if (status.IsFailed)
            {
                _cliDisplay.PrintFailure(string.Join(Environment.NewLine, status.Errors.Select(error => error.Message)));
                return ReturnCodes.RANGE_SESSION_GOOGLE_SHEETS_SYNC_FAILURE;
            }

            if (status.Value.UsesFallbackStore)
            {
                _cliDisplay.PrintWarning("The OS credential store is unavailable; Google secrets use an encrypted file.");
            }

            if (spreadsheetId.Length == 0 || !status.Value.HasOAuthClient)
            {
                _cliDisplay.PrintFailure(
                                         "Google Sheets is not configured. Run 'mlrb config set google-sheets <workbook-url-or-id> <oauth-client-secrets-file>'.");
                return ReturnCodes.GOOGLE_SHEETS_NOT_CONFIGURED;
            }

            Result<GoogleSheetsSyncSummary> result = await _syncService.SyncAsync(spreadsheetId, cancellationToken)
                                                                       .ConfigureAwait(false);
            if (result.IsFailed)
            {
                string message = string.Join(Environment.NewLine, result.Errors.Select(error => error.Message));
                _cliDisplay.PrintFailure(message);
                return ReturnCodes.RANGE_SESSION_GOOGLE_SHEETS_SYNC_FAILURE;
            }

            GoogleSheetsSyncSummary summary = result.Value;
            foreach (string warning in summary.Warnings)
            {
                _cliDisplay.PrintWarning(warning);
            }

            _cliDisplay.PrintInfo(
                                  $"Exported {summary.ExportedRangeSessions} range sessions and {summary.ExportedRoundCountAdjustments} round-count adjustments; " +
                                  $"imported {summary.ImportedRangeSessions} range sessions and {summary.ImportedRoundCountAdjustments} adjustments; " +
                                  $"reconciled {summary.ReconciledRows} existing rows.");
            if (!summary.IsComplete)
            {
                _cliDisplay
                   .PrintFailure("Google Sheets sync completed with skipped or ambiguous rows; review the warnings and rerun.");
                return ReturnCodes.RANGE_SESSION_GOOGLE_SHEETS_SYNC_INCOMPLETE;
            }

            _cliDisplay.PrintSuccess("Google Sheets sync completed.");
            return ReturnCodes.SUCCESS;
        }
    }
}