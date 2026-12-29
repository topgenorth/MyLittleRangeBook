namespace MyLittleRangeBook.Firearms
{
    /// <summary>
    ///     A change to the round count of one firearm.
    /// </summary>
    /// <param name="FirearmName">The trimmed name of the firearm. Compare it ignoring case.</param>
    /// <param name="Rounds">The rounds to add; negative to take rounds away.</param>
    /// <param name="StartsCount">
    ///     Whether a firearm without a round count gets one. If not, the change does nothing for such a firearm.
    /// </param>
    readonly record struct FirearmRoundCountChange(string FirearmName, int Rounds, bool StartsCount);

    /// <summary>
    ///     The rule for how events change the round counts of firearms.
    /// </summary>
    /// <remarks>
    ///     <see cref="FirearmRoundCountProjection" /> applies the changes to the stored counts as events are saved, and
    ///     <see cref="FirearmRoundCountReplay" /> applies them in memory to recalculate the counts.
    /// </remarks>
    static class FirearmRoundCountRule
    {
        /// <summary>
        ///     The changes an event makes, in the order to apply them. Empty when it doesn't affect a round count.
        /// </summary>
        public static IEnumerable<FirearmRoundCountChange> GetChanges(object @event)
        {
            FirearmRoundCountChange[] changes = @event switch
            {
                SimpleRangeSessionCreatedFromCli e => [Add(e.FirearmName, e.RoundsFired)],
                SimpleRangeSessionCreatedFromGui e => [Add(e.FirearmName, e.RoundsFired)],
                FirearmRoundCountAltered e         => [Add(e.FirearmName, e.RoundsDelta)],
                SimpleRangeSessionModifiedFromGui e when IsSameFirearm(e.PreviousFirearmName, e.FirearmName) =>
                    [Adjust(e.FirearmName, e.RoundsFired - e.PreviousRoundsFired)],
                SimpleRangeSessionModifiedFromGui e =>
                    [Adjust(e.PreviousFirearmName, -e.PreviousRoundsFired), Add(e.FirearmName, e.RoundsFired)],
                SimpleRangeSessionDeletedFromGui e => [Adjust(e.FirearmName, -e.RoundsFired)],
                _                                  => [],
            };

            return changes.Where(change => change.FirearmName.Length > 0);
        }

        static FirearmRoundCountChange Add(string? firearmName, int rounds) =>
            new(firearmName?.Trim() ?? string.Empty, rounds, StartsCount: true);

        static FirearmRoundCountChange Adjust(string? firearmName, int rounds) =>
            new(firearmName?.Trim() ?? string.Empty, rounds, StartsCount: false);

        static bool IsSameFirearm(string? left, string? right) =>
            string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
