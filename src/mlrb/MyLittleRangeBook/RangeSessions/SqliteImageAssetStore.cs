using Fisher;

namespace MyLittleRangeBook.RangeSessions
{
    public sealed class SqliteImageAssetStore : IImageAssetStore
    {
        const string SelectImageSql = "SELECT image_data FROM media_assets WHERE image_id = ?;";

        readonly IDocumentStore _documentStore;
        readonly ILogger        _logger;

        public SqliteImageAssetStore(IDocumentStore documentStore, ILogger logger)
        {
            _documentStore = documentStore;
            _logger        = logger;
        }

        public async Task<Result<byte[]>> GetAsync(Guid imageId, CancellationToken cancellationToken = default)
        {
            try
            {
                await using IQuerySession session = _documentStore.QuerySession();
                IReadOnlyList<byte[]> images =
                    await session.AdvancedSql.QueryAsync<byte[]>(SelectImageSql,
                                                                 cancellationToken,
                                                                 imageId.ToString("D")).ConfigureAwait(false);

                return images.Count == 0
                    ? Result.Fail<byte[]>($"Image asset {imageId} was not found.")
                    : Result.Ok(images[0]);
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