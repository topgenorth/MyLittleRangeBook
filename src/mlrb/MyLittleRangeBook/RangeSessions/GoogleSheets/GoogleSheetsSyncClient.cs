using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Services;
using Google.Apis.Sheets.v4;
using Google.Apis.Sheets.v4.Data;
using Google.Apis.Util.Store;
using FluentResults;
using Microsoft.Extensions.Configuration;
using NativeSecrets.Core;

namespace MyLittleRangeBook.RangeSessions.GoogleSheets
{
    public class GoogleSheetsSyncClient : IGoogleSheetsSyncClient, IDisposable
    {
        const           string         ApplicationName       = "MyLittleRangeBook";
        const           string         NativeSecretsPackage  = "com.mylittlerangebook.app";
        const           string         NativeSecretsService  = "GoogleSheetsOAuth";
        const           string         NativeSecretsManifest = "__google-sheets-token-keys";
        static readonly string[]       Scopes                = [SheetsService.Scope.Spreadsheets];
        readonly        IConfiguration _configuration;
        readonly        ILogger        _logger;
        readonly        SemaphoreSlim  _serviceLock = new(1, 1);
        SheetsService?                 _sheetsService;

        public GoogleSheetsSyncClient(IConfiguration configuration, ILogger logger)
        {
            _configuration = configuration;
            _logger        = logger;
        }

