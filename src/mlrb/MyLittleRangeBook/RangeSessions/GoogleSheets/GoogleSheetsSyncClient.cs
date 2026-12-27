using System.Diagnostics;
using System.Globalization;
using System.Net;
using Google;
using Google.Apis.Http;
using Google.Apis.Services;
using Google.Apis.Sheets.v4;
using Google.Apis.Sheets.v4.Data;

namespace MyLittleRangeBook.RangeSessions.GoogleSheets
{
    public class GoogleSheetsSyncClient : IGoogleSheetsSyncClient, IDisposable
    {
        const    string                     ApplicationName = "MyLittleRangeBook";
        readonly IGoogleSheetsAuthorization _authorization;
        readonly IHttpClientFactory?        _httpClientFactory;
        readonly ILogger                    _logger;
        SheetsService?                      _sheetsService;

        public GoogleSheetsSyncClient(IGoogleSheetsAuthorization authorization, ILogger logger)
            : this(authorization, logger, null) { }

        internal GoogleSheetsSyncClient(IGoogleSheetsAuthorization authorization,
                                        ILogger                    logger,
                                        IHttpClientFactory?        httpClientFactory)
        {
            _authorization     = authorization;
            _logger            = logger;
            _httpClientFactory = httpClientFactory;
        }

        public async Task<Result<GoogleSheetsWorkbook>> ReadWorkbookAsync(string            spreadsheetId,
                                                                          CancellationToken cancellationToken = default)
        {
            try
            {
                Result<SheetsService> connection = await ConnectAsync(cancellationToken).ConfigureAwait(false);
                if (connection.IsFailed)
                {
                    return Result.Fail<GoogleSheetsWorkbook>(connection.Errors);
                }

                SheetsService service = connection.Value;
                Spreadsheet spreadsheet = await LogOperationAsync("workbook read", spreadsheetId, "all",
                                                                  () => service.Spreadsheets.Get(spreadsheetId)
                                                                               .ExecuteAsync(cancellationToken),
                                                                  _ => 0)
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
                        ValueRange valueRange = await LogOperationAsync("tab read", spreadsheetId, title,
                                                                        () => request.ExecuteAsync(cancellationToken),
                                                                        range => range.Values?.Count ?? 0)
                                                   .ConfigureAwait(false);
                        // Google omits the values of an empty tab.
                        rows = (valueRange.Values ?? [])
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
                return Result.Fail<GoogleSheetsWorkbook>(ToUserMessage("read the Google Sheets workbook", ex));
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
                SheetsService? service = _sheetsService;
                if (service is null)
                {
                    Result<SheetsService> connection = await ConnectAsync(cancellationToken).ConfigureAwait(false);
                    if (connection.IsFailed)
                    {
                        return Result.Fail(connection.Errors);
                    }

                    service = connection.Value;
                }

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

                BatchUpdateSpreadsheetRequest batch = new() { Requests = requests };
                await LogOperationAsync("batch write", spreadsheetId,
                                        string.Join(", ", updates.Select(update => update.Title)),
                                        () => service.Spreadsheets.BatchUpdate(batch, spreadsheetId)
                                                     .ExecuteAsync(cancellationToken),
                                        _ => updates.Sum(update => update.Rows.Count))
                   .ConfigureAwait(false);
                return Result.Ok();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return Result.Fail(ToUserMessage("update the Google Sheets workbook", ex));
            }
        }

        public void Dispose()
        {
            _sheetsService?.Dispose();
        }

        /// <summary>Verifies the sign-in and starts a new session, so a sign-out never leaves a usable one behind.</summary>
        async Task<Result<SheetsService>> ConnectAsync(CancellationToken cancellationToken)
        {
            _sheetsService?.Dispose();
            _sheetsService = null;
            Result<IConfigurableHttpClientInitializer> authorization =
                await _authorization.AuthorizeAsync(cancellationToken).ConfigureAwait(false);
            if (authorization.IsFailed)
            {
                return Result.Fail<SheetsService>(authorization.Errors);
            }

            _sheetsService = new SheetsService(new BaseClientService.Initializer
                                               {
                                                   HttpClientInitializer = authorization.Value,
                                                   HttpClientFactory     = _httpClientFactory,
                                                   ApplicationName       = ApplicationName
                                               });
            return Result.Ok(_sheetsService);
        }

        async Task<T> LogOperationAsync<T>(string        operation,
                                           string        spreadsheetId,
                                           string        tabs,
                                           Func<Task<T>> execute,
                                           Func<T, int>  countRows)
        {
            long started = Stopwatch.GetTimestamp();
            try
            {
                T result = await execute().ConfigureAwait(false);
                _logger.Information("Google Sheets {Operation} succeeded: workbook {SpreadsheetId}, tabs {Tabs}, " +
                                    "{RowCount} rows, {ElapsedMs} ms (sync {GoogleSyncId})",
                                    operation, spreadsheetId, tabs, countRows(result), ElapsedMs(started),
                                    GoogleSheetsAccessLog.SyncId);
                return result;
            }
            catch (OperationCanceledException)
            {
                _logger.Information("Google Sheets {Operation} cancelled: workbook {SpreadsheetId}, tabs {Tabs}, " +
                                    "{ElapsedMs} ms (sync {GoogleSyncId})",
                                    operation, spreadsheetId, tabs, ElapsedMs(started), GoogleSheetsAccessLog.SyncId);
                throw;
            }
            catch (Exception ex)
            {
                // The exception can quote Google's response, so only its description is logged.
                _logger.Error("Google Sheets {Operation} failed: {Failure}, workbook {SpreadsheetId}, tabs {Tabs}, " +
                              "{ElapsedMs} ms (sync {GoogleSyncId})",
                              operation, GoogleSheetsAccessLog.Describe(ex), spreadsheetId, tabs, ElapsedMs(started),
                              GoogleSheetsAccessLog.SyncId);
                throw;
            }
        }

        static long ElapsedMs(long started) => (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;

        static string ToUserMessage(string action, Exception exception) => exception switch
        {
            GoogleApiException { HttpStatusCode: HttpStatusCode.NotFound } =>
                $"Could not {action}: the workbook was not found. Check the workbook ID.",
            GoogleApiException { HttpStatusCode: HttpStatusCode.Forbidden } =>
                $"Could not {action}: Google denied access. Check that the signed-in account can edit the workbook, " +
                "and that the Google Sheets API is enabled for the OAuth client's project.",
            _ => $"Could not {action} ({GoogleSheetsAccessLog.Describe(exception)})."
        };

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
    }
}
