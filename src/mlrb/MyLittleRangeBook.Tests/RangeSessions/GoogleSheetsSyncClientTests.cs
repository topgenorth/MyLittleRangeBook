using System.Net;
using FluentResults;
using Google.Apis.Http;
using MyLittleRangeBook.RangeSessions.GoogleSheets;
using Serilog.Events;

namespace MyLittleRangeBook.Tests.RangeSessions
{
    public sealed class GoogleSheetsSyncClientTests
    {
        const    string                     Cell           = "PRIVATE-NOTE";
        readonly IGoogleSheetsAuthorization _authorization = Substitute.For<IGoogleSheetsAuthorization>();
        readonly CapturedLog                _log           = new();

        public GoogleSheetsSyncClientTests() =>
            _authorization.AuthorizeAsync(Arg.Any<CancellationToken>())
                          .Returns(Result.Ok(Substitute.For<IConfigurableHttpClientInitializer>()));

        static CancellationToken Token => TestContext.Current.CancellationToken;

        GoogleSheetsSyncClient Create(Func<HttpRequestMessage, (HttpStatusCode, string)> respond) =>
            new(_authorization, _log.Logger, new StubGoogleHttp(respond));

        static (HttpStatusCode, string) Workbook(HttpRequestMessage request)
        {
            string path = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath);
            if (path.Contains("'2025'"))
            {
                return (HttpStatusCode.OK, $$"""{"values":[["Notes"],["{{Cell}}"]]}""");
            }

            return path.Contains("'2026'")
                       ? (HttpStatusCode.OK, "{}")
                       : (HttpStatusCode.OK, """
                                             {"sheets":[{"properties":{"sheetId":1,"title":"2025"}},
                                                        {"properties":{"sheetId":2,"title":"2026"}},
                                                        {"properties":{"sheetId":3,"title":"PRIVATE-TAB"}}]}
                                             """);
        }

        [Fact]
        public async Task Read_LogsEachOperationWithoutCellContents()
        {
            using GoogleSheetsSyncClient client = Create(Workbook);

            Result<GoogleSheetsWorkbook> result = await client.ReadWorkbookAsync("book-1", Token);

            result.Value.Worksheets[0].Rows[1][0].ShouldBe(Cell);
            result.Value.Worksheets[1].Rows.ShouldBeEmpty();
            _log.Events.Count.ShouldBe(3);
            _log.Events.ShouldAllBe(e => e.Level == LogEventLevel.Information && e.RenderMessage().Contains("book-1"));
            _log.Events[1].Properties["RowCount"].ToString().ShouldBe("2");
            _log.Text.ShouldNotContain("PRIVATE");
        }

        [Fact]
        public async Task Write_LogsTheTabsAndRowCountWithoutCellContents()
        {
            using GoogleSheetsSyncClient client = Create(_ => (HttpStatusCode.OK, "{}"));

            (await client.ApplyUpdatesAsync("book-1",
                                            [new GoogleSheetsWorksheetUpdate("2025", 1, false, 2, [["Notes"], [Cell]])],
                                            Token)).IsSuccess.ShouldBeTrue();

            string message = _log.Events.Single().RenderMessage();
            message.ShouldContain("batch write");
            message.ShouldContain("2025");
            _log.Text.ShouldNotContain(Cell);
        }

        [Fact]
        public async Task Failure_IsLoggedWithoutTheResponseBody()
        {
            using GoogleSheetsSyncClient client = Create(_ => (HttpStatusCode.Forbidden,
                                                               $$$"""{"error":{"code":403,"message":"{{{Cell}}}"}}"""));

            Result<GoogleSheetsWorkbook> result = await client.ReadWorkbookAsync("book-1", Token);

            result.Errors.Single().Message.ShouldContain("denied access");
            _log.Events.Single().Level.ShouldBe(LogEventLevel.Error);
            _log.Text.ShouldContain("HTTP 403");
            _log.Text.ShouldNotContain(Cell);
        }

        [Fact]
        public async Task EveryRead_VerifiesTheSignIn_AndWritesReuseIt()
        {
            using GoogleSheetsSyncClient client = Create(Workbook);

            await client.ReadWorkbookAsync("book-1", Token);
            await client.ApplyUpdatesAsync("book-1", [new GoogleSheetsWorksheetUpdate("2025", 1, false, 1, [])], Token);
            await _authorization.Received(1).AuthorizeAsync(Arg.Any<CancellationToken>());

            _authorization.AuthorizeAsync(Arg.Any<CancellationToken>())
                          .Returns(Result.Fail<IConfigurableHttpClientInitializer>("signed out"));
            (await client.ReadWorkbookAsync("book-1", Token)).Errors.Single().Message.ShouldBe("signed out");
        }
    }
}
