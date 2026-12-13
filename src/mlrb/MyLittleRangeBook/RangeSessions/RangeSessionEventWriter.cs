using Fisher;
using JasperFx.Events;
using MyLittleRangeBook.Firearms;

namespace MyLittleRangeBook.RangeSessions
{
    public sealed class RangeSessionEventWriter : IRangeSessionEventWriter
    {
        readonly IFirearmsService _firearmsService;
        readonly ILogger _logger;
        readonly IDocumentSession _session;

        public RangeSessionEventWriter(IDocumentSession session,
                                       IFirearmsService firearmsService,
                                       ILogger logger)
        {
            _session = session;
            _firearmsService = firearmsService;
            _logger = logger;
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

                Result<Guid> firearm = await _firearmsService
                    .FetchStreamIdForFirearm(rangeSessionEvent.FirearmName.Trim(), cancellationToken)
                    .ConfigureAwait(false);
                if (firearm.IsFailed)
                {
                    return Result.Fail(firearm.Errors);
                }

                List<object> sideEffects = CollectFirearmSideEffects(
                    rangeSessionEvent.FirearmName,
                    rangeSessionEvent.RangeName,
                    rangeSessionEvent.RoundsFired,
                    rangeSessionEvent.AmmoDescription,
                    rangeSessionEvent.Notes,
                    rangeSessionEvent.Id,
                    rangeSessionEvent.Id,
                    rangeSessionEvent.OccurredUtc);

                if (sideEffects.Count > 0)
                {
                    _session.Events.Append(firearm.Value, sideEffects);
                }

                await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok();
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to create range session {RangeSessionId}.", rangeSessionEvent.Id);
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

                    Result<Guid> firearm = await _firearmsService
                        .FetchStreamIdForFirearm(rangeSessionEvent.FirearmName.Trim(), cancellationToken)
                        .ConfigureAwait(false);
                    if (firearm.IsFailed)
                    {
                        return Result.Fail(firearm.Errors);
                    }

                    List<object> sideEffects = CollectFirearmSideEffects(
                        rangeSessionEvent.FirearmName,
                        rangeSessionEvent.RangeName,
                        rangeSessionEvent.RoundsFired,
                        rangeSessionEvent.AmmoDescription,
                        rangeSessionEvent.Notes,
                        rangeSessionEvent.CorrelationId,
                        rangeSessionEvent.CausationId,
                        rangeSessionEvent.OccurredUtc);

                    if (sideEffects.Count > 0)
                    {
                        _session.Events.Append(firearm.Value, sideEffects);
                    }
                }

                await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok();
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to create range sessions.");
                return Result.Fail(ex.ToError());
            }
        }

        public static List<object> CollectFirearmSideEffects(string firearmName,
                                                               string rangeName,
                                                               int roundsFired,
                                                               string? ammoDescription,
                                                               string? notes,
                                                               Guid correlationId,
                                                               Guid causationId,
                                                               DateTimeOffset occurredUtc)
        {
            List<object> events = [];
            string normalizedAmmo = ammoDescription?.Trim() ?? string.Empty;
            string normalizedNotes = notes?.Trim() ?? string.Empty;
            string normalizedRange = rangeName.Trim();

            if (!string.IsNullOrWhiteSpace(normalizedRange))
            {
                events.Add(new FirearmUsedAtRange(
                    firearmName.Trim(),
                    correlationId,
                    causationId,
                    normalizedRange,
                    roundsFired,
                    string.IsNullOrWhiteSpace(normalizedAmmo) ? null : normalizedAmmo,
                    occurredUtc));
            }
            else if (roundsFired != 0)
            {
                events.Add(new FirearmRoundCountAltered(
                    firearmName.Trim(),
                    correlationId,
                    causationId,
                    roundsFired,
                    occurredUtc,
                    string.IsNullOrWhiteSpace(normalizedAmmo) ? null : normalizedAmmo));
            }

            if (!string.IsNullOrWhiteSpace(normalizedAmmo))
            {
                events.Add(new FirearmUsedAmmo(
                    firearmName.Trim(),
                    correlationId,
                    causationId,
                    normalizedAmmo,
                    string.IsNullOrWhiteSpace(normalizedNotes) ? null : normalizedNotes,
                    occurredUtc));
            }

            if (!string.IsNullOrWhiteSpace(normalizedNotes))
            {
                events.Add(new FirearmNoteAdded(
                    firearmName.Trim(),
                    correlationId,
                    causationId,
                    normalizedNotes,
                    occurredUtc));
            }

            return events;
        }
    }
}
