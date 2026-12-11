namespace MyLittleRangeBook.Firearms
{
    public interface IFirearmRoundCountService
    {
        Task<Result<IReadOnlyList<FirearmRoundCount>>> GetRoundCountsAsync(
            CancellationToken cancellationToken = default);
    }
}
