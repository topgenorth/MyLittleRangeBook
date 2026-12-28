using Fisher;
using JasperFx.Events;

namespace MyLittleRangeBook.RangeSessions.GoogleSheets
{
    public sealed class GoogleSheetsRangeSessionExporter : IGoogleSheetsRangeSessionExporter
    {
        const int EventPageSize = 500;

        public async Task<Result<IReadOnlyList<GoogleSheetsSyncEventRow>>> ExportAsync(
            IDocumentSession session,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(session);

            try
            {
                List<RangeSessionCreation> creations = [];
                List<RoundCountAdjustment> adjustments = [];
                long totalCount;
                int pageNumber = 1;
                do
                {
                    var page = await session.Events.QueryEventsAsync(
                            new EventQuery { PageNumber = pageNumber, PageSize = EventPageSize }, cancellationToken)
                        .ConfigureAwait(false);
                    totalCount = page.TotalCount;
                    foreach (IEvent @event in page.Events)
                    {
                        switch (@event.Data)
                        {
                            case SimpleRangeSessionCreatedFromCli:
                            case SimpleRangeSessionCreatedFromGui:
                                creations.Add(new RangeSessionCreation(@event.StreamId, @event.Id, @event.Sequence));
                                break;
                            case FirearmRoundCountAltered adjustment:
                                adjustments.Add(new RoundCountAdjustment(@event.Id, @event.Sequence, adjustment));
                                break;
                        }
                    }

                    pageNumber++;
                } while ((long)(pageNumber - 1) * EventPageSize < totalCount);

                creations.Sort((left, right) => left.Sequence.CompareTo(right.Sequence));
                adjustments.Sort((left, right) => left.Sequence.CompareTo(right.Sequence));
                List<GoogleSheetsSyncEventRow> rows = new(creations.Count + adjustments.Count);
                for (int i = 0; i < creations.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    RangeSessionCreation creation = creations[i];
                    IReadOnlyList<IEvent> events = await session.Events.FetchStreamAsync(
                            creation.StreamId,
                            token: cancellationToken)
                        .ConfigureAwait(false);
                    SimpleRangeSession? rangeSession = RebuildRangeSession(events);
                    if (rangeSession is null)
                    {
                        continue;
                    }

                    rows.Add(new GoogleSheetsSyncEventRow(creation.StreamId,
                                                          creation.EventId,
                                                          i + 1,
                                                          DateOnly.FromDateTime(rangeSession.EventDate),
                                                          rangeSession.FirearmName,
                                                          rangeSession.RangeName,
                                                          rangeSession.RoundsFired,
                                                          rangeSession.AmmoDescription,
                                                          rangeSession.Notes,
                                                          rangeSession.Created,
                                                          rangeSession.Modified,
                                                          rangeSession.IsActive,
                                                          GoogleSheetsSyncEventKind.RangeSession));
                }

                for (int i = 0; i < adjustments.Count; i++)
                {
                    RoundCountAdjustment adjustment = adjustments[i];
                    rows.Add(new GoogleSheetsSyncEventRow(adjustment.EventId,
                                                          adjustment.EventId,
                                                          creations.Count + i + 1,
                                                          adjustment.Data.EventDate,
                                                          adjustment.Data.FirearmName,
                                                          string.Empty,
                                                          adjustment.Data.RoundsDelta,
                                                          adjustment.Data.AmmoDescription,
                                                          adjustment.Data.Notes,
                                                          adjustment.Data.OccurredUtc,
                                                          adjustment.Data.OccurredUtc,
                                                          true,
                                                          GoogleSheetsSyncEventKind.RoundCountAdjustment));
                }

                return Result.Ok<IReadOnlyList<GoogleSheetsSyncEventRow>>(
                    rows.OrderBy(row => row.EventDate).ThenBy(row => row.RowId).ToArray());
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return Result.Fail<IReadOnlyList<GoogleSheetsSyncEventRow>>(ex.ToError());
            }
        }

        static SimpleRangeSession? RebuildRangeSession(IEnumerable<IEvent> events)
        {
            SimpleRangeSession? rangeSession = null;
            foreach (IEvent @event in events.OrderBy(@event => @event.Sequence))
            {
                switch (@event.Data)
                {
                    case SimpleRangeSessionCreatedFromCli:
                        rangeSession ??= new SimpleRangeSession();
                        rangeSession.Apply((IEvent<SimpleRangeSessionCreatedFromCli>)@event);
                        break;
                    case SimpleRangeSessionCreatedFromGui:
                        rangeSession ??= new SimpleRangeSession();
                        rangeSession.Apply((IEvent<SimpleRangeSessionCreatedFromGui>)@event);
                        break;
                    case SimpleRangeSessionModifiedFromGui modifiedEvent:
                        rangeSession?.Apply(modifiedEvent);
                        break;
                    case SimpleRangeSessionDeletedFromGui deletedEvent:
                        rangeSession?.Apply(deletedEvent);
                        break;
                    case SimpleRangeSessionImageAdded imageEvent:
                        rangeSession?.Apply(imageEvent);
                        break;
                }
            }

            return rangeSession;
        }

        sealed record RangeSessionCreation(Guid StreamId, Guid EventId, long Sequence);

        sealed record RoundCountAdjustment(Guid EventId, long Sequence, FirearmRoundCountAltered Data);
    }
}