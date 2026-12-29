namespace MyLittleRangeBook.ImageAssets
{
    public interface IImageAssetStore
    {
        Task<Result<byte[]>> GetAsync(Guid imageId, CancellationToken cancellationToken = default);
    }
}