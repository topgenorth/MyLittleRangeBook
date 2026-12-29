namespace MyLittleRangeBook.Firearms
{
    /// <summary>
    ///     The stored round count of a firearm.
    /// </summary>
    /// <param name="Name">The firearm's name.</param>
    /// <param name="RoundCount">The rounds fired through it.</param>
    public sealed record FirearmRoundCount(string Name, int RoundCount);
}
