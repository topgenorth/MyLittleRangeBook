namespace MyLittleRangeBook.Firearms
{
    /// <summary>
    ///     A stored round count that recalculating from the recorded events has changed.
    /// </summary>
    /// <param name="FirearmName">The firearm's name.</param>
    /// <param name="PreviousRoundCount">The stored round count before the recalculation; zero if there wasn't one.</param>
    /// <param name="RoundCount">The round count according to the events.</param>
    public sealed record FirearmRoundCountCorrection(string FirearmName, int PreviousRoundCount, int RoundCount);
}
