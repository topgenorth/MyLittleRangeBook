using System.Globalization;
using System.Text.Json.Serialization;

namespace MyLittleRangeBook.Models
{
    [JsonConverter(typeof(JsonStringEnumConverter<LengthUnit>))]
    public enum LengthUnit
    {
        Inch,
        Millimeter
    }

    [JsonConverter(typeof(JsonStringEnumConverter<WeightUnit>))]
    public enum WeightUnit
    {
        Grain,
        Gram
    }

    [JsonConverter(typeof(JsonStringEnumConverter<CaseCapacityUnit>))]
    public enum CaseCapacityUnit
    {
        GrainsOfWater,
        CubicCentimeter
    }

    [JsonConverter(typeof(JsonStringEnumConverter<VelocityUnit>))]
    public enum VelocityUnit
    {
        FeetPerSecond,
        MetersPerSecond
    }

    [JsonConverter(typeof(JsonStringEnumConverter<AltitudeUnit>))]
    public enum AltitudeUnit
    {
        Foot,
        Meter
    }

    [JsonConverter(typeof(JsonStringEnumConverter<TemperatureUnit>))]
    public enum TemperatureUnit
    {
        Fahrenheit,
        Celsius
    }

    /// <summary>
    ///     A value and its unit, exactly as they were entered. Nothing converts a stored measurement.
    /// </summary>
    public sealed record Measurement<TUnit>(decimal Value, TUnit Unit) where TUnit : struct, Enum
    {
        public override string ToString() =>
            $"{Value.ToString(CultureInfo.InvariantCulture)} {MeasurementUnits.Symbol(Unit)}";
    }

    public static class MeasurementUnits
    {
        const decimal MillimetersPerInch = 25.4m;
        const decimal GramsPerGrain      = 0.06479891m;

        /// <summary>
        ///     The symbol that is shown for a unit.
        /// </summary>
        public static string Symbol<TUnit>(TUnit unit) where TUnit : struct, Enum => Names(unit)[0];

        /// <summary>
        ///     Finds a unit by any of its accepted names, ignoring case.
        /// </summary>
        public static bool TryParse<TUnit>(string? text, out TUnit unit) where TUnit : struct, Enum
        {
            string name = text?.Trim() ?? string.Empty;
            foreach (TUnit candidate in Enum.GetValues<TUnit>())
            {
                if (Names(candidate).Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    unit = candidate;
                    return true;
                }
            }

            unit = default;
            return false;
        }

        public static decimal ToInches(this Measurement<LengthUnit> length) =>
            length.Unit == LengthUnit.Millimeter ? length.Value / MillimetersPerInch : length.Value;

        /// <summary>
        ///     Converts a length, weight, or case capacity. Only for comparing and for filling in a form, because a stored
        ///     measurement keeps its unit.
        /// </summary>
        public static Measurement<TUnit> ConvertTo<TUnit>(this Measurement<TUnit> measurement, TUnit unit)
            where TUnit : struct, Enum =>
            EqualityComparer<TUnit>.Default.Equals(measurement.Unit, unit)
                ? measurement
                : new Measurement<TUnit>(measurement.Value * MetricFactor(measurement.Unit) / MetricFactor(unit), unit);

        /// <summary>
        ///     The size of a unit in millimeters, grams, or cubic centimeters.
        /// </summary>
        static decimal MetricFactor<TUnit>(TUnit unit) where TUnit : struct, Enum => unit switch
        {
            LengthUnit.Inch                => MillimetersPerInch,
            WeightUnit.Grain               => GramsPerGrain,
            CaseCapacityUnit.GrainsOfWater => GramsPerGrain, // A gram of water fills one cubic centimeter.
            LengthUnit.Millimeter or WeightUnit.Gram or CaseCapacityUnit.CubicCentimeter => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "This unit can't be converted.")
        };

        static string[] Names<TUnit>(TUnit unit) where TUnit : struct, Enum => unit switch
        {
            LengthUnit.Inch                  => ["in"],
            LengthUnit.Millimeter            => ["mm"],
            WeightUnit.Grain                 => ["gr"],
            WeightUnit.Gram                  => ["g"],
            CaseCapacityUnit.GrainsOfWater   => ["grH2O", "gr H2O", "gr"],
            CaseCapacityUnit.CubicCentimeter => ["cm³", "cm3", "cc"],
            VelocityUnit.FeetPerSecond       => ["ft/s", "fps"],
            VelocityUnit.MetersPerSecond     => ["m/s", "mps"],
            AltitudeUnit.Foot                => ["ft"],
            AltitudeUnit.Meter               => ["m"],
            TemperatureUnit.Fahrenheit       => ["°F", "F"],
            TemperatureUnit.Celsius          => ["°C", "C"],
            _                                => [unit.ToString()]
        };
    }
}
