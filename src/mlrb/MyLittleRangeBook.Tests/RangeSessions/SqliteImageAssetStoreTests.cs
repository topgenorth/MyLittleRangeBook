using Fisher;
using FluentResults;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.Sqlite;

namespace MyLittleRangeBook.Tests.RangeSessions
{
    public sealed class SqliteImageAssetStoreTests : IAsyncLifetime
    {
        readonly string _connectionString;
        readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.CreateVersion7():N}.db");
        readonly ILogger _logger = Substitute.For<ILogger>();
        SqliteHelper  _sqliteHelper = null!;
        DocumentStore _store        = null!;

        public SqliteImageAssetStoreTests() =>
            _connectionString = new SqliteConnectionStringBuilder { DataSource = _databasePath, Pooling = false }
               .ToString();

        static CancellationToken Token => TestContext.Current.CancellationToken;

        public async ValueTask InitializeAsync()
        {
            _sqliteHelper = new SqliteHelper(_logger, _connectionString);
            (await _sqliteHelper.ApplyDbupMigrationsAsync(Token)).IsSuccess.ShouldBeTrue();
            _store = DocumentStore.For(options => options.Connection(_connectionString));
        }

        public async ValueTask DisposeAsync()
        {
            await _store.DisposeAsync();
            await SqliteTestDatabase.DeleteAsync(_databasePath);
        }

        [Fact]
        public async Task GetAsync_ReturnsTheStoredBytesOfTheRequestedImage()
        {
            Guid imageId = Guid.CreateVersion7();
            // The same insert as the event writers.
            await using (IDocumentSession session = _store.LightweightSession())
            {
                const string sql = "INSERT INTO media_assets (image_id, image_data) VALUES (?, ?);";
                session.QueueSqlCommand(sql, imageId.ToString("D"), new byte[] { 0, 1, 2, 255 });
                session.QueueSqlCommand(sql, Guid.CreateVersion7().ToString("D"), new byte[] { 9 });
                await session.SaveChangesAsync(Token);
            }

            Result<byte[]> result = await CreateImageStore().GetAsync(imageId, Token);

            result.Value.ShouldBe([0, 1, 2, 255]);
        }

        [Fact]
        public async Task GetAsync_FailsWhenTheImageDoesNotExist()
        {
            Guid imageId = Guid.CreateVersion7();

            Result<byte[]> result = await CreateImageStore().GetAsync(imageId, Token);

            result.IsFailed.ShouldBeTrue();
            result.Errors[0].Message.ShouldBe($"Image asset {imageId} was not found.");
        }

        [Fact]
        public async Task GetAsync_FailsWhenTheDatabaseCannotBeRead()
        {
            await using (SqliteConnection connection = new(_connectionString))
            {
                await connection.OpenAsync(Token);
                await using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "DROP TABLE media_assets;";
                await command.ExecuteNonQueryAsync(Token);
            }

            Result<byte[]> result = await CreateImageStore().GetAsync(Guid.CreateVersion7(), Token);

            result.IsFailed.ShouldBeTrue();
        }

        [Fact]
        public async Task GetAsync_ThrowsWhenCancelled()
        {
            await Should.ThrowAsync<OperationCanceledException>(
                () => CreateImageStore().GetAsync(Guid.CreateVersion7(), new CancellationToken(true)));
        }

        SqliteImageAssetStore CreateImageStore() => new(_sqliteHelper, _logger);
    }
}