        public async Task<Result<GoogleSheetsWorkbook>> ReadWorkbookAsync(string            spreadsheetId,
                                                                          CancellationToken cancellationToken = default)
        {
            try
            {
                SheetsService service = await GetSheetsServiceAsync(cancellationToken).ConfigureAwait(false);
                Spreadsheet spreadsheet = await service.Spreadsheets.Get(spreadsheetId)
                                                       .ExecuteAsync(cancellationToken)
                                                       .ConfigureAwait(false);
                List<GoogleSheetsWorksheet> worksheets = [];
                foreach (Sheet sheet in spreadsheet.Sheets ?? [])
                {
                    SheetProperties                      properties = sheet.Properties;
                    string                               title      = properties.Title;
                    IReadOnlyList<IReadOnlyList<string>> rows       = [];
                    if (IsYearTab(title))
                    {
                        SpreadsheetsResource.ValuesResource.GetRequest request = service.Spreadsheets.Values
                           .Get(spreadsheetId, $"'{title.Replace("'", "''", StringComparison.Ordinal)}'!A:K");
                        request.ValueRenderOption =
                            SpreadsheetsResource.ValuesResource.GetRequest.ValueRenderOptionEnum.UNFORMATTEDVALUE;
                        request.MajorDimension = SpreadsheetsResource.ValuesResource.GetRequest.MajorDimensionEnum.ROWS;
                        ValueRange valueRange = await request.ExecuteAsync(cancellationToken).ConfigureAwait(false);
                        rows = valueRange.Values
                                         .Select(row => (IReadOnlyList<string>)row.Select(ToCellText).ToArray())
                                         .ToArray();
                    }

                    worksheets.Add(new GoogleSheetsWorksheet(properties.SheetId ?? 0, title, rows));
                }

                return Result.Ok(new GoogleSheetsWorkbook(worksheets));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not read the Google Sheets workbook");
                return Result.Fail<GoogleSheetsWorkbook>(ex.ToError());
            }
        }

        public async Task<Result> ApplyUpdatesAsync(string                                     spreadsheetId,
                                                    IReadOnlyList<GoogleSheetsWorksheetUpdate> updates,
                                                    CancellationToken                          cancellationToken = default)
        {
            if (updates.Count == 0)
            {
                return Result.Ok();
            }

            try
            {
                SheetsService service  = await GetSheetsServiceAsync(cancellationToken).ConfigureAwait(false);
                List<Request> requests = [];
                foreach (GoogleSheetsWorksheetUpdate update in updates)
                {
                    if (update.SheetId is not int sheetId)
                    {
                        return Result.Fail($"Worksheet '{update.Title}' does not have a sheet ID.");
                    }

                    if (update.Create)
                    {
                        requests.Add(new Request
                                     {
                                         AddSheet = new AddSheetRequest
                                                    {
                                                        Properties = new SheetProperties
                                                                     {
                                                                         SheetId = sheetId,
                                                                         Title   = update.Title,
                                                                         GridProperties = new GridProperties
                                                                             {
                                                                                 RowCount    = Math.Max(1000, update.Rows.Count),
                                                                                 ColumnCount = GoogleSheetsSyncSchema.Headers.Count
                                                                             }
                                                                     }
                                                    }
                                     });
                    }

                    requests.Add(new Request
                                 {
                                     UpdateCells = new UpdateCellsRequest
                                                   {
                                                       Range = new GridRange
                                                               {
                                                                   SheetId          = sheetId,
                                                                   StartRowIndex    = 0,
                                                                   EndRowIndex      = update.ClearThroughRow,
                                                                   StartColumnIndex = 0,
                                                                   EndColumnIndex   = GoogleSheetsSyncSchema.Headers.Count
                                                               },
                                                       Rows   = update.Rows.Select(ToRowData).ToList(),
                                                       Fields = "userEnteredValue"
                                                   }
                                 });
                }

                await service.Spreadsheets.BatchUpdate(
                                                       new BatchUpdateSpreadsheetRequest { Requests = requests },
                                                       spreadsheetId)
                             .ExecuteAsync(cancellationToken)
                             .ConfigureAwait(false);
                return Result.Ok();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not update the Google Sheets workbook");
                return Result.Fail(ex.ToError());
            }
        }

        public void Dispose()
        {
            _sheetsService?.Dispose();
            _serviceLock.Dispose();
        }

        async Task<SheetsService> GetSheetsServiceAsync(CancellationToken cancellationToken)
        {
            if (_sheetsService is not null)
            {
                return _sheetsService;
            }

            await _serviceLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_sheetsService is not null)
                {
                    return _sheetsService;
                }

                string? clientSecretsFile = _configuration[
                                                           $"{GoogleSheetsSyncConfiguration.SectionName}:{GoogleSheetsSyncConfiguration.OAuthClientSecretsFileKey}"];
                if (string.IsNullOrWhiteSpace(clientSecretsFile) || !File.Exists(clientSecretsFile))
                {
                    throw new InvalidOperationException(
                                                        "Google OAuth client secrets are not configured. Run 'mlrb config set google-sheets' first.");
                }

                ClientSecrets clientSecrets =
                    (await GoogleClientSecrets.FromFileAsync(clientSecretsFile, cancellationToken).ConfigureAwait(false))
                   .Secrets;
                GoogleSheetsOAuthDataStore dataStore = new();
                UserCredential credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(clientSecrets,
                                                                                        Scopes,
                                                                                        "mlrb-user",
                                                                                        cancellationToken,
                                                                                        dataStore)
                                                                              .ConfigureAwait(false);
                if (KeychainFactory.IsUsingFallback)
                {
                    _logger.Warning("The OS credential store is unavailable; Google OAuth tokens use the " +
                                    "NativeSecrets encrypted-file fallback");
                }

                _sheetsService = new SheetsService(new BaseClientService.Initializer
                                                   {
                                                       HttpClientInitializer = credential,
                                                       ApplicationName       = ApplicationName
                                                   });
                return _sheetsService;
            }
            finally
            {
                _serviceLock.Release();
            }
        }

        static bool IsYearTab(string title) => title.Length == 4 &&
                                               int.TryParse(title, NumberStyles.None, CultureInfo.InvariantCulture,
                                                            out int year) &&
                                               year is >= 1 and <= 9999;

