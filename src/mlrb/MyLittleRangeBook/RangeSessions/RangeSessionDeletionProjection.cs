using Fisher;
using Fisher.Projections;

namespace MyLittleRangeBook.RangeSessions
{
    public sealed partial class RangeSessionDeletionProjection : EventProjection
    {
        const string DecrementFirearmRoundCountSql = """
                                                     UPDATE firearm_round_counts
                                                     SET round_count = round_count - ?
                                                     WHERE firearm_name = ?;
                                                     """;

        const string DecrementRangeVisitCountSql = """
                                                    UPDATE range_visit_counts
                                                    SET visit_count = visit_count - 1
                                                    WHERE range_name = ?;
                                                    """;

        public void Project(SimpleRangeSessionDeletedFromGui rangeSessionEvent, IDocumentSession session)
        {
            if (rangeSessionEvent.RoundsFired > 0)
            {
                session.QueueSqlCommand(
                    DecrementFirearmRoundCountSql,
                    rangeSessionEvent.RoundsFired,
                    rangeSessionEvent.FirearmName);
            }

            if (rangeSessionEvent.RoundsFired == 0 || string.IsNullOrWhiteSpace(rangeSessionEvent.RangeName))
            {
                return;
            }

            session.QueueSqlCommand(DecrementRangeVisitCountSql, rangeSessionEvent.RangeName.Trim());
        }
    }
}
