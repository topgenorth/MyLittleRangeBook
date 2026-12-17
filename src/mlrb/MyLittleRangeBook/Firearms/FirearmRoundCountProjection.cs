using Fisher;
using Fisher.Projections;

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
    ///     Maintains <c>firearm_round_counts</c> (created by the DBUp scripts), matching firearm names ignoring case and
    ///     surrounding whitespace. See <see cref="FirearmRoundCountSql" />.
    /// </summary>
    public sealed partial class FirearmRoundCountProjection : EventProjection
    {
        public void Project(SimpleRangeSessionCreatedFromCli rangeSessionEvent, IDocumentSession session) =>
            FirearmRoundCountSql.Add(session, rangeSessionEvent.FirearmName, rangeSessionEvent.RoundsFired);

        public void Project(SimpleRangeSessionCreatedFromGui rangeSessionEvent, IDocumentSession session) =>
            FirearmRoundCountSql.Add(session, rangeSessionEvent.FirearmName, rangeSessionEvent.RoundsFired);

        public void Project(FirearmRoundCountAltered firearmEvent, IDocumentSession session) =>
            FirearmRoundCountSql.Add(session, firearmEvent.FirearmName, firearmEvent.RoundsDelta);

        public void Project(FirearmDeactivated firearmEvent, IDocumentSession session) =>
            FirearmRoundCountSql.Delete(session, firearmEvent.FirearmName);
    }
}
