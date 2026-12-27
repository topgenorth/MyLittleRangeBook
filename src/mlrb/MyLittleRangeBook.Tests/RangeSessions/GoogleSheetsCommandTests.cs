using FluentResults;
using MyLittleRangeBook.Configuration;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.RangeSessions.GoogleSheets;

namespace MyLittleRangeBook.Tests.RangeSessions
{
    public sealed class GoogleSheetsCommandTests : IDisposable
    {
        readonly IGoogleSheetsAuthorization    _authorization = Substitute.For<IGoogleSheetsAuthorization>();
        readonly ICliDisplay                   _display       = Substitute.For<ICliDisplay>();
        readonly string                        _file          = Path.GetTempFileName();
        readonly IGoogleSheetsWorkbookSettings _settings      = Substitute.For<IGoogleSheetsWorkbookSettings>();

        static CancellationToken Token => TestContext.Current.CancellationToken;

        public void Dispose() => File.Delete(_file);

        ConfigureGoogleSheetsCommand Configure() =>
            new(Substitute.For<ILogger>(), _display, _authorization, _settings);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Configure_SavesTheWorkbookAndImportsTheClient(bool force)
        {
            _settings.SaveAsync("book-1", force, Arg.Any<CancellationToken>()).Returns(Result.Ok("book-1"));
            _authorization.ImportOAuthClientAsync(Arg.Any<Stream>(), Arg.Any<CancellationToken>()).Returns(Result.Ok());

            (await Configure().SetGoogleSheetsAsync("book-1", _file, force, Token)).ShouldBe(ReturnCodes.SUCCESS);
        }

        [Fact]
        public async Task Configure_WithoutForce_DoesNotReplaceTheWorkbookOrImport()
        {
            _settings.SaveAsync("book-2", false, Arg.Any<CancellationToken>())
                     .Returns(Result.Fail<string>(new WorkbookReplacementError("book-1", "book-2")));

            (await Configure().SetGoogleSheetsAsync("book-2", _file, false, Token)).ShouldBe(ReturnCodes.FAILURE);

            await _authorization.DidNotReceive()
                                .ImportOAuthClientAsync(Arg.Any<Stream>(), Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task Configure_WithAMissingFile_ChangesNothing()
        {
            (await Configure().SetGoogleSheetsAsync("book-1", _file + ".missing", false, Token))
               .ShouldBe(ReturnCodes.FAILURE);

            await _settings.DidNotReceive()
                           .SaveAsync(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
        }

        [Theory]
        [InlineData("", true)]
        [InlineData("book-1", false)]
        public async Task Sync_WhenNotConfigured_DoesNotStart(string spreadsheetId, bool hasClient)
        {
            IGoogleSheetsRangeSessionSyncService sync = Substitute.For<IGoogleSheetsRangeSessionSyncService>();
            _settings.SpreadsheetId.Returns(spreadsheetId);
            _authorization.GetStatusAsync(Arg.Any<CancellationToken>())
                          .Returns(Result.Ok(new GoogleSheetsAuthorizationStatus(hasClient, false, false)));

            (await new SyncRangeSessionsWithGoogleSheetsCommand(_display, sync, _authorization, _settings)
                .SyncAsync(Token)).ShouldBe(ReturnCodes.GOOGLE_SHEETS_NOT_CONFIGURED);

            await sync.DidNotReceive().SyncAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        }
    }
}
