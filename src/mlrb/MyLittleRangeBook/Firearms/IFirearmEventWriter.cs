namespace MyLittleRangeBook.Firearms
{
    public interface IFirearmEventWriter
    {
        Task<Result<FirearmImageAddedToFirearm>> AddImageAsync(Guid firearmId,
                                                               string originalFileName,
                                                               string mediaType,
                                                               byte[] imageBytes,
                                                               CancellationToken cancellationToken = default);
    }
}