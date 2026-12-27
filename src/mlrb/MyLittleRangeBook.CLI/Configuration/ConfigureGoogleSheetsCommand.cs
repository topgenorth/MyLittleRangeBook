using ConsoleAppFramework;
using FluentResults;
using JetBrains.Annotations;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.RangeSessions.GoogleSheets;

namespace MyLittleRangeBook.Configuration
{
    [RegisterCommands("config")]
    [UsedImplicitly]
    public sealed class ConfigureGoogleSheetsCommand : MlrbCommandBase
    {
        readonly IGoogleSheetsAuthorization    _authorization;
        readonly IGoogleSheetsWorkbookSettings _workbookSettings;

        public ConfigureGoogleSheetsCommand(ILogger                       logger,
                                            ICliDisplay                   cliDisplay,
                                            IGoogleSheetsAuthorization    authorization,
                                            IGoogleSheetsWorkbookSettings workbookSettings) : base(logger, cliDisplay)
        {
            _authorization    = authorization;
            _workbookSettings = workbookSettings;
        }

        /// <summary>
        ///     Saves the Google Sheets workbook and imports the OAuth client into the OS credential store.
        /// </summary>
        /// <param name="spreadsheetUrlOrId">The workbook's URL or spreadsheet ID.</param>
        /// <param name="oauthClientSecretsFile">The OAuth client JSON file. It isn't needed after the import.</param>
        /// <param name="force">Replace a different workbook that is already configured.</param>
        [Command("set google-sheets")]
        [UsedImplicitly]
        public async Task<int> SetGoogleSheetsAsync([Argument] string spreadsheetUrlOrId,
                                                    [Argument] string oauthClientSecretsFile,
                                                    bool              force             = false,
                                                    CancellationToken cancellationToken = default)
        {
            CliDisplay.PrintCommandHeader("Configure Google Sheets sync");
            FileStream json;
            try
            {
                json = File.OpenRead(oauthClientSecretsFile);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Logger.Error(ex, "Could not open the OAuth client file");
                CliDisplay.PrintFailure("The OAuth client file was not found or could not be read.");
                return ReturnCodes.FAILURE;
            }

            await using (json)
            {
                Result<string> workbook = await _workbookSettings
                                               .SaveAsync(spreadsheetUrlOrId, force, cancellationToken)
                                               .ConfigureAwait(false);
                if (workbook.IsFailed)
                {
                    CliDisplay.PrintFailure(Describe(workbook));
                    if (workbook.HasError<WorkbookReplacementError>())
                    {
                        CliDisplay.PrintInfo("Nothing was changed. Use --force to replace the workbook.");
                    }

                    return ReturnCodes.FAILURE;
                }

                Result import = await _authorization.ImportOAuthClientAsync(json, cancellationToken)
                                                    .ConfigureAwait(false);
                if (import.IsFailed)
                {
                    CliDisplay.PrintFailure($"The workbook was saved, but the OAuth client was not imported. {Describe(import)}");
                    return ReturnCodes.FAILURE;
                }
            }

            CliDisplay.PrintSuccess("Google Sheets workbook saved and OAuth client imported. " +
                                    "You can now delete the OAuth client JSON file.");
            return ReturnCodes.SUCCESS;
        }

        static string Describe(IResultBase result) =>
            string.Join(Environment.NewLine, result.Errors.Select(error => error.Message));
    }
}
