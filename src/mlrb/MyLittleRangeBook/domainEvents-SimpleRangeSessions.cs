namespace MyLittleRangeBook
{
    /// <summary>
    ///     This event is raised when a "simple range session" is created from the command line.
    /// </summary>
    /// <param name="EventDate">
    ///     The date of the event.  Format should be yyyy-MM-dd.  Time is not required.  Will default to
    ///     today.
    /// </param>
    /// <param name="FirearmName">The unique name of the firearm used.</param>
    /// <param name="RangeName">The unique name of the range.</param>
    /// <param name="RoundsFired"></param>
    /// <param name="AmmoDescription">A text description of the ammo that was used.</param>
    /// <param name="Notes">A free-format entry of any notes from this range session.</param>
    public record struct SimpleRangeSessionCreatedFromCli(
        Guid           Id,
        Guid           CorrelationId,
        Guid           CausationId,
        DateOnly       EventDate,
        string         FirearmName,
        string         RangeName,
        int            RoundsFired,
        string?        AmmoDescription,
        string?        Notes,
        DateTimeOffset OccurredUtc);

    /// <summary>
    ///     Raised by the GUI when the user creates a new range session.
    /// </summary>
    /// <param name="EventDate">
    ///     The date of the event.  Format should be yyyy-MM-dd.  Time is not required.  Will default to
    ///     today.
    /// </param>
    /// <param name="FirearmName"></param>
    /// <param name="Id"></param>
    /// <param name="CorrelationId"></param>
    /// <param name="CausationId"></param>
    /// <param name="RangeName"></param>
    /// <param name="RoundsFired"></param>
    /// <param name="AmmoDescription"></param>
    /// <param name="Notes"></param>
    /// <param name="OccurredUtc"></param>
    public record struct SimpleRangeSessionCreatedFromGui(
        DateTime       EventDate,
        Guid           Id,
        Guid           CorrelationId,
        Guid           CausationId,
        DateTimeOffset OccurredUtc,
        string         FirearmName,
        string         RangeName,
        int            RoundsFired,
        string         AmmoDescription,
        string         Notes,
        DateTimeOffset Created,
        DateTimeOffset Modified
    );

    /// <summary>
    ///     This event is raised when we try to create the "simple range session" from the contents of a ShotView CSV file.
    /// </summary>
    /// <param name="FileContents">The contents of the ShotView CSV file.</param>
    /// <param name="FirearmName">The unique name of the firearm used.</param>
    /// <param name="OccurredUtc">The UTC timestamp when the event occurred.</param>
    public record struct ShotViewCsvFileSubmitted(
        Guid           Id,
        Guid           CorrelationId,
        Guid           CausationId,
        string         FirearmName,
        string         FileContents,
        DateTimeOffset OccurredUtc);

    public record struct ShotViewCsvFileParsedByOllama(
        Guid           Id,
        Guid           CorrelationId,
        Guid           CausationId,
        string         ResponseBody,
        DateTimeOffset OccuredUtc
    );
}