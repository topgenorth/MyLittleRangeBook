using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using Fisher;
using JasperFx.Events;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.RangeSessions
{
    public static class SimpleRangeSessionCsvExporter
    {
        // TODO: Add JSON export support in a future iteration.
        const int EventPageSize = 500;
        static readonly string[] CsvHeaders =
        [
            "Id",
            "RowId",
            "EventDate",
            "FirearmName",
            "RangeName",
            "RoundsFired",
            "AmmoDescription",
            "Notes",
            "Created",
            "Modified",
            "mlrb_event_id"
        ];

        public static async Task<int> ExportAsync(IDocumentSession session,
                                                  Stream outputStream,
                                                  CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(session);
            ArgumentNullException.ThrowIfNull(outputStream);

            List<ExportRow> rows = await GetRangeSessionRowsAsync(session, cancellationToken).ConfigureAwait(false);
            await WriteCsvAsync(outputStream, rows, cancellationToken).ConfigureAwait(false);
            return rows.Count;
        }

        static async Task<List<ExportRow>> GetRangeSessionRowsAsync(IDocumentSession session,
                                                                     CancellationToken cancellationToken)
        {
            List<RangeSessionCreation> creations = [];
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
                    if (@event.Data is SimpleRangeSessionCreatedFromCli or SimpleRangeSessionCreatedFromGui)
                    {
                        creations.Add(new RangeSessionCreation(@event.StreamId, @event.Id, @event.Sequence));
                    }
                }

                pageNumber++;
            } while ((long)(pageNumber - 1) * EventPageSize < totalCount);

            creations.Sort((left, right) => left.Sequence.CompareTo(right.Sequence));
            List<ExportRow> rows = new(creations.Count);
            for (int i = 0; i < creations.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RangeSessionCreation creation = creations[i];
                IReadOnlyList<IEvent> events = await session.Events.FetchStreamAsync(creation.StreamId,
                                                                                      token: cancellationToken)
                    .ConfigureAwait(false);
                SimpleRangeSession? rangeSession = RebuildRangeSession(events);
                if (rangeSession is { IsActive: true })
                {
                    rows.Add(new ExportRow(i + 1, creation.StreamId, creation.EventId, rangeSession));
                }
            }

            return rows.OrderBy(row => row.RangeSession.EventDate)
                .ThenBy(row => row.RowId)
                .ToList();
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

        static async Task WriteCsvAsync(Stream outputStream,
                                        IEnumerable<ExportRow> rows,
                                        CancellationToken cancellationToken)
        {
            await using StreamWriter writer = new(outputStream, new UTF8Encoding(false), leaveOpen: true);
            using CsvWriter csv = new(writer, new CsvConfiguration(CultureInfo.InvariantCulture), leaveOpen: true);

            foreach (string header in CsvHeaders)
            {
                csv.WriteField(header);
            }

            csv.NextRecord();
            foreach (ExportRow row in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                SimpleRangeSession rangeSession = row.RangeSession;
                csv.WriteField(MlrbId.FromExistingGuid(row.RangeSessionId).ToUlidString());
                csv.WriteField(row.RowId.ToString(CultureInfo.InvariantCulture));
                csv.WriteField(DateOnly.FromDateTime(rangeSession.EventDate)
                    .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                csv.WriteField(rangeSession.FirearmName);
                csv.WriteField(rangeSession.RangeName);
                csv.WriteField(rangeSession.RoundsFired.ToString(CultureInfo.InvariantCulture));
                csv.WriteField(rangeSession.AmmoDescription);
                csv.WriteField(rangeSession.Notes);
                csv.WriteField(rangeSession.Created.ToString("O", CultureInfo.InvariantCulture));
                csv.WriteField(rangeSession.Modified.ToString("O", CultureInfo.InvariantCulture));
                csv.WriteField(row.EventId.ToString("D"));
                csv.NextRecord();
            }

            csv.Flush();
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        sealed record RangeSessionCreation(Guid StreamId, Guid EventId, long Sequence);

        sealed record ExportRow(int RowId, Guid RangeSessionId, Guid EventId, SimpleRangeSession RangeSession);
    }
}