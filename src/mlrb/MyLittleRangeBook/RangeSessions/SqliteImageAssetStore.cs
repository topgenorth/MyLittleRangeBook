using Dapper;
using MyLittleRangeBook.Sqlite;

namespace MyLittleRangeBook.RangeSessions
{
    public sealed class SqliteImageAssetStore : IImageAssetStore
    {
        const string SelectImageSql = "SELECT image_data FROM range_session_images WHERE image_id = @ImageId;";

        readonly ILogger       _logger;
        readonly ISqliteHelper _sqliteHelper;

        public SqliteImageAssetStore(ISqliteHelper sqliteHelper, ILogger logger)
        {
            _sqliteHelper = sqliteHelper;
            _logger       = logger;
        }

        public async Task<Result<byte[]>> GetAsync(Guid imageId, CancellationToken cancellationToken = default)
        {
            try
            {
                await using ScopedSqliteConnection scope =
                    await _sqliteHelper.GetScopedDatabaseConnectionAsync(cancellationToken).ConfigureAwait(false);
                byte[]? imageBytes = await scope.Connection.QuerySingleOrDefaultAsync<byte[]>(
                    new CommandDefinition(SelectImageSql,
                                         new { ImageId = imageId.ToString("D") },
                                         cancellationToken: cancellationToken)).ConfigureAwait(false);

                return imageBytes is null
                    ? Result.Fail<byte[]>($"Image asset {imageId} was not found.")
                    : Result.Ok(imageBytes);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to load image asset {ImageId}.", imageId);
                return Result.Fail<byte[]>(ex.ToError());
            }
        }
    }
}