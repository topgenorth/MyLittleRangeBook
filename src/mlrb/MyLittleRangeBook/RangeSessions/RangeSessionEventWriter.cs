using MyLittleRangeBook.RangeSessions.GoogleSheets;
using System.Security.Cryptography;
using Fisher;
using Fisher.Linq;
using JasperFx.Events;
using MyLittleRangeBook.Firearms;

namespace MyLittleRangeBook.RangeSessions
{
    public sealed class RangeSessionEventWriter : IRangeSessionEventWriter
    {
        const string InsertImageSql = "INSERT INTO media_assets (image_id, image_data) VALUES (?, ?);";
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
                SimpleRangeSessionCreatedFromGui createEvent = rangeSessionEvent with
                {
                    CausationId = GetCausationId(rangeSessionEvent.CausationId, rangeSessionEvent.Id)
                };

                Result<Guid> firearmResult = await _session.FindFirearmAsync(createEvent.FirearmName,
                                                                              cancellationToken)
                                                            .ConfigureAwait(false);
                if (firearmResult.IsFailed)
                {
                    return Result.Fail(firearmResult.Errors.First().Message);
                }

                _session.Events.StartStream<SimpleRangeSession>(createEvent.Id, createEvent);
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

                SimpleRangeSessionModifiedFromGui updateEvent = rangeSessionEvent with
                {
                    CausationId = GetCausationId(rangeSessionEvent.CausationId, rangeSessionEvent.Id),
                    PreviousFirearmName = rangeSession.FirearmName,
                    PreviousRangeName = rangeSession.RangeName,
                    PreviousRoundsFired = rangeSession.RoundsFired
                };

                _session.Events.Append(updateEvent.Id, updateEvent);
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

        public async Task<Result<SimpleRangeSessionImageAdded>> AddImageAsync(Guid rangeSessionId,
                                                                              string originalFileName,
                                                                              string mediaType,
                                                                              byte[] imageBytes,
                                                                              CancellationToken cancellationToken = default)
        {
            if (rangeSessionId == Guid.Empty)
            {
                return Result.Fail<SimpleRangeSessionImageAdded>("A range session ID is required.");
            }

            if (string.IsNullOrWhiteSpace(originalFileName))
            {
                return Result.Fail<SimpleRangeSessionImageAdded>("An original file name is required.");
            }

            if (string.IsNullOrWhiteSpace(mediaType))
            {
                return Result.Fail<SimpleRangeSessionImageAdded>("An image media type is required.");
            }

            if (imageBytes is not { Length: > 0 })
            {
                return Result.Fail<SimpleRangeSessionImageAdded>("The image file is empty.");
            }

            try
            {
                IReadOnlyList<SimpleRangeSession> rangeSessions = await _session.Query<SimpleRangeSession>()
                    .Where(x => x.Id == rangeSessionId)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                SimpleRangeSession? rangeSession = rangeSessions.SingleOrDefault();
                if (rangeSession is null || !rangeSession.IsActive)
                {
                    return Result.Fail<SimpleRangeSessionImageAdded>(
                        $"Active range session {rangeSessionId} was not found.");
                }

                SimpleRangeSessionImageAdded imageEvent = new(rangeSessionId,
                                                               Guid.CreateVersion7(),
                                                               rangeSessionId,
                                                               rangeSessionId,
                                                               Path.GetFileName(originalFileName.Replace('\\', '/')),
                                                               mediaType,
                                                               imageBytes.LongLength,
                                                               Convert.ToHexString(SHA256.HashData(imageBytes)),
                                                               DateTimeOffset.UtcNow);

                _session.QueueSqlCommand(InsertImageSql, imageEvent.ImageId.ToString("D"), imageBytes);
                _session.Events.Append(rangeSessionId, imageEvent);
                await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok(imageEvent);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to add an image to range session {RangeSessionId}.", rangeSessionId);
                return Result.Fail<SimpleRangeSessionImageAdded>(ex.ToError());
            }
        }

