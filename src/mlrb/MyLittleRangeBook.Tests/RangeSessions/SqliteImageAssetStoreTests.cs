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
        DocumentStore _store = null!;

        public SqliteImageAssetStoreTests() =>
            _connectionString = new SqliteConnectionStringBuilder { DataSource = _databasePath, Pooling = false }
               .ToString();

        static CancellationToken Token => TestContext.Current.CancellationToken;

        public async ValueTask InitializeAsync()
        {
            SqliteHelper sqliteHelper = new(_logger, _connectionString);
            (await sqliteHelper.ApplyDbupMigrationsAsync(Token)).IsSuccess.ShouldBeTrue();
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
            QueuedImageAsset image;
            await using (IDocumentSession session = _store.LightweightSession())
            {
                image = SqliteImageAssetStore.Queue(session, CreateImage([0, 1, 2, 255]));
                SqliteImageAssetStore.Queue(session, CreateImage([9]));
                await session.SaveChangesAsync(Token);
            }

            Result<byte[]> result = await CreateImageStore().GetAsync(image.ImageId, Token);

            result.Value.ShouldBe([0, 1, 2, 255]);
        }

        [Fact]
        public async Task Queue_StoresNothingUntilTheSessionIsSaved()
        {
            await using IDocumentSession session = _store.LightweightSession();
            QueuedImageAsset image = SqliteImageAssetStore.Queue(session, CreateImage([1, 2, 3]));

            (await CreateImageStore().GetAsync(image.ImageId, Token)).IsFailed.ShouldBeTrue();

            await session.SaveChangesAsync(Token);
            (await CreateImageStore().GetAsync(image.ImageId, Token)).Value.ShouldBe([1, 2, 3]);
        }

        [Fact]
        public async Task Queue_DescribesTheImage()
        {
            await using IDocumentSession session = _store.LightweightSession();

            QueuedImageAsset image = SqliteImageAssetStore.Queue(session, CreateImage("abc"u8.ToArray()));

            image.ImageId.Version.ShouldBe(7);
            image.ByteLength.ShouldBe(3);
            image.ContentHash.ShouldBe("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD");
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

        static NewImage CreateImage(byte[] imageBytes) =>
            NewImage.Create("target.jpg", "image/jpeg", imageBytes).Value;

        SqliteImageAssetStore CreateImageStore() => new(_store, _logger);
    }
}
