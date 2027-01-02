using System.Text.Json.Serialization;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     A muzzle velocity that reloading software calculated.
    /// </summary>
    /// <param name="Source">What calculated it, such as the name of the software.</param>
    public sealed record PredictedVelocity(
        Measurement<VelocityUnit> Velocity,
        string                    Source,
        Measurement<LengthUnit>   BarrelLength)
    {
        /// <summary>
        ///     The attachment that the velocity was read from, or null if it was typed. It may have been removed since.
        /// </summary>
        public int? AttachmentNumber { get; init; }

        public string? Note { get; init; }

        internal PredictedVelocity Normalize() => this with
        {
            Source = Source?.Trim() ?? string.Empty,
            Note   = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim()
        };
    }

    /// <summary>
    ///     A muzzle velocity that was measured when the load was shot in a firearm.
    /// </summary>
    public sealed record ActualVelocity(Measurement<VelocityUnit> Average, Guid FirearmId)
    {
        /// <summary>
        ///     When the shots were fired. Leave it out to use the date of the range session, or today if there is no
        ///     range session. A recorded velocity always has a date.
        /// </summary>
        public DateOnly? ShotDate { get; init; }

        public int? ShotCount { get; init; }

        /// <summary>
        ///     In the same unit as <see cref="Average" />.
        /// </summary>
        public decimal? StandardDeviation { get; init; }

        /// <summary>
        ///     The difference between the fastest and slowest shots, in the same unit as <see cref="Average" />.
        /// </summary>
        public decimal? ExtremeSpread { get; init; }

        public Measurement<LengthUnit>? BarrelLength { get; init; }

        /// <summary>
        ///     The height above sea level, which can be negative.
        /// </summary>
        public Measurement<AltitudeUnit>? Altitude { get; init; }

        public Measurement<TemperatureUnit>? Temperature { get; init; }

        /// <summary>
        ///     The relative humidity as a percentage.
        /// </summary>
        public decimal? Humidity { get; init; }

        public Guid? RangeSessionId { get; init; }

        /// <summary>
        ///     The attachment that the velocity was read from, or null if it was typed. It may have been removed since.
        /// </summary>
        public int? AttachmentNumber { get; init; }

        public string? Note { get; init; }

        internal ActualVelocity Normalize() =>
            this with { Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim() };
    }

    /// <summary>
    ///     A velocity that was recorded for one revision of a recipe. Either <see cref="Predicted" /> or
    ///     <see cref="Actual" /> is set.
    /// </summary>
    /// <param name="Number">Identifies the velocity within its recipe. It is never used again.</param>
    public sealed record RecipeVelocity(
        int                Number,
        int                RevisionNumber,
        DateTimeOffset     RecordedUtc,
        PredictedVelocity? Predicted,
        ActualVelocity?    Actual)
    {
        [JsonIgnore]
        public int? AttachmentNumber => Predicted?.AttachmentNumber ?? Actual?.AttachmentNumber;
    }
}
