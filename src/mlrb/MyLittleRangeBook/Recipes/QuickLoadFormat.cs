using System.Globalization;
using System.Text.RegularExpressions;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     Reads the files of QuickLOAD. Its report (.lod) is a page of text with the results, and its input file (.dat)
    ///     has only what the user entered. Neither is documented, so this is based on samples from version 3.9.
    /// </summary>
    static class QuickLoadFormat
    {
        const string Source = "QuickLOAD";

        public static bool IsReport(string text) =>
            text.Contains("QuickLOAD", StringComparison.Ordinal) && text.Contains("**** Input data", StringComparison.Ordinal);

        public static bool IsInput(string text) =>
            text.Contains("[chargedata]", StringComparison.OrdinalIgnoreCase) &&
            text.Contains("[metrics]", StringComparison.OrdinalIgnoreCase);

        public static LoadDataFile ReadReport(string text)
        {
            List<string> unread = [];
            return new LoadDataFile(RecipeAttachmentKind.QuickLoad, Source)
            {
                Cartridge         = ReadText("Cartridge", "Cartridge"),
                Projectile        = ReadText("Projectile", "Projectile type"),
                ProjectileWeight  = Read<WeightUnit>("Projectile weight", "Projectile weight"),
                ProjectileLength  = Read<LengthUnit>("Projectile length", "Length of projectile"),
                Powder            = ReadText("Powder", "Propellant type"),
                ChargeWeight      = Read<WeightUnit>("Charge weight", "Charge weight"),
                Coal              = Read<LengthUnit>("COAL", "Length of cartridge"),
                CaseCapacity      = Read<CaseCapacityUnit>("Case capacity", "Case capacity"),
                CaseLength        = Read<LengthUnit>("Case length", "Length of case"),
                BarrelLength      = Read<LengthUnit>("Barrel length", "Length of barrel"),
                PredictedVelocity = ReadVelocity(),
                Unread            = unread
            };

            // Such as "Propellant type........... = IMR 8208 XBR".
            string? ReadText(string label, string name)
            {
                Match match = Regex.Match(text, $@"^[ \t]*{name}[ .]*=[ \t]*(\S.*?)\s*$", RegexOptions.Multiline);
                return Require(label, match.Success ? match.Groups[1].Value : null);
            }

            // Such as "Length of barrel       (in)= 20.000". Two of these can be on one line.
            Measurement<TUnit>? Read<TUnit>(string label, string name) where TUnit : struct, Enum
            {
                Match match = Regex.Match(text, $@"(?<![^\s]){name}[ .]*\(([^)\r\n]*)\)[ .]*=[ \t]*(\S+)");
                return Require(label, match.Success ? Measure<TUnit>(match.Groups[2].Value, match.Groups[1].Value) : null);
            }

            // Such as "Muzzle velocity  ......Ve = 2819 fps".
            Measurement<VelocityUnit>? ReadVelocity()
            {
                Match match = Regex.Match(text, @"Muzzle velocity[ .]*Ve[ .]*=[ \t]*(\S+)[ \t]+(\S+)");
                return Require("Predicted velocity",
                               match.Success ? Measure<VelocityUnit>(match.Groups[1].Value, match.Groups[2].Value) : null);
            }

            T? Require<T>(string label, T? value) where T : class
            {
                if (value is null)
                {
                    unread.Add(label);
                }

                return value;
            }
        }

        /// <summary>
        ///     The file doesn't name its units. They are the same as in the samples: inches, grains, and grains of water.
        /// </summary>
        public static LoadDataFile ReadInput(string text)
        {
            List<string> unread = [];
            return new LoadDataFile(RecipeAttachmentKind.QuickLoad, Source)
            {
                Cartridge        = ReadText("pattyp"),
                Projectile       = ReadText("bultyp"),
                ProjectileWeight = Read("Projectile weight", "bulgew", WeightUnit.Grain, 2),
                ProjectileLength = Read("Projectile length", "bullen", LengthUnit.Inch, 3),
                Powder           = ReadText("pulver"),
                ChargeWeight     = Read("Charge weight", "powwht", WeightUnit.Grain, 2),
                Primer           = ReadText("primer"),
                Coal             = Read("COAL", "patlan", LengthUnit.Inch, 3),
                CaseMake         = ReadText("CaseMfg"),
                CaseCapacity     = Read("Case capacity", "volful", CaseCapacityUnit.GrainsOfWater, 2),
                CaseLength       = Read("Case length", "hullen", LengthUnit.Inch, 3),
                BarrelLength     = Read("Barrel length", "laflen", LengthUnit.Inch, 3),
                Unread           = unread
            };

            // A value that the user didn't enter is blank.
            string? ReadText(string key)
            {
                Match match = Regex.Match(text, $@"^{key}=[ \t]*(\S.*?)\s*$", RegexOptions.Multiline);
                return match.Success ? match.Groups[1].Value : null;
            }

            Measurement<TUnit>? Read<TUnit>(string label, string key, TUnit unit, int digits) where TUnit : struct, Enum
            {
                if (ReadText(key) is { } value && ParseNumber(value) is { } number)
                {
                    return new Measurement<TUnit>(Round(number, digits), unit);
                }

                unread.Add(label);
                return null;
            }
        }

        static Measurement<TUnit>? Measure<TUnit>(string number, string unitName) where TUnit : struct, Enum
        {
            // QuickLOAD writes "Grains Water" for grH2O.
            string name = unitName.Equals("Grains Water", StringComparison.OrdinalIgnoreCase) ? "grH2O" : unitName;
            return ParseNumber(number) is { } value && MeasurementUnits.TryParse(name, out TUnit unit)
                ? new Measurement<TUnit>(LoadDataFileReader.WithoutTrailingZeros(value), unit)
                : null;
        }

        /// <returns>The number, or null if it isn't one that is greater than zero.</returns>
        internal static decimal? ParseNumber(string text) =>
            decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number) && number > 0
                ? number
                : null;

        internal static decimal Round(decimal value, int digits) =>
            LoadDataFileReader.WithoutTrailingZeros(Math.Round(value, digits, MidpointRounding.AwayFromZero));
    }
}
