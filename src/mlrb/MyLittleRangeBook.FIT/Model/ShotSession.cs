namespace MyLittleRangeBook.FIT.Model
{
    /// <summary>
    ///     A session holds data about a single Xero shooting session.
    /// </summary>
    public class ShotSession
    {
        /// <summary>
        /// </summary>
        /// <param name="id">Must be unique value to identify the shot session.</param>
        public ShotSession(string id)
        {
            Id                = id;
            FileName          = string.Empty;
            ProjectileType    = "Rifle";
            Notes             = string.Empty;
            ProjectileUnits   = "grains";
            VelocityUnits     = "m/s";
            SoftwareVersion   = "Unknown";
        }


        public string Id { get; set; }

        public string FileName { get; set; }

        public DateTimeOffset DateTimeUtc      { get; set; }
        public int            ShotCount        => Shots.ActiveShots.Count();
        public decimal?       ProjectileWeight { get; set; }
        public string         ProjectileType   { get; set; }

        /// <summary>
        ///     The first line of a ShotView file, which is the name that the user gave the session.
        /// </summary>
        public string? Title { get; set; }

        /// <summary>
        ///     The local date, if the file has one.
        /// </summary>
        public DateOnly? LocalDate { get; set; }

        /// <summary>
        ///     True if the average and the other statistics are known to cover every shot in the file.
        /// </summary>
        public bool AllShotsIncluded { get; set; }

        /// <summary>
        ///     Null if the file has no average that can be read. The same applies to the other statistics.
        /// </summary>
        public decimal? AverageSpeed { get; set; }

        public decimal? ExtremeSpread { get; set; }

        public decimal? StandardDeviation { get; set; }

        public ShotCollection Shots { get; } = [];

        public uint SerialNumber { get; set; }

        public ushort?        Manufacturer    { get; set; }
        public ushort?        Product         { get; set; }
        public byte?          Type            { get; set; }
        public string         SoftwareVersion { get; set; }
        public DateTimeOffset TimeCreated     { get; set; }

        public string Notes           { get; set; }
        public string ProjectileUnits { get; set; }

        /// <summary>
        ///     The Xero uses m/s as the default.
        /// </summary>
        public string VelocityUnits { get; set; }

        public int MaxSpeed { get; set; }
        public int MinSpeed { get; set; }

        public void AddShot(Shot shot)
        {
            if (Shots.Contains(shot))
                // TODO [TO20240928] Could check the .Id value, if these are the same, then "add" becomes "replace".
            {
                throw new ArgumentException($"The collection already has a shot number {shot.ShotNumber}");
            }

            Shots.Add(shot);
        }


        public override string ToString() =>
            $"{Shots.Count} shots. Avg: {AverageSpeed} {VelocityUnits}, Max: {MaxSpeed} {VelocityUnits}, Min: {MinSpeed} {VelocityUnits}, SD: {StandardDeviation:F1} {VelocityUnits}";
    }
}