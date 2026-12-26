using System.Text.Json.Nodes;
using ConsoleAppFramework;
using Google.Apis.Auth.OAuth2;
using JetBrains.Annotations;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.RangeSessions.GoogleSheets;
using ConfigurationExtensions = MyLittleRangeBook.Config.ConfigurationExtensions;

namespace MyLittleRangeBook.Configuration
{
    [RegisterCommands("config")]
    [UsedImplicitly]
    public sealed class ConfigureGoogleSheetsCommand : MlrbCommandBase
    {
        public ConfigureGoogleSheetsCommand(ILogger logger, ICliDisplay cliDisplay) : base(logger, cliDisplay) { }

        /// <summary>
        ///     Saves the Google Sheets workbook and OAuth desktop-client settings.
        /// </summary>
        [Command("set google-sheets")]
        [UsedImplicitly]
        public async Task<int> SetGoogleSheetsAsync(string            spreadsheetUrlOrId,
                                                    string            oauthClientSecretsFile,
                                                    CancellationToken cancellationToken = default)
        {
            CliDisplay.PrintCommandHeader("Configure Google Sheets sync");
            if (!GoogleSheetsSyncConfiguration.TryNormalizeSpreadsheetId(spreadsheetUrlOrId,
                                                                         out string spreadsheetId))
            {
                CliDisplay.PrintFailure("Provide a Google Sheets workbook URL or spreadsheet ID.");
                return ReturnCodes.FAILURE;
            }

            string clientSecretsPath;
            try
            {
                clientSecretsPath = Path.GetFullPath(oauthClientSecretsFile);
                if (!File.Exists(clientSecretsPath))
                {
                    CliDisplay.PrintFailure("The Google OAuth client secrets file was not found.");
                    return ReturnCodes.FAILURE;
                }

                GoogleClientSecrets clientSecrets = await GoogleClientSecrets
                    .FromFileAsync(clientSecretsPath, cancellationToken)
                    .ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(clientSecrets.Secrets.ClientId) ||
                    string.IsNullOrWhiteSpace(clientSecrets.Secrets.ClientSecret))
                {
                    CliDisplay.PrintFailure("The OAuth client secrets file does not contain a client ID and secret.");
                    return ReturnCodes.FAILURE;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Could not read the Google OAuth client secrets file");
                CliDisplay.PrintFailure("The Google OAuth client secrets file is invalid or unreadable.");
                return ReturnCodes.FAILURE;
            }

            string settingsPath = ConfigurationExtensions.DefaultAppSettingsFile.FullName;
            try
            {
                string contents = await File.ReadAllTextAsync(settingsPath, cancellationToken).ConfigureAwait(false);
                JsonObject root = JsonNode.Parse(contents) as JsonObject ?? new JsonObject();
                JsonObject googleSheets =
                    root[GoogleSheetsSyncConfiguration.SectionName] as JsonObject ?? new JsonObject();
                googleSheets[GoogleSheetsSyncConfiguration.SpreadsheetIdKey]          = spreadsheetId;
                googleSheets[GoogleSheetsSyncConfiguration.OAuthClientSecretsFileKey] = clientSecretsPath;
                root[GoogleSheetsSyncConfiguration.SectionName]                       = googleSheets;
                await File.WriteAllTextAsync(settingsPath, root.ToString(), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to update Google Sheets configuration in appsettings.json");
                CliDisplay.PrintFailure("Could not save Google Sheets settings.");
                return ReturnCodes.FAILURE;
            }

            CliDisplay.PrintSuccess("Google Sheets workbook and OAuth settings saved to appsettings.json.");
            return ReturnCodes.SUCCESS;
        }
    }
}