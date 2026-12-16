using Fisher;
using Fisher.Projections;
using MyLittleRangeBook.Firearms;

namespace MyLittleRangeBook.RangeSessions
{
    public sealed partial class RangeSessionDeletionProjection : EventProjection
    {
        const string DecrementRangeVisitCountSql = """
                                                    UPDATE range_visit_counts
                                                    SET visit_count = visit_count - 1
                                                    WHERE range_name = ?;
                                                    """;

        public void Project(SimpleRangeSessionDeletedFromGui rangeSessionEvent, IDocumentSession session)
        {
            FirearmRoundCountSql.Adjust(session, rangeSessionEvent.FirearmName, -rangeSessionEvent.RoundsFired);

            if (rangeSessionEvent.RoundsFired == 0 || string.IsNullOrWhiteSpace(rangeSessionEvent.RangeName))
            {
                return;
            }

            session.QueueSqlCommand(DecrementRangeVisitCountSql, rangeSessionEvent.RangeName.Trim());
        }
    }
}
