using System.Security.Cryptography;
using Fisher;

namespace MyLittleRangeBook.ImageAssets
{
    /// <summary>
    ///     Stores the images of firearms and range sessions, and the attachments of recipes, in the <c>media_assets</c>
    ///     table. No other code uses that table. It can hold any file, although its columns are named for images.
    /// </summary>
    public sealed class SqliteImageAssetStore : IImageAssetStore
    {
        const string InsertImageSql = "INSERT INTO media_assets (image_id, image_data) VALUES (?, ?);";
        const string SelectImageSql = "SELECT image_data FROM media_assets WHERE image_id = ?;";

        readonly IDocumentStore _documentStore;
        readonly ILogger        _logger;

        public SqliteImageAssetStore(IDocumentStore documentStore, ILogger logger)
        {
            _documentStore = documentStore;
            _logger        = logger;
        }

        /// <summary>
        ///     Queues a new image on the caller's session, so that it is stored in the same transaction as the event that
        ///     refers to it. Nothing is stored until the caller saves the session.
        /// </summary>
        internal static QueuedImageAsset Queue(IDocumentSession session, NewImage image) => Queue(session, image.Bytes);

        /// <inheritdoc cref="Queue(IDocumentSession, NewImage)" />
        /// <param name="bytes">The contents of any file, already checked.</param>
        internal static QueuedImageAsset Queue(IDocumentSession session, byte[] bytes)
        {
            Guid imageId = Guid.CreateVersion7();
            session.QueueSqlCommand(InsertImageSql, ToKey(imageId), bytes);

            return new QueuedImageAsset(imageId, bytes.LongLength, ComputeHash(bytes));
        }

        /// <returns>The SHA-256 hash, in uppercase hexadecimal.</returns>
        internal static string ComputeHash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

        public async Task<Result<byte[]>> GetAsync(Guid imageId, CancellationToken cancellationToken = default)
        {
            try
            {
                await using IQuerySession session = _documentStore.QuerySession();
                IReadOnlyList<byte[]> images =
                    await session.AdvancedSql.QueryAsync<byte[]>(SelectImageSql,
                                                                 cancellationToken,
                                                                 ToKey(imageId)).ConfigureAwait(false);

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

        static string ToKey(Guid imageId) => imageId.ToString("D");
    }

    /// <summary>
    ///     An image queued by <c>SqliteImageAssetStore.Queue</c>.
    /// </summary>
    /// <param name="ImageId">The new ID of the image.</param>
    /// <param name="ByteLength">The size of the image.</param>
    /// <param name="ContentHash">The SHA-256 hash of the image, in uppercase hexadecimal.</param>
    readonly record struct QueuedImageAsset(Guid ImageId, long ByteLength, string ContentHash);
}
