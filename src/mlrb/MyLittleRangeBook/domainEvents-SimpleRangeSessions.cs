using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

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

    public sealed class SimpleRangeSessionEventDateOnlyJsonConverter : JsonConverter<DateOnly>
    {
        public override DateOnly Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            string? value = reader.GetString();
            if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind,
                                  out DateTime dateTime))
            {
                return DateOnly.FromDateTime(dateTime);
            }

            throw new JsonException($"Invalid range-session event date: {value}");
        }

        public override void Write(Utf8JsonWriter writer, DateOnly value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    /// <summary>
    ///     Raised by the GUI when the user creates a new range session.
    /// </summary>
    /// <param name="Id"></param>
    /// <param name="CorrelationId"></param>
    /// <param name="CausationId"></param>
    /// <param name="EventDate">The date of the event. Time is not required.</param>
    /// <param name="FirearmName">The name of the firearm used.</param>
    /// <param name="RangeName">The name of the range, if known.</param>
    /// <param name="RoundsFired">The number of rounds fired, zero or greater.</param>
    /// <param name="AmmoDescription">An optional description of the ammunition used.</param>
    /// <param name="Notes">Optional notes about the range session.</param>
    /// <param name="OccurredUtc">The UTC time when the event was recorded.</param>
    public record struct SimpleRangeSessionCreatedFromGui(
        Guid           Id,
        Guid           CorrelationId,
        Guid           CausationId,
        [property: JsonConverter(typeof(SimpleRangeSessionEventDateOnlyJsonConverter))]
        DateOnly       EventDate,
        string         FirearmName,
        string         RangeName,
        int            RoundsFired,
        string?        AmmoDescription,
        string?        Notes,
        DateTimeOffset OccurredUtc);

    /// <summary>
    ///     Raised by the GUI when an existing range session is modified.
    /// </summary>
    public record struct SimpleRangeSessionModifiedFromGui(
        Guid           Id,
        Guid           CorrelationId,
        Guid           CausationId,
        [property: JsonConverter(typeof(SimpleRangeSessionEventDateOnlyJsonConverter))]
        DateOnly       EventDate,
        string         PreviousFirearmName,
        string         PreviousRangeName,
        int            PreviousRoundsFired,
        string         FirearmName,
        string         RangeName,
        int            RoundsFired,
        string?        AmmoDescription,
        string?        Notes,
        DateTimeOffset OccurredUtc);

    /// <summary>
    ///     Raised by the GUI when a range session is deleted.
    /// </summary>
    public record struct SimpleRangeSessionDeletedFromGui(
        Guid           Id,
        Guid           CorrelationId,
        Guid           CausationId,
        DateTime       EventDate,
        string         FirearmName,
        string         RangeName,
        int            RoundsFired,
        string?        AmmoDescription,
        string?        Notes,
        DateTimeOffset Created,
        DateTimeOffset OccurredUtc);

    /// <summary>
    ///     Raised when an image is associated with a simple range session.
    /// </summary>
    public record struct SimpleRangeSessionImageAdded(
        Guid           RangeSessionId,
        Guid           ImageId,
        Guid           CorrelationId,
        Guid           CausationId,
        string         OriginalFileName,
        string         MediaType,
        long           ByteLength,
        string         ContentHash,
        DateTimeOffset OccurredUtc);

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