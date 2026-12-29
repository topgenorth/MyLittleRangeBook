using Fisher;
using Fisher.Projections;
using JasperFx.Events;

namespace MyLittleRangeBook.Firearms
{
    /// <summary>
    ///     Represents the count of rounds for a specific firearm.
    /// </summary>
    public class FirearmRoundCount
    {
        public string Name       { get; set; } = string.Empty;
        public int    RoundCount { get; set; }
    }

    /// <summary>
    ///     Maintains <c>firearm_round_counts</c> (created by the DBUp scripts) by applying
    ///     <see cref="FirearmRoundCountRule" /> to every event, in the order the events are saved.
    /// </summary>
    /// <remarks>
    ///     Firearm names are matched ignoring case and surrounding whitespace, the same rule as
    ///     <see cref="Firearm.NormalizeName" />; the row keeps the spelling it was first created with. DBUp script 00005
    ///     gives <c>firearm_name</c> a <c>NOCASE</c> collation and merges spellings. The SQL here also says
    ///     <c>COLLATE NOCASE</c> so it behaves the same on a database that hasn't been migrated yet; there, if several
    ///     spellings of one firearm exist, only the oldest row is adjusted, so rounds are never counted twice.
    ///     <c>NOCASE</c> folds ASCII letters only.
    /// </remarks>
    public sealed class FirearmRoundCountProjection : EventProjection
    {
        const string InsertIfMissingSql = """
                                          INSERT INTO firearm_round_counts (firearm_name, round_count)
                                          SELECT ?, 0
                                          WHERE NOT EXISTS (SELECT 1 FROM firearm_round_counts
                                                            WHERE firearm_name = ? COLLATE NOCASE);
                                          """;

        const string AddRoundsSql = """
                                    UPDATE firearm_round_counts
                                    SET round_count = round_count + ?
                                    WHERE rowid = (SELECT rowid FROM firearm_round_counts
                                                   WHERE firearm_name = ? COLLATE NOCASE
                                                   ORDER BY rowid
                                                   LIMIT 1);
                                    """;

        public override ValueTask ApplyAsync(IDocumentSession operations, IEvent e, CancellationToken cancellation)
        {
            foreach (FirearmRoundCountChange change in FirearmRoundCountRule.GetChanges(e.Data))
            {
                if (change.StartsCount)
                {
                    operations.QueueSqlCommand(InsertIfMissingSql, change.FirearmName, change.FirearmName);
                }

                operations.QueueSqlCommand(AddRoundsSql, change.Rounds, change.FirearmName);
            }

            return ValueTask.CompletedTask;
        }
    }
}
