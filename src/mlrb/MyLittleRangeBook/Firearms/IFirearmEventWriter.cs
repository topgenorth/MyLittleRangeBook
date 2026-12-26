using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Firearms
{
    public interface IFirearmEventWriter
    {
        Task<Result<Guid>> CreateAsync(string? firearmName,
                                       MlrbId cartridgeId,
                                       FirearmType type,
                                       CancellationToken cancellationToken = default);

        Task<Result<DateTimeOffset>> UpdateDetailsAsync(Guid firearmId,
                                                        MlrbId cartridgeId,
                                                        FirearmType type,
                                                        string? modificationDescription = null,
                                                        CancellationToken cancellationToken = default);

        Task<Result<FirearmImageAddedToFirearm>> AddImageAsync(Guid firearmId,
                                                               string originalFileName,
                                                               string mediaType,
                                                               byte[] imageBytes,
                                                               CancellationToken cancellationToken = default);
    }
}