        public async Task<Result> CreateAsync(IEnumerable<SimpleRangeSessionCreatedFromCli> rangeSessionEvents,
                                              CancellationToken cancellationToken = default)
        {
            try
            {
                HashSet<string> firearmsStarted = new(StringComparer.Ordinal);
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

                    SimpleRangeSessionCreatedFromCli createEvent = rangeSessionEvent with
                    {
                        CausationId = GetCausationId(rangeSessionEvent.CausationId, rangeSessionEvent.Id)
                    };

                    string firearmNameKey = Firearm.NormalizeName(createEvent.FirearmName);
                    if (firearmsStarted.Add(firearmNameKey))
                    {
                        Result<Guid> firearmResult = await _session.FindFirearmAsync(
                            createEvent.FirearmName,
                            cancellationToken).ConfigureAwait(false);
                        if (firearmResult.IsFailed)
                        {
                            return Result.Fail(firearmResult.Errors.First().Message);
                        }
                    }

                    _session.Events.StartStream<SimpleRangeSession>(createEvent.Id, createEvent);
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

        public async Task<Result<IReadOnlyList<RangeSessionImportOutcome>>> ImportFromCsvAsync(
            IEnumerable<RangeSessionImportRequest> rangeSessionEvents,
            CancellationToken cancellationToken = default)
        {
            try
            {
                List<RangeSessionImportRequest> requests = rangeSessionEvents.ToList();
                HashSet<Guid> requestedEventIds = [];
                foreach (RangeSessionImportRequest request in requests)
                {
                    if (request.EventId is Guid eventId &&
                        (eventId == Guid.Empty || !requestedEventIds.Add(eventId)))
                    {
                        return Result.Fail<IReadOnlyList<RangeSessionImportOutcome>>(
                            "Import event IDs must be non-empty and unique.");
                    }

                    if (string.IsNullOrWhiteSpace(request.RangeSessionEvent.FirearmName))
                    {
                        return Result.Fail<IReadOnlyList<RangeSessionImportOutcome>>("A firearm name is required.");
                    }
                }

                Guid[] requestedEventIdArray = requestedEventIds.ToArray();
                HashSet<Guid> existingSessionEventIds = [];
                HashSet<Guid> existingAdjustmentEventIds = [];
                if (requestedEventIdArray.Length > 0)
                {
                    IReadOnlyList<SimpleRangeSession> existingSessions = await _session
                        .Query<SimpleRangeSession>()
                        .Where(session => requestedEventIdArray.Contains(session.CreationEventId))
                        .ToListAsync(cancellationToken)
                        .ConfigureAwait(false);
                    existingSessionEventIds = existingSessions.Select(session => session.CreationEventId).ToHashSet();

                    IReadOnlyList<RoundCountAdjustmentImportIdentity> existingAdjustments = await _session
                        .Query<RoundCountAdjustmentImportIdentity>()
                        .Where(adjustment => requestedEventIdArray.Contains(adjustment.Id))
                        .ToListAsync(cancellationToken)
                        .ConfigureAwait(false);
                    existingAdjustmentEventIds = existingAdjustments.Select(adjustment => adjustment.Id).ToHashSet();

                    IReadOnlyList<SimpleRangeSession> anyExistingSessions = await _session.Query<SimpleRangeSession>()
                        .Take(1)
                        .ToListAsync(cancellationToken)
                        .ConfigureAwait(false);
                    IReadOnlyList<RoundCountAdjustmentImportIdentity> anyExistingAdjustments =
                        await _session.Query<RoundCountAdjustmentImportIdentity>()
                            .Take(1)
                            .ToListAsync(cancellationToken)
                            .ConfigureAwait(false);
                    bool hasImportHistory = anyExistingSessions.Count > 0 || anyExistingAdjustments.Count > 0;
                    if (hasImportHistory)
                    {
                        Guid[] unknownEventIds = requestedEventIdArray
                            .Where(eventId => !existingSessionEventIds.Contains(eventId) &&
                                              !existingAdjustmentEventIds.Contains(eventId))
                            .ToArray();
                        if (unknownEventIds.Length > 0)
                        {
                            return Result.Fail<IReadOnlyList<RangeSessionImportOutcome>>(
                                $"Import event ID {unknownEventIds[0]} does not identify an existing range session or round-count adjustment.");
                        }
                    }
                }

                List<RangeSessionImportOutcome> outcomes = new(requests.Count);
                Dictionary<string, Guid> firearmIdsByName = new(StringComparer.Ordinal);
                foreach (RangeSessionImportRequest request in requests)
                {
                    if (request.EventId is Guid existingEventId &&
                        (existingSessionEventIds.Contains(existingEventId) ||
                         existingAdjustmentEventIds.Contains(existingEventId)))
                    {
                        RangeSessionImportKind existingKind = existingAdjustmentEventIds.Contains(existingEventId)
                            ? RangeSessionImportKind.RoundCountAdjustment
                            : RangeSessionImportKind.RangeSession;
                        outcomes.Add(new RangeSessionImportOutcome(existingEventId, false, existingKind));
                        continue;
                    }

                    SimpleRangeSessionCreatedFromCli rangeSessionEvent = request.RangeSessionEvent;
                    if (rangeSessionEvent.RoundsFired < 0)
                    {
                        FirearmRoundCountAltered adjustmentData = new(
                            rangeSessionEvent.FirearmName,
                            rangeSessionEvent.CorrelationId,
                            rangeSessionEvent.CausationId,
                            rangeSessionEvent.RoundsFired,
                            DateTimeOffset.UtcNow,
                            rangeSessionEvent.EventDate,
                            rangeSessionEvent.AmmoDescription,
                            rangeSessionEvent.Notes);
                        if (_session.Events.BuildEvent(adjustmentData) is not Event<FirearmRoundCountAltered>
                            stagedAdjustment)
                        {
                            throw new InvalidOperationException("Fisher did not stage the round-count adjustment event.");
                        }

                        FirearmRoundCountAltered adjustedData = adjustmentData with
                        {
                            CorrelationId = rangeSessionEvent.CorrelationId == Guid.Empty
                                ? stagedAdjustment.Id
                                : rangeSessionEvent.CorrelationId,
                            CausationId = GetCausationId(rangeSessionEvent.CausationId, stagedAdjustment.Id)
                        };
                        stagedAdjustment.Data = adjustedData;

                        string adjustmentFirearmNameKey = Firearm.NormalizeName(adjustedData.FirearmName);
                        if (!firearmIdsByName.TryGetValue(adjustmentFirearmNameKey, out Guid firearmId))
                        {
                            Result<Guid> firearmResult = await _session.FindFirearmAsync(
                                adjustedData.FirearmName,
                                cancellationToken).ConfigureAwait(false);
                            if (firearmResult.IsFailed)
                            {
                                return Result.Fail<IReadOnlyList<RangeSessionImportOutcome>>(
                                    firearmResult.Errors.First().Message);
                            }

                            firearmId = firearmResult.Value;
                            firearmIdsByName.Add(adjustmentFirearmNameKey, firearmId);
                        }

                        _session.Events.Append(firearmId, stagedAdjustment);
                        outcomes.Add(new RangeSessionImportOutcome(
                            stagedAdjustment.Id,
                            true,
                            RangeSessionImportKind.RoundCountAdjustment));
                        continue;
                    }

                    StreamAction stream = _session.Events.StartStream<SimpleRangeSession>(rangeSessionEvent);
                    if (stream.Events.SingleOrDefault() is not Event<SimpleRangeSessionCreatedFromCli> stagedEvent)
                    {
                        throw new InvalidOperationException("Fisher did not stage the range-session creation event.");
                    }

                    SimpleRangeSessionCreatedFromCli createEvent = rangeSessionEvent with
                    {
                        Id = stream.Id,
                        CorrelationId = rangeSessionEvent.CorrelationId == Guid.Empty
                            ? stream.Id
                            : rangeSessionEvent.CorrelationId,
                        CausationId = GetCausationId(rangeSessionEvent.CausationId, stream.Id)
                    };
                    stagedEvent.Data = createEvent;

                    string firearmNameKey = Firearm.NormalizeName(createEvent.FirearmName);
                    if (!firearmIdsByName.ContainsKey(firearmNameKey))
                    {
                        Result<Guid> firearmResult = await _session.FindFirearmAsync(
                            createEvent.FirearmName,
                            cancellationToken).ConfigureAwait(false);
                        if (firearmResult.IsFailed)
                        {
                            return Result.Fail<IReadOnlyList<RangeSessionImportOutcome>>(
                                firearmResult.Errors.First().Message);
                        }

                        firearmIdsByName.Add(firearmNameKey, firearmResult.Value);
                    }

                    outcomes.Add(new RangeSessionImportOutcome(
                        stagedEvent.Id,
                        true,
                        RangeSessionImportKind.RangeSession));
                }

                if (outcomes.Any(outcome => outcome.Imported))
                {
                    await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }

                return Result.Ok<IReadOnlyList<RangeSessionImportOutcome>>(outcomes);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (GoogleSheetsAccessLog.IsSyncing)
                {
                    // The exception message could quote sheet contents, which are never logged.
                    _logger.Error("Failed to import range sessions from Google Sheets: {ExceptionType}{NewLine}{StackTrace}",
                                  ex.GetType().Name, Environment.NewLine, ex.StackTrace);
                }
                else
                {
                    _logger.Error(ex, "Failed to import range sessions from CSV.");
                }

                return Result.Fail<IReadOnlyList<RangeSessionImportOutcome>>(ex.ToError());
            }
        }

        static Guid GetCausationId(Guid causationId, Guid eventId) =>
            causationId == Guid.Empty ? eventId : causationId;

    }
}
