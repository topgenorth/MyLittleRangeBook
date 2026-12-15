using Fisher;
using Fisher.Projections;

namespace MyLittleRangeBook.RangeSessions
{
    public sealed partial class RangeSessionModificationProjection : EventProjection
    {
        const string AdjustFirearmRoundCountSql = """
                                                  UPDATE firearm_round_counts
                                                  SET round_count = round_count + ?
                                                  WHERE firearm_name = ?;
                                                  """;

        const string UpsertFirearmRoundCountSql = """
                                                  INSERT INTO firearm_round_counts (firearm_name, round_count)
                                                  VALUES (?, ?)
                                                  ON CONFLICT(firearm_name) DO UPDATE SET
                                                      round_count = round_count + excluded.round_count;
                                                  """;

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
            string previousFirearmName = rangeSessionEvent.PreviousFirearmName.Trim();
            string firearmName = rangeSessionEvent.FirearmName.Trim();
            if (string.Equals(previousFirearmName, firearmName, StringComparison.Ordinal))
            {
                int roundCountDelta = rangeSessionEvent.RoundsFired - rangeSessionEvent.PreviousRoundsFired;
                if (roundCountDelta != 0)
                {
                    session.QueueSqlCommand(AdjustFirearmRoundCountSql, roundCountDelta, firearmName);
                }
            }
            else
            {
                if (rangeSessionEvent.PreviousRoundsFired > 0)
                {
                    session.QueueSqlCommand(
                        AdjustFirearmRoundCountSql,
                        -rangeSessionEvent.PreviousRoundsFired,
                        previousFirearmName);
                }

                session.QueueSqlCommand(UpsertFirearmRoundCountSql, firearmName, rangeSessionEvent.RoundsFired);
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
