namespace MyLittleRangeBook.Firearms
{
    /// <summary>
    ///     The outcome of asking for a firearm to be activated or deactivated.
    /// </summary>
    /// <param name="FirearmName">The name of the firearm, as it is recorded.</param>
    /// <param name="Changed">False if the firearm already had the status, in which case nothing was recorded.</param>
    /// <param name="ModifiedUtc">When the firearm was last modified.</param>
    public sealed record FirearmStatusChange(string FirearmName, bool Changed, DateTimeOffset ModifiedUtc);
}
