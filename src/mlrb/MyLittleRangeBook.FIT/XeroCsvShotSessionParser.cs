using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using FluentResults;
using MyLittleRangeBook.FIT.Model;

namespace MyLittleRangeBook.FIT
{
    public class XeroCsvShotSessionParser : IXeroCsvShotSessionParser
    {
        readonly ILogger _logger;

        public XeroCsvShotSessionParser(ILogger logger) => _logger = logger.ForContext<XeroCsvShotSessionParser>();

        public async Task<bool> IsShotViewCsvAsync(string filePath, CancellationToken cancellationToken)
        {
            try
            {
                if (!File.Exists(filePath))
                {
                    return false;
                }

                if (Path.GetExtension(filePath).ToLowerInvariant() != ".csv")
                {
                    return false;
                }

                using StreamReader reader = new(filePath);
                string?            firstLine = await reader.ReadLineAsync(cancellationToken);
                if (firstLine == null)
                {
                    return false;
                }

                string? secondLine = await reader.ReadLineAsync(cancellationToken);
                if (secondLine == null)
                {
                    return false;
                }

                return IsShotViewHeader(secondLine);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        ///     Recognizes a ShotView file by its second line, which has the column names.
        /// </summary>
        public static bool IsShotViewHeader(string secondLine) =>
            secondLine.Contains("Speed (",      StringComparison.OrdinalIgnoreCase) &&
            secondLine.Contains("Power Factor", StringComparison.OrdinalIgnoreCase);

        public async Task<Result<ShotSession>> ParseCsvFileAsync(string filePath, CancellationToken cancellationToken)
        {
            try
            {
                if (!File.Exists(filePath))
                {
                    return Result.Fail($"File not found: {filePath}");
                }

                using TextReader    reader = OpenFile(filePath);
                Result<ShotSession> parsed = await ParseCsvAsync(reader, cancellationToken);
                if (parsed.IsFailed)
                {
                    return parsed;
                }

                ShotSession session = parsed.Value;
                session.FileName = Path.GetFileName(filePath);

                // Attempt to parse date from filename if possible: Rifle_Bullet_2026-07-05_13-30-54.csv
                string   fileName   = Path.GetFileNameWithoutExtension(filePath);
                string[] parts      = fileName.Split('_');
                bool     dateParsed = false;
                if (parts.Length >= 2)
                {
                    string datePart = parts[^2];
                    string timePart = parts[^1].Replace("-", ":");
                    if (DateTimeOffset.TryParseExact($"{datePart} {timePart}", "yyyy-MM-dd HH:mm:ss",
                                                     CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal,
                                                     out DateTimeOffset dt))
                    {
                        session.DateTimeUtc = dt;
                        session.TimeCreated = dt;
                        dateParsed          = true;
                    }
                }

                if (!dateParsed)
                {
                    // Fallback to file creation time
                    DateTime creationTime = File.GetCreationTimeUtc(filePath);
                    session.DateTimeUtc = creationTime;
                    session.TimeCreated = creationTime;
                }

                session.Id = Guid.CreateVersion7(session.TimeCreated).ToString();

                return Result.Ok(session);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to parse Xero CSV file {filePath}", filePath);
                return Result.Fail(new Error("Failed to parse Xero CSV file").CausedBy(ex));
            }
        }

        public async Task<Result<ShotSession>> ParseCsvAsync(TextReader reader, CancellationToken cancellationToken)
        {
            try
            {
                // Read the first line which contains Projectile info
                // Example: Rifle Bullet 36.0 gr
                string? firstLine = await reader.ReadLineAsync(cancellationToken);
                if (string.IsNullOrWhiteSpace(firstLine))
                {
                    return Result.Fail("CSV file is empty.");
                }

                ShotSession session = new(Guid.NewGuid().ToString());
                session.Title = firstLine.Trim();

                ParseFirstLine(firstLine, session);

                CsvConfiguration config = new(CultureInfo.InvariantCulture)
                                          {
                                              HasHeaderRecord       = true,
                                              PrepareHeaderForMatch = args => args.Header.ToLower(),
                                              MissingFieldFound     = null,
                                              HeaderValidated       = null,
                                          };

                using CsvReader csv = new(reader, config);
                cancellationToken.ThrowIfCancellationRequested();
                await csv.ReadAsync();
                cancellationToken.ThrowIfCancellationRequested();
                csv.ReadHeader();

                string speedHeader =
                    (csv.HeaderRecord ?? [])
                   .FirstOrDefault(h => h.Contains("Speed", StringComparison.OrdinalIgnoreCase)) ?? "Speed (FPS)";
                string velocityUnits = FindUnit(speedHeader).ToUpperInvariant() switch
                                       {
                                           "FPS"          => "fps",
                                           "MPS" or "M/S" => "m/s",
                                           string unit    => unit,
                                       };
                session.VelocityUnits = velocityUnits;

                bool readingShots     = true;
                bool allSpeedsAreRead = true;

                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    bool hasRecord = await csv.ReadAsync();
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!hasRecord)
                    {
                        break;
                    }

                    if (readingShots)
                    {
                        string? firstField = csv.GetField(0);
                        if (string.IsNullOrWhiteSpace(firstField) || firstField == "-")
                        {
                            readingShots = false;
                            continue;
                        }

                        if (int.TryParse(firstField, out int shotNumber))
                        {
                            decimal? speed = ParseDecimal(csv.GetField(speedHeader));
                            allSpeedsAreRead &= speed is not null;
                            Shot shot = new()
                                        {
                                            ShotNumber = shotNumber,
                                            Speed = new ShotSpeed((double)(speed ?? 0), velocityUnits),
                                            IgnoreShot = speed is null,
                                            Notes = csv.GetField("Shot Notes"),
                                        };

                            string? cleanBore = csv.GetField("Clean Bore");
                            shot.CleanBore = !string.IsNullOrWhiteSpace(cleanBore) &&
                                             (cleanBore.Equals("yes",  StringComparison.OrdinalIgnoreCase) ||
                                              cleanBore.Equals("true", StringComparison.OrdinalIgnoreCase));

                            string? coldBore = csv.GetField("Cold Bore");
                            shot.ColdBore = !string.IsNullOrWhiteSpace(coldBore) &&
                                            (coldBore.Equals("yes",  StringComparison.OrdinalIgnoreCase) ||
                                             coldBore.Equals("true", StringComparison.OrdinalIgnoreCase));

                            session.AddShot(shot);
                        }
                    }
                    else
                    {
                        // Summary rows
                        string? label = csv.GetField(0);
                        string? value = csv.GetField(1);

                        if (string.IsNullOrWhiteSpace(label))
                        {
                            continue;
                        }

                        if (label.Contains("AVERAGE SPEED", StringComparison.OrdinalIgnoreCase))
                        {
                            session.AverageSpeed = ParseDecimal(value);
                        }
                        else if (label.Contains("STD DEV", StringComparison.OrdinalIgnoreCase))
                        {
                            session.StandardDeviation = ParseDecimal(value);
                        }
                        else if (label.Contains("SPREAD", StringComparison.OrdinalIgnoreCase))
                        {
                            session.ExtremeSpread = ParseDecimal(value);
                        }
                        else if (label.Contains("Projectile Weight", StringComparison.OrdinalIgnoreCase))
                        {
                            session.ProjectileWeight = ParseDecimal(value);
                            session.ProjectileUnits = FindUnit(label).ToUpperInvariant() switch
                                                      {
                                                          "GRAINS"    => "gr",
                                                          "GRAMS"     => "g",
                                                          string unit => unit,
                                                      };
                        }
                        else if (label.Contains("Session Note", StringComparison.OrdinalIgnoreCase))
                        {
                            session.Notes = value ?? string.Empty;
                        }
                        else if (label.Equals("Date", StringComparison.OrdinalIgnoreCase))
                        {
                            session.LocalDate = ParseDate(value);
                        }
                        else if (label.StartsWith("All shots included", StringComparison.OrdinalIgnoreCase))
                        {
                            session.AllShotsIncluded = allSpeedsAreRead;
                        }
                    }
                }

                return Result.Ok(session);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to parse the contents of a Xero CSV file");
                return Result.Fail(new Error("Failed to parse Xero CSV file").CausedBy(ex));
            }
        }

