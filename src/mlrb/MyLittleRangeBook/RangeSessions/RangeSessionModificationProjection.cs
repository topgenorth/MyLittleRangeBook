using Fisher;
using Fisher.Projections;
using MyLittleRangeBook.Firearms;

namespace MyLittleRangeBook.RangeSessions
{

    public sealed partial class RangeSessionModificationProjection : EventProjection
    {
        const string DecrementRangeVisitCountSql = """
                                                   UPDATE range_visit_counts
                                                   SET visit_count = visit_count - 1
                                                   WHERE range_name = ?;
                                                   """;

        const string IncrementRangeVisitCountSql = """
                                                  INSERT INTO range_visit_counts (range_name, visit_count)
                                                  VALUES (?, 1)
                                                  ON CONFLICT(range_name) DO UPDATE SET
                                                      visit_count = visit_count + 1;
                                                  """;

        public void Project(SimpleRangeSessionModifiedFromGui rangeSessionEvent, IDocumentSession session)
        {
            if (FirearmRoundCountSql.SameFirearm(rangeSessionEvent.PreviousFirearmName, rangeSessionEvent.FirearmName))
            {
                FirearmRoundCountSql.Adjust(session,
                                            rangeSessionEvent.FirearmName,
                                            rangeSessionEvent.RoundsFired - rangeSessionEvent.PreviousRoundsFired);
            }
            else
            {
                FirearmRoundCountSql.Adjust(session,
                                            rangeSessionEvent.PreviousFirearmName,
                                            -rangeSessionEvent.PreviousRoundsFired);
                FirearmRoundCountSql.Add(session, rangeSessionEvent.FirearmName, rangeSessionEvent.RoundsFired);
            }

            string previousRangeName = rangeSessionEvent.PreviousRangeName.Trim();
            string rangeName = rangeSessionEvent.RangeName.Trim();
            bool previouslyVisited = rangeSessionEvent.PreviousRoundsFired > 0
                                     && !string.IsNullOrWhiteSpace(previousRangeName);
            bool willVisit = rangeSessionEvent.RoundsFired > 0 && !string.IsNullOrWhiteSpace(rangeName);
            bool rangeChanged = !string.Equals(previousRangeName, rangeName, StringComparison.Ordinal);

            if (previouslyVisited && (!willVisit || rangeChanged))
            {
                session.QueueSqlCommand(DecrementRangeVisitCountSql, previousRangeName);
            }

            if (willVisit && (!previouslyVisited || rangeChanged))
            {
                session.QueueSqlCommand(IncrementRangeVisitCountSql, rangeName);
            }
        }
    }
}
