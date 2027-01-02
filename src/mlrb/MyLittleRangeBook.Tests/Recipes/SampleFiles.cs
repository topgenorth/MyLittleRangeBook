namespace MyLittleRangeBook.Tests.Recipes
{
    /// <summary>
    ///     Real files from the data folder of the repository, which the build copies.
    /// </summary>
    static class SampleFiles
    {
        public const string QuickLoadReport = "6x45-75Hornady-8208XBR.lod";
        public const string QuickLoadInput  = "80gr-BarnesTTSX_23.0gr-IMR8208_FederalCase.dat";
        public const string GrtLoad         = "27.3gr BLC2.grtload";
        public const string ShotView        = "CZ457_2026-07-05_13-30-54.csv";

        public static string Path(string fileName) =>
            System.IO.Path.Combine(AppContext.BaseDirectory, "SampleFiles", fileName);

        public static byte[] Read(string fileName) => File.ReadAllBytes(Path(fileName));
    }
}
