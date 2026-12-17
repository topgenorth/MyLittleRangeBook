namespace MyLittleRangeBook.RangeSessions
{
    public interface IImageAssetStore
    {
        Task<Result<byte[]>> GetAsync(Guid imageId, CancellationToken cancellationToken = default);
    }
}