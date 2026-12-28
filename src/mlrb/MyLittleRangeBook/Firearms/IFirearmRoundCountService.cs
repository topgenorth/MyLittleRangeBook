namespace MyLittleRangeBook.Firearms
{
    public interface IFirearmRoundCountService
    {
        Task<Result<IReadOnlyList<FirearmRoundCount>>> GetRoundCountsAsync(
            CancellationToken cancellationToken = default);

        /// <summary>
        ///     Replaces the stored round count of every firearm with the count obtained by replaying all the recorded
        ///     events. Doesn't append any events, because nothing happened to the firearms.
        /// </summary>
        /// <param name="cancellationToken"></param>
        /// <returns>
        ///     The counts that were wrong, ordered by firearm name; empty if they were all correct. On failure the stored
        ///     counts are unchanged.
        /// </returns>
        Task<Result<IReadOnlyList<FirearmRoundCountCorrection>>> RecalculateRoundCountsAsync(
            CancellationToken cancellationToken = default);
    }
}
