namespace MyLittleRangeBook.Firearms
{
    /// <summary>
    ///     Works out the round count of every firearm by replaying events in the order they were recorded. See
    ///     <see cref="FirearmRoundCountRule" />.
    /// </summary>
    sealed class FirearmRoundCountReplay
    {
        readonly Dictionary<string, int> _roundCounts = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        ///     The round counts so far, by firearm name. A firearm is missing when the projection would not have a row
        ///     for it.
        /// </summary>
        public IReadOnlyDictionary<string, int> RoundCounts => _roundCounts;

        public void Apply(object @event)
        {
            foreach (FirearmRoundCountChange change in FirearmRoundCountRule.GetChanges(@event))
            {
                if (_roundCounts.TryGetValue(change.FirearmName, out int roundCount) || change.StartsCount)
                {
                    _roundCounts[change.FirearmName] = roundCount + change.Rounds;
                }
            }
        }
    }
}
