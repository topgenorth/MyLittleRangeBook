using Fisher;
using Fisher.Linq;
using JasperFx.Events;

namespace MyLittleRangeBook.RangeSessions
{
    public sealed class RangeSessionEventWriter : IRangeSessionEventWriter
    {
        readonly ILogger          _logger;
        readonly IDocumentSession _session;

        public RangeSessionEventWriter(IDocumentSession session, ILogger logger)
        {
            _session = session;
            _logger  = logger;
        }

        public Task<Result> CreateAsync(SimpleRangeSessionCreatedFromCli rangeSessionEvent,
                                         CancellationToken cancellationToken = default) =>
            CreateAsync([rangeSessionEvent], cancellationToken);

        public async Task<Result> CreateAsync(SimpleRangeSessionCreatedFromGui rangeSessionEvent,
                                              CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(rangeSessionEvent.FirearmName))
            {
                return Result.Fail("A firearm name is required.");
            }

            if (rangeSessionEvent.RoundsFired < 0)
            {
                return Result.Fail("Rounds fired must be zero or greater.");
            }

            try
            {
                _session.Events.StartStream<SimpleRangeSession>(rangeSessionEvent.Id, rangeSessionEvent);
                await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to create range session {RangeSessionId}.", rangeSessionEvent.Id);
                return Result.Fail(ex.ToError());
            }
        }

        public async Task<Result> UpdateAsync(SimpleRangeSessionModifiedFromGui rangeSessionEvent,
                                              CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(rangeSessionEvent.FirearmName))
            {
                return Result.Fail("A firearm name is required.");
            }

            if (rangeSessionEvent.RoundsFired < 0)
            {
                return Result.Fail("Rounds fired must be zero or greater.");
            }

            try
            {
                IReadOnlyList<SimpleRangeSession> rangeSessions = await _session.Query<SimpleRangeSession>()
                    .Where(x => x.Id == rangeSessionEvent.Id)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                SimpleRangeSession? rangeSession = rangeSessions.SingleOrDefault();
                if (rangeSession is null || !rangeSession.IsActive)
                {
                    return Result.Fail($"Active range session {rangeSessionEvent.Id} was not found.");
                }

                if (rangeSession.FirearmName != rangeSessionEvent.PreviousFirearmName
                    || rangeSession.RangeName != rangeSessionEvent.PreviousRangeName
                    || rangeSession.RoundsFired != rangeSessionEvent.PreviousRoundsFired)
                {
                    return Result.Fail($"Range session {rangeSessionEvent.Id} changed while it was being edited.");
                }

                _session.Events.Append(rangeSessionEvent.Id, rangeSessionEvent);
                await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to update range session {RangeSessionId}.", rangeSessionEvent.Id);
                return Result.Fail(ex.ToError());
            }
        }

        public async Task<Result> DeleteAsync(Guid rangeSessionId, CancellationToken cancellationToken = default)
        {
            try
            {
                IReadOnlyList<SimpleRangeSession> rangeSessions = await _session.Query<SimpleRangeSession>()
                    .Where(x => x.Id == rangeSessionId)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                SimpleRangeSession? rangeSession = rangeSessions.SingleOrDefault();
                if (rangeSession is null || !rangeSession.IsActive)
                {
                    return Result.Fail($"Active range session {rangeSessionId} was not found.");
                }

                SimpleRangeSessionDeletedFromGui deletedEvent = new(
                    rangeSession.Id,
                    rangeSession.CorrelationId,
                    Guid.CreateVersion7(),
                    rangeSession.EventDate,
                    rangeSession.FirearmName,
                    rangeSession.RangeName,
                    rangeSession.RoundsFired,
                    rangeSession.AmmoDescription,
                    rangeSession.Notes,
                    rangeSession.Created,
                    DateTimeOffset.UtcNow);

                _session.Events.Append(rangeSession.Id, deletedEvent);
                await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to delete range session {RangeSessionId}.", rangeSessionId);
                return Result.Fail(ex.ToError());
            }
        }

        public async Task<Result> CreateAsync(IEnumerable<SimpleRangeSessionCreatedFromCli> rangeSessionEvents,
                                              CancellationToken cancellationToken = default)
        {
            try
            {
                foreach (SimpleRangeSessionCreatedFromCli rangeSessionEvent in rangeSessionEvents)
                {
                    if (string.IsNullOrWhiteSpace(rangeSessionEvent.FirearmName))
                    {
                        return Result.Fail("A firearm name is required.");
                    }

                    if (rangeSessionEvent.RoundsFired < 0)
                    {
                        return Result.Fail("Rounds fired must be zero or greater.");
                    }

                    _session.Events.StartStream<SimpleRangeSession>(rangeSessionEvent.Id, rangeSessionEvent);
                }

                await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to create range sessions.");
                return Result.Fail(ex.ToError());
            }
        }

    }
}