        /// <summary>
        ///     Opens the file to parse. Tests override this to control how the content is read.
        /// </summary>
        protected virtual TextReader OpenFile(string filePath) => new StreamReader(filePath);

        void ParseFirstLine(string line, ShotSession session)
        {
            // Example: Rifle Bullet 36.0 gr
            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                return;
            }

            int weightIndex = -1;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                // Other numbers, such as the number of rounds, aren't the weight.
                if (parts[i + 1].StartsWith("gr", StringComparison.OrdinalIgnoreCase) &&
                    double.TryParse(parts[i], NumberStyles.Any, CultureInfo.InvariantCulture, out _))
                {
                    weightIndex = i;
                    break;
                }
            }

            if (weightIndex > 0)
            {
                session.ProjectileType = string.Join(" ", parts.Take(weightIndex));
                session.ProjectileWeight = ParseDecimal(parts[weightIndex]);
                session.ProjectileUnits  = parts[weightIndex + 1];
            }
            else
            {
                session.ProjectileType = line.Trim();
            }
        }

        /// <returns>Null if there is no number that can be read.</returns>
        static decimal? ParseDecimal(string? value) =>
            decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal result)
                ? result
                : null;

        /// <param name="value">A local date such as "JULY 05, 2026 13:30".</param>
        static DateOnly? ParseDate(string? value) =>
            DateTime.TryParseExact(value?.Trim(), ["MMMM d, yyyy H:mm", "MMMM d, yyyy h:mm tt"],
                                   CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date)
                ? DateOnly.FromDateTime(date)
                : null;

        /// <summary>
        ///     Finds the unit in a label such as "Speed (FPS)".
        /// </summary>
        static string FindUnit(string label)
        {
            int start = label.IndexOf('(');
            int end   = label.IndexOf(')', start + 1);
            return start >= 0 && end > start ? label[(start + 1)..end].Trim() : string.Empty;
        }
    }
}
