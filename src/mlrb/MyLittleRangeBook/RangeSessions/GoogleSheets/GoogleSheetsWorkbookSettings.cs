using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using MyLittleRangeBook.Config;

namespace MyLittleRangeBook.RangeSessions.GoogleSheets
{
    /// <summary>Reports that saving would replace a different workbook, which the user has to confirm.</summary>
    public sealed class WorkbookReplacementError(string currentSpreadsheetId, string newSpreadsheetId)
        : Error("A different Google Sheets workbook is already configured. The next sync would write the full " +
                "range-session history to the new workbook and permanently import any rows already in it.")
    {
        public string CurrentSpreadsheetId { get; } = currentSpreadsheetId;
        public string NewSpreadsheetId     { get; } = newSpreadsheetId;
    }

    public interface IGoogleSheetsWorkbookSettings
    {
        /// <summary>The configured spreadsheet ID, or an empty string.</summary>
        string SpreadsheetId { get; }

        /// <summary>
        ///     Saves the workbook and returns its spreadsheet ID. Fails with a <see cref="WorkbookReplacementError" /> when
        ///     a different workbook is configured and <paramref name="replaceExisting" /> is false.
        /// </summary>
        Task<Result<string>> SaveAsync(string            workbookUrlOrId,
                                       bool              replaceExisting,
                                       CancellationToken cancellationToken = default);
    }

    public sealed class GoogleSheetsWorkbookSettings : IGoogleSheetsWorkbookSettings
    {
        const    string                Key = $"{GoogleSheetsSyncConfiguration.SectionName}:{GoogleSheetsSyncConfiguration.SpreadsheetIdKey}";
        const    string                LegacyOAuthClientFileKey = "OAuthClientSecretsFile";
        readonly IConfiguration        _configuration;
        readonly AppSettingsFileEditor _editor;
        readonly ILogger               _logger;

        public GoogleSheetsWorkbookSettings(IConfiguration configuration, ILogger logger)
            : this(configuration, logger, Config.ConfigurationExtensions.DefaultAppSettingsFile.FullName) { }

        public GoogleSheetsWorkbookSettings(IConfiguration configuration, ILogger logger, string settingsFilePath)
        {
            _configuration = configuration;
            _logger        = logger;
            _editor        = new AppSettingsFileEditor(settingsFilePath);
        }

        public string SpreadsheetId => _configuration[Key] ?? string.Empty;

        public async Task<Result<string>> SaveAsync(string            workbookUrlOrId,
                                                    bool              replaceExisting,
                                                    CancellationToken cancellationToken = default)
        {
            string current = SpreadsheetId;
            if (!GoogleSheetsSyncConfiguration.TryNormalizeSpreadsheetId(workbookUrlOrId, out string spreadsheetId))
            {
                // The input isn't logged, because anything could have been pasted by mistake.
                _logger.Warning("Google Sheets workbook change rejected: the input is not a workbook URL or ID");
                return Result.Fail<string>("Provide a Google Sheets workbook URL or spreadsheet ID.");
            }

            if (!replaceExisting && current.Length > 0 && current != spreadsheetId)
            {
                _logger.Information(
                    "Google Sheets workbook change from {PreviousSpreadsheetId} to {SpreadsheetId} needs confirmation",
                    current, spreadsheetId);
                return Result.Fail<string>(new WorkbookReplacementError(current, spreadsheetId));
            }

            try
            {
                await _editor.UpdateAsync(root =>
                {
                    JsonObject section =
                        AppSettingsFileEditor.GetOrCreateObject(root, GoogleSheetsSyncConfiguration.SectionName);
                    section[GoogleSheetsSyncConfiguration.SpreadsheetIdKey] = spreadsheetId;
                    section.Remove(LegacyOAuthClientFileKey);
                }, cancellationToken).ConfigureAwait(false);
                if (_configuration is IConfigurationRoot root)
                {
                    root.Reload();
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Google Sheets workbook change from {PreviousSpreadsheetId} to {SpreadsheetId} failed",
                              current, spreadsheetId);
                return Result.Fail<string>("Could not save the Google Sheets workbook setting.");
            }

            _logger.Information("Google Sheets workbook changed from {PreviousSpreadsheetId} to {SpreadsheetId}",
                                current.Length == 0 ? "none" : current, spreadsheetId);
            return Result.Ok(spreadsheetId);
        }
    }
}
