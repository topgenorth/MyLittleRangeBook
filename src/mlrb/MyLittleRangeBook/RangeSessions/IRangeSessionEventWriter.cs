namespace MyLittleRangeBook.RangeSessions
{
    public interface IRangeSessionEventWriter
    {
        Task<Result> CreateAsync(SimpleRangeSessionCreatedFromCli rangeSessionEvent,
                                 CancellationToken cancellationToken = default);

        Task<Result> CreateAsync(SimpleRangeSessionCreatedFromGui rangeSessionEvent,
                                 CancellationToken cancellationToken = default);

        Task<Result> UpdateAsync(SimpleRangeSessionModifiedFromGui rangeSessionEvent,
                                 CancellationToken cancellationToken = default);

        Task<Result> DeleteAsync(Guid rangeSessionId, CancellationToken cancellationToken = default);

        Task<Result<SimpleRangeSessionImageAdded>> AddImageAsync(Guid rangeSessionId,
                                                                  string originalFileName,
                                                                  string mediaType,
                                                                  byte[] imageBytes,
                                                                  CancellationToken cancellationToken = default);

        Task<Result> CreateAsync(IEnumerable<SimpleRangeSessionCreatedFromCli> rangeSessionEvents,
                                 CancellationToken cancellationToken = default);
    }
}
