using Fisher;
using Fisher.Projections;

namespace MyLittleRangeBook.RangeSessions
{
    public partial class SimpleRangeSessionProjector : EventProjection
    {
        public void Project(SimpleRangeSessionCreatedFromCli @event, IDocumentSession ops)
        {
            SimpleRangeSession srs = new(@event.EventDate.ToUtcDateTimeOffset())
                                     {
                                         Id              = @event.Id,
                                         CorrelationId   = @event.CorrelationId,
                                         CausationId     = @event.CausationId,
                                         FirearmName     = @event.FirearmName,
                                         RangeName       = @event.RangeName,
                                         RoundsFired     = @event.RoundsFired,
                                         AmmoDescription = @event.AmmoDescription,
                                         Notes           = @event.Notes,
                                         Created         = @event.OccurredUtc,
                                         Modified        = @event.OccurredUtc,
                                         IsActive        = true,
                                     };
            ops.Store(srs);
        }

        public void Project(SimpleRangeSessionCreatedFromGui @event, IDocumentSession ops)
        {
            SimpleRangeSession srs = new(@event.EventDate.ToUtcDateTimeOffset())
                                     {
                                         Id              = @event.Id,
                                         CorrelationId   = @event.CorrelationId,
                                         CausationId     = @event.CausationId,
                                         FirearmName     = @event.FirearmName,
                                         RangeName       = @event.RangeName,
                                         RoundsFired     = @event.RoundsFired,
                                         AmmoDescription = @event.AmmoDescription,
                                         Notes           = @event.Notes,
                                         Created         = @event.OccurredUtc,
                                         Modified        = @event.OccurredUtc,
                                         IsActive        = true,
                                     };
            ops.Store(srs);
        }
    }
}