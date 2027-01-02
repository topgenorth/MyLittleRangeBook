using System.Text;
using MyLittleRangeBook.FIT;
using MyLittleRangeBook.FIT.Model;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    public interface ILoadDataFileReader
    {
        /// <summary>
        ///     Reads a QuickLOAD, Gordon's Reloading Tool, or ShotView file. It is recognized by its contents, whatever
        ///     its name or kind is.
        /// </summary>
        /// <param name="fileName">The name to use in an error.</param>
        /// <param name="bytes">The contents of the file.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        Task<Result<LoadDataFile>> ReadAsync(string            fileName,
                                             byte[]            bytes,
                                             CancellationToken cancellationToken = default);
    }

    public sealed class LoadDataFileReader : ILoadDataFileReader
    {
        readonly IXeroCsvShotSessionParser _shotViewParser;

        public LoadDataFileReader(IXeroCsvShotSessionParser shotViewParser) => _shotViewParser = shotViewParser;

        public async Task<Result<LoadDataFile>> ReadAsync(string            fileName,
                                                          byte[]            bytes,
                                                          CancellationToken cancellationToken = default)
        {
            // Every byte is a character in Latin-1, so this can't fail, and it is what QuickLOAD uses.
            string text = Encoding.Latin1.GetString(bytes);
            Result<LoadDataFile>? file =
                QuickLoadFormat.IsReport(text)             ? QuickLoadFormat.ReadReport(text)
                : QuickLoadFormat.IsInput(text)            ? QuickLoadFormat.ReadInput(text)
                : GordonsReloadingToolFormat.IsMatch(text) ? GordonsReloadingToolFormat.Read(bytes)
                : IsShotView(text)                         ? await ReadShotViewAsync(bytes, cancellationToken).ConfigureAwait(false)
                                                             : null;
            return file switch
            {
                null              => Result.Fail<LoadDataFile>($"'{fileName}' is not a QuickLOAD, Gordon's Reloading Tool, " +
                                                               "or ShotView file."),
                { IsFailed: true } => Result.Fail<LoadDataFile>(new Error($"'{fileName}' can't be read. It may be damaged.")
                                                                  .CausedBy(file.Errors)),
                _                 => file
            };
        }

        static bool IsShotView(string text)
        {
            using StringReader reader = new(text);
            return reader.ReadLine() is not null && reader.ReadLine() is { } secondLine &&
                   XeroCsvShotSessionParser.IsShotViewHeader(secondLine);
        }

        async Task<Result<LoadDataFile>> ReadShotViewAsync(byte[] bytes, CancellationToken cancellationToken)
        {
            using StreamReader  reader = new(new MemoryStream(bytes), Encoding.UTF8);
            Result<ShotSession> parsed =
                await _shotViewParser.ParseCsvAsync(reader, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (parsed.IsFailed)
            {
                return parsed.ToResult();
            }

            ShotSession  session = parsed.Value;
            List<string> unread  = [];
            int?         shots   = session.AllShotsIncluded && session.ShotCount > 0 ? session.ShotCount : null;
            MeasuredShots measured = new()
            {
                Average = Require("Average velocity", Measure<VelocityUnit>(session.AverageSpeed, session.VelocityUnits)),
                // One shot has no spread, but ShotView reports it as 0.
                StandardDeviation = shots == 1 ? null : Require("Standard deviation", session.StandardDeviation),
                ExtremeSpread     = shots == 1 ? null : Require("Extreme spread", session.ExtremeSpread),
                ShotCount         = Require("Shots", shots),
                Date              = Require("Date", session.LocalDate),
                Note = string.Join(" - ", new[] { session.Title, session.Notes.Trim() }
                                      .Where(text => !string.IsNullOrEmpty(text))) is { Length: > 0 } note
                    ? note
                    : null
            };
            return new LoadDataFile(RecipeAttachmentKind.ShotView, "Garmin ShotView")
            {
                ProjectileWeight = Require("Projectile weight",
                                           Measure<WeightUnit>(session.ProjectileWeight, session.ProjectileUnits)),
                Measured = measured,
                Unread   = unread
            };

            T? Require<T>(string label, T? value)
            {
                if (value is null)
                {
                    unread.Add(label);
                }

                return value;
            }
        }

        static Measurement<TUnit>? Measure<TUnit>(decimal? value, string unitName) where TUnit : struct, Enum =>
            value > 0 && MeasurementUnits.TryParse(unitName, out TUnit unit)
                ? new Measurement<TUnit>(WithoutTrailingZeros(value.Value), unit)
                : null;

        internal static decimal WithoutTrailingZeros(decimal value) => value / 1.0000000000000000000000000000m;
    }
}