        static string ToCellText(object? value) => value switch
                                                   {
                                                       null                     => string.Empty,
                                                       IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) ?? string.Empty,
                                                       _                        => value.ToString()                                         ?? string.Empty
                                                   };

        static RowData ToRowData(IReadOnlyList<string> values) => new()
                                                                  {
                                                                      Values = values.Select(value => new CellData
                                                                                       {
                                                                                           UserEnteredValue = new ExtendedValue { StringValue = value }
                                                                                       }).ToList()
                                                                  };

        sealed class GoogleSheetsOAuthDataStore : IDataStore
        {
            static readonly SemaphoreSlim ManifestLock = new(1, 1);

            public async Task StoreAsync<T>(string key, T value)
            {
                if (value is not TokenResponse tokenResponse)
                {
                    throw new NotSupportedException($"OAuth credential type {typeof(T).Name} is not supported.");
                }

                string serialized = JsonSerializer.Serialize(tokenResponse,
                                                             GoogleSheetsJsonSerializerContext.Default.TokenResponse);
                await KeychainFactory.Instance.SetPasswordAsync(NativeSecretsPackage,
                                                                NativeSecretsService,
                                                                key,
                                                                serialized)
                                     .ConfigureAwait(false);
                await UpdateManifestAsync(key, add: true).ConfigureAwait(false);
            }

            public async Task<T> GetAsync<T>(string key)
            {
                string? serialized = await KeychainFactory.Instance.GetPasswordAsync(NativeSecretsPackage,
                                                                    NativeSecretsService,
                                                                    key)
                                                          .ConfigureAwait(false);
                if (serialized is null)
                {
                    return default!;
                }

                if (typeof(T) != typeof(TokenResponse))
                {
                    throw new NotSupportedException($"OAuth credential type {typeof(T).Name} is not supported.");
                }

                TokenResponse tokenResponse = JsonSerializer.Deserialize(
                                                                         serialized,
                                                                         GoogleSheetsJsonSerializerContext.Default.TokenResponse) ??
                                              throw new InvalidDataException("The stored Google OAuth token is invalid.");
                return (T)(object)tokenResponse;
            }

            public async Task DeleteAsync<T>(string key)
            {
                await KeychainFactory.Instance.DeletePasswordAsync(NativeSecretsPackage,
                                                                   NativeSecretsService,
                                                                   key)
                                     .ConfigureAwait(false);
                await UpdateManifestAsync(key, add: false).ConfigureAwait(false);
            }

            public async Task ClearAsync()
            {
                await ManifestLock.WaitAsync().ConfigureAwait(false);
                try
                {
                    string? manifest = await KeychainFactory.Instance.GetPasswordAsync(NativeSecretsPackage,
                                                                      NativeSecretsService,
                                                                      NativeSecretsManifest)
                                                            .ConfigureAwait(false);
                    string[] keys = manifest is null
                                        ? []
                                        : JsonSerializer.Deserialize(manifest, GoogleSheetsJsonSerializerContext.Default.StringArray) ?? [];
                    foreach (string key in keys)
                    {
                        await KeychainFactory.Instance.DeletePasswordAsync(NativeSecretsPackage,
                                                                           NativeSecretsService,
                                                                           key)
                                             .ConfigureAwait(false);
                    }

                    await KeychainFactory.Instance.DeletePasswordAsync(NativeSecretsPackage,
                                                                       NativeSecretsService,
                                                                       NativeSecretsManifest)
                                         .ConfigureAwait(false);
                }
                finally
                {
                    ManifestLock.Release();
                }
            }

            static async Task UpdateManifestAsync(string key, bool add)
            {
                await ManifestLock.WaitAsync().ConfigureAwait(false);
                try
                {
                    string? manifest = await KeychainFactory.Instance.GetPasswordAsync(NativeSecretsPackage,
                                                                      NativeSecretsService,
                                                                      NativeSecretsManifest)
                                                            .ConfigureAwait(false);
                    HashSet<string> keys = manifest is null
                                               ? new HashSet<string>(StringComparer.Ordinal)
                                               : (JsonSerializer.Deserialize(manifest,
                                                                             GoogleSheetsJsonSerializerContext.Default.StringArray) ?? [])
                                              .ToHashSet(StringComparer.Ordinal);
                    if (add)
                    {
                        keys.Add(key);
                    }
                    else
                    {
                        keys.Remove(key);
                    }

                    if (keys.Count == 0)
                    {
                        await KeychainFactory.Instance.DeletePasswordAsync(NativeSecretsPackage,
                                                                           NativeSecretsService,
                                                                           NativeSecretsManifest)
                                             .ConfigureAwait(false);
                    }
                    else
                    {
                        await KeychainFactory.Instance.SetPasswordAsync(NativeSecretsPackage,
                                                                        NativeSecretsService,
                                                                        NativeSecretsManifest,
                                                                        JsonSerializer.Serialize(
                                                                             keys.Order(StringComparer.Ordinal).ToArray(),
                                                                             GoogleSheetsJsonSerializerContext.Default.StringArray))
                                             .ConfigureAwait(false);
                    }
                }
                finally
                {
                    ManifestLock.Release();
                }
            }
        }
    }
}

namespace MyLittleRangeBook.RangeSessions
{
    [JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(TokenResponse))]
    [JsonSerializable(typeof(string[]))]
    internal partial class GoogleSheetsJsonSerializerContext : JsonSerializerContext
    {
    }
}