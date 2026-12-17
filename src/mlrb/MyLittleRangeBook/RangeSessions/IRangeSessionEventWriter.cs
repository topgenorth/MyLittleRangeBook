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

        Task<Result<IReadOnlyList<RangeSessionImportOutcome>>> ImportFromCsvAsync(
            IEnumerable<RangeSessionImportRequest> rangeSessionEvents,
            CancellationToken cancellationToken = default);
    }

    public enum RangeSessionImportKind
    {
        RangeSession,
        RoundCountAdjustment
    }

    public sealed record RangeSessionImportRequest(Guid? EventId,
                                                   SimpleRangeSessionCreatedFromCli RangeSessionEvent);

    public sealed record RangeSessionImportOutcome(Guid EventId,
                                                   bool Imported,
                                                   RangeSessionImportKind Kind = RangeSessionImportKind.RangeSession);
}
