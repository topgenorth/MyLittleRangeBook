namespace MyLittleRangeBook.RangeSessions
{
    public interface IRangeSessionEventWriter
    {
        Task<Result> CreateAsync(SimpleRangeSessionCreatedFromCli rangeSessionEvent,
                                 CancellationToken cancellationToken = default);

        Task<Result> CreateAsync(SimpleRangeSessionCreatedFromGui rangeSessionEvent,
                                 CancellationToken cancellationToken = default);

        Task<Result> CreateAsync(IEnumerable<SimpleRangeSessionCreatedFromCli> rangeSessionEvents,
                                 CancellationToken cancellationToken = default);
    }
}
