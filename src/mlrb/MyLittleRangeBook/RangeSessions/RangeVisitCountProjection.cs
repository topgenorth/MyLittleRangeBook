using Fisher;
using Fisher.Projections;

namespace MyLittleRangeBook.RangeSessions
{
    public sealed partial class RangeVisitProjection : EventProjection
    {
        const string IncrementVisitCountSql = """
                                              INSERT INTO range_visit_counts (range_name, visit_count)
                                              VALUES (?, 1)
                                              ON CONFLICT(range_name) DO UPDATE SET
                                                  visit_count = visit_count + 1;
                                              """;

        public void Project(SimpleRangeSessionCreatedFromCli rangeSessionEvent, IDocumentSession session) =>
            Project(rangeSessionEvent.RangeName, rangeSessionEvent.RoundsFired, session);

        public void Project(SimpleRangeSessionCreatedFromGui rangeSessionEvent, IDocumentSession session) =>
            Project(rangeSessionEvent.RangeName, rangeSessionEvent.RoundsFired, session);

        static void Project(string rangeName, int roundsFired, IDocumentSession session)
        {
            if (roundsFired == 0 || string.IsNullOrWhiteSpace(rangeName))
            {
                return;
            }

            session.QueueSqlCommand(IncrementVisitCountSql, rangeName.Trim());
        }
    }
}
