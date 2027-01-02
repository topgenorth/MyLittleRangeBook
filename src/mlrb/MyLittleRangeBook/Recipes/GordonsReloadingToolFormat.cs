using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     Reads the load files of Gordon's Reloading Tool (.grtload). They have only what the user entered, because the
    ///     software calculates the results again when it opens the file.
    /// </summary>
    /// <remarks>
    ///     The title isn't read, because it can still describe the load that the file was copied from. Chronograph shots
    ///     aren't read either, because the software adds its own examples of them.
    /// </remarks>
    static class GordonsReloadingToolFormat
    {
        public static bool IsMatch(string text) => text.Contains("<GordonsReloadingTool", StringComparison.Ordinal);

        public static Result<LoadDataFile> Read(byte[] bytes)
        {
            XElement? load;
            try
            {
                using MemoryStream stream = new(bytes);
                load = XDocument.Load(stream).Root?.Element("InnerBallistikInput");
            }
            catch (XmlException exception)
            {
                return Result.Fail<LoadDataFile>(exception.ToError());
            }

            if (load is null)
            {
                return Result.Fail<LoadDataFile>("The file has no load.");
            }

            List<string> unread = [];
            return new LoadDataFile(RecipeAttachmentKind.GordonsReloadingTool, "Gordon's Reloading Tool")
            {
                Cartridge        = Require("Cartridge", ReadText("caliber", "CaliberName")),
                Projectile       = Require("Projectile", ReadProduct("projectile")),
                ProjectileMake   = ReadMake("projectile"),
                ProjectileWeight = Read("Projectile weight", "projectile", "mp", WeightUnit.Grain, 2),
                ProjectileLength = Read("Projectile length", "projectile", "glen", LengthUnit.Inch, 3),
                Powder           = Require("Powder", ReadProduct("propellant")),
                PowderMake       = ReadMake("propellant"),
                ChargeWeight     = Read("Charge weight", "propellant", "mc", WeightUnit.Grain, 2),
                Coal             = Read("COAL", "caliber", "oal", LengthUnit.Inch, 3),
                CaseCapacity     = Read("Case capacity", "caliber", "casevol", CaseCapacityUnit.GrainsOfWater, 2),
                CaseLength       = Read("Case length", "caliber", "caselen", LengthUnit.Inch, 3),
                BarrelLength     = Read("Barrel length", "gun", "xe", LengthUnit.Inch, 3),
                Unread           = unread
            };

            XElement? Find(string section, string name) =>
                load.Element(section)?.Elements("input").FirstOrDefault(input => (string?)input.Attribute("name") == name);

            string? ReadText(string section, string name) =>
                Decode((string?)Find(section, name)?.Attribute("value") ?? string.Empty).Trim() is { Length: > 0 } text
                    ? text
                    : null;

            // The make and the name.
            string? ReadProduct(string section) =>
                ReadText(section, "pname") is { } name ? $"{ReadMake(section)} {name}".Trim() : null;

            string? ReadMake(string section) => ReadText(section, "mname");

            Measurement<TUnit>? Read<TUnit>(string label, string section, string name, TUnit unit, int digits)
                where TUnit : struct, Enum
            {
                string? unitName = (string?)Find(section, name)?.Attribute("unit");
                return Require(label,
                               ReadText(section, name) is { } text && QuickLoadFormat.ParseNumber(text) is { } number &&
                               MeasurementUnits.TryParse(unitName, out TUnit fileUnit)
                                   ? new Measurement<TUnit>(
                                       QuickLoadFormat.Round(
                                           new Measurement<TUnit>(number, fileUnit).ConvertTo(unit).Value, digits), unit)
                                   : null);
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
        ///     Decodes the percent-encoding of text in the file. The bytes are UTF-8, or Latin-1 in older files.
        /// </summary>
        static string Decode(string text)
        {
            List<byte> bytes = [];
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '%' && i + 2 < text.Length &&
                    byte.TryParse(text.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
                                  out byte value))
                {
                    bytes.Add(value);
                    i += 2;
                }
                else
                {
                    bytes.AddRange(Encoding.UTF8.GetBytes(text[i].ToString()));
                }
            }

            try
            {
                return new UTF8Encoding(false, true).GetString(bytes.ToArray());
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Latin1.GetString(bytes.ToArray());
            }
        }
    }
}
