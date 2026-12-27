using System.Text.Json.Nodes;
using FluentResults;
using Microsoft.Extensions.Configuration;
using MyLittleRangeBook.RangeSessions.GoogleSheets;

namespace MyLittleRangeBook.Tests.RangeSessions
{
    public sealed class GoogleSheetsWorkbookSettingsTests : IDisposable
    {
        readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("mlrb-workbook-");
        readonly CapturedLog   _log       = new();

        string SettingsFile => Path.Combine(_directory.FullName, "appsettings.json");
        static CancellationToken Token => TestContext.Current.CancellationToken;

        public void Dispose() => _directory.Delete(true);

        GoogleSheetsWorkbookSettings Create(string json)
        {
            File.WriteAllText(SettingsFile, json);
            return new GoogleSheetsWorkbookSettings(new ConfigurationBuilder().AddJsonFile(SettingsFile).Build(),
                                                    _log.Logger, SettingsFile);
        }

        [Fact]
        public async Task Save_StoresTheIdKeepsOtherSettingsAndRemovesTheOldFilePath()
        {
            GoogleSheetsWorkbookSettings settings =
                Create("""{"Logging":{"Level":"Debug"},"GoogleSheets":{"OAuthClientSecretsFile":"C:\\client.json"}}""");

            Result<string> result =
                await settings.SaveAsync("https://docs.google.com/spreadsheets/d/book-1/edit", false, Token);

            result.Value.ShouldBe("book-1");
            settings.SpreadsheetId.ShouldBe("book-1");
            JsonNode root = JsonNode.Parse(await File.ReadAllTextAsync(SettingsFile, Token))!;
            root["Logging"]!["Level"]!.GetValue<string>().ShouldBe("Debug");
            root["GoogleSheets"]!.AsObject().Select(p => p.Key).ShouldBe(["SpreadsheetId"]);
            _directory.GetFiles().Length.ShouldBe(1);
        }

        [Fact]
        public async Task Save_OfADifferentWorkbook_NeedsConfirmation()
        {
            GoogleSheetsWorkbookSettings settings = Create("""{"GoogleSheets":{"SpreadsheetId":"book-1"}}""");

            (await settings.SaveAsync("book-2", false, Token)).HasError<WorkbookReplacementError>().ShouldBeTrue();
            settings.SpreadsheetId.ShouldBe("book-1");
            (await settings.SaveAsync("book-1", false, Token)).IsSuccess.ShouldBeTrue();

            (await settings.SaveAsync("book-2", true, Token)).IsSuccess.ShouldBeTrue();
            settings.SpreadsheetId.ShouldBe("book-2");
            string change = _log.Events[^1].RenderMessage();
            change.ShouldContain("book-1");
            change.ShouldContain("book-2");
        }

        [Fact]
        public async Task Save_OfInvalidInput_IsLoggedWithoutTheInput()
        {
            GoogleSheetsWorkbookSettings settings = Create("{}");

            (await settings.SaveAsync("pasted secret!", false, Token)).IsFailed.ShouldBeTrue();

            _log.Events.Count.ShouldBe(1);
            _log.Text.ShouldNotContain("pasted secret");
        }

        [Fact]
        public async Task Save_WhenTheFileIsInvalid_FailsAndLeavesItAlone()
        {
            GoogleSheetsWorkbookSettings settings = Create("{}");
            await File.WriteAllTextAsync(SettingsFile, "[1]", Token);

            (await settings.SaveAsync("book-1", false, Token)).IsFailed.ShouldBeTrue();

            (await File.ReadAllTextAsync(SettingsFile, Token)).ShouldBe("[1]");
            _directory.GetFiles().Length.ShouldBe(1);
        }
    }
}
