namespace MyLittleRangeBook.Firearms
{
    /// <summary>
    ///     Works out the round count of every firearm by replaying events in the order they were recorded.
    /// </summary>
    /// <remarks>
    ///     This must give the same answer as the inline projections that maintain <c>firearm_round_counts</c>:
    ///     <see cref="FirearmRoundCountProjection" />, <see cref="RangeSessions.RangeSessionModificationProjection" /> and
    ///     <see cref="RangeSessions.RangeSessionDeletionProjection" />. Change them together.
    /// </remarks>
    sealed class FirearmRoundCountReplay
    {
        // The same comparison as FirearmRoundCountSql.SameFirearm.
        readonly Dictionary<string, int> _roundCounts = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        ///     The round counts so far, by firearm name. A firearm is missing when the projections would not have a row
        ///     for it.
        /// </summary>
        public IReadOnlyDictionary<string, int> RoundCounts => _roundCounts;

        public void Apply(object @event)
        {
            switch (@event)
            {
                case SimpleRangeSessionCreatedFromCli e:
                    Add(e.FirearmName, e.RoundsFired);
                    break;
                case SimpleRangeSessionCreatedFromGui e:
                    Add(e.FirearmName, e.RoundsFired);
                    break;
                case FirearmRoundCountAltered e:
                    Add(e.FirearmName, e.RoundsDelta);
                    break;
                case SimpleRangeSessionModifiedFromGui e
                    when FirearmRoundCountSql.SameFirearm(e.PreviousFirearmName, e.FirearmName):
                    Adjust(e.FirearmName, e.RoundsFired - e.PreviousRoundsFired);
                    break;
                case SimpleRangeSessionModifiedFromGui e:
                    Adjust(e.PreviousFirearmName, -e.PreviousRoundsFired);
                    Add(e.FirearmName, e.RoundsFired);
                    break;
                case SimpleRangeSessionDeletedFromGui e:
                    Adjust(e.FirearmName, -e.RoundsFired);
                    break;
                case FirearmDeactivated e when !string.IsNullOrWhiteSpace(e.FirearmName):
                    _roundCounts.Remove(e.FirearmName.Trim());
                    break;
            }
        }

        void Add(string? name, int rounds)
        {
            if (!string.IsNullOrWhiteSpace(name))
            {
                string key = name.Trim();
                _roundCounts[key] = _roundCounts.GetValueOrDefault(key) + rounds;
            }
        }

        // Like the projections, an adjustment does nothing when the firearm has no count.
        void Adjust(string? name, int delta)
        {
            if (!string.IsNullOrWhiteSpace(name) && _roundCounts.TryGetValue(name.Trim(), out int roundCount))
            {
                _roundCounts[name.Trim()] = roundCount + delta;
            }
        }
    }
}
