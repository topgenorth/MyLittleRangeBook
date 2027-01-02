using System.Text;
using FluentResults;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.Tests.Recipes
{
    public sealed class LoadDataFileReaderTests
    {
        static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

        [Fact]
        public async Task A_quickload_report_has_the_load_and_its_predicted_velocity()
        {
            LoadDataFile file = await ReadSampleAsync(SampleFiles.QuickLoadReport);

            file.Kind.ShouldBe(RecipeAttachmentKind.QuickLoad);
            file.Cartridge.ShouldBe("6 x 45 (6-223)");
            file.Projectile.ShouldBe(".243, 75, Hornady V-MAX 22420 with boattail");
            file.ProjectileWeight.ShouldBe(Grains(75m));
            file.ProjectileLength.ShouldBe(Inches(0.935m));
            file.Powder.ShouldBe("IMR 8208 XBR");
            file.ChargeWeight.ShouldBe(Grains(25.5m));
            file.Primer.ShouldBeNull();
            file.Coal.ShouldBe(Inches(2.26m));
            file.CaseCapacity.ShouldBe(GrainsOfWater(31.5m));
            file.CaseLength.ShouldBe(Inches(1.759m));
            file.BarrelLength.ShouldBe(Inches(20m));
            file.PredictedVelocity.ShouldBe(new Measurement<VelocityUnit>(2819m, VelocityUnit.FeetPerSecond));
            file.Measured.ShouldBeNull();
            file.Unread.ShouldBeEmpty();
        }

        [Fact]
        public async Task A_quickload_input_file_has_the_primer_and_case_but_no_velocity()
        {
            LoadDataFile file = await ReadSampleAsync(SampleFiles.QuickLoadInput);

            file.Cartridge.ShouldBe("6 x 45 (6-223)");
            file.Projectile.ShouldBe(".243, 80, Barnes 'TTSX' BT 30208");
            file.ProjectileWeight.ShouldBe(Grains(80m));
            file.ProjectileLength.ShouldBe(Inches(1.081m));
            file.Powder.ShouldBe("IMR 8208 XBR");
            file.ChargeWeight.ShouldBe(Grains(23.03m));
            file.Primer.ShouldBe("CCI 500");
            file.Coal.ShouldBe(Inches(2.27m));
            file.CaseMake.ShouldBe("Federal");
            file.CaseCapacity.ShouldBe(GrainsOfWater(30.06m));
            file.CaseLength.ShouldBe(Inches(1.742m));
            file.BarrelLength.ShouldBe(Inches(20m));
            file.PredictedVelocity.ShouldBeNull();
            file.Unread.ShouldBeEmpty();
        }

        [Theory]
        [InlineData("178grHornady-IMR3031-OBT.grtload", ".308 Win. (308 Winchester, 7,62 x 51)", "Hornady BTHP Match 30631",
                    "IMR 3031", "178", "39.06", "2.91", "56.11", "24")]
        [InlineData("195grInterlock-OBT.grtload", "8 x 57 IS (8 x 57 JS)", "Hornady SP InterLock 3236", "IMR 4895", "195",
                    "46.02", "3.228", "63.43", "23.622")]
        // Its title is about another projectile.
        [InlineData("27.3gr BLC2.grtload", "6x45 (6-223)", "Hornady V-MAX 22420", "Hodgdon BL-C2", "75", "27.3", "2.26",
                    "30.12", "20")]
        public async Task A_grt_file_is_converted_to_inches_and_grains(
            string fileName, string cartridge, string projectile, string powder, string projectileWeight, string chargeWeight,
            string coal, string caseCapacity, string barrelLength)
        {
            LoadDataFile file = await ReadSampleAsync(fileName);

            file.Kind.ShouldBe(RecipeAttachmentKind.GordonsReloadingTool);
            file.Cartridge.ShouldBe(cartridge);
            file.Projectile.ShouldBe(projectile);
            file.Powder.ShouldBe(powder);
            file.ProjectileWeight!.ToString().ShouldBe($"{projectileWeight} gr");
            file.ChargeWeight!.ToString().ShouldBe($"{chargeWeight} gr");
            file.Coal!.ToString().ShouldBe($"{coal} in");
            file.CaseCapacity!.ToString().ShouldBe($"{caseCapacity} grH2O");
            file.BarrelLength!.ToString().ShouldBe($"{barrelLength} in");
            file.PredictedVelocity.ShouldBeNull();
            file.Unread.ShouldBeEmpty();
        }

        [Theory]
        [InlineData(SampleFiles.ShotView, 1370.6, 18.6, 69.8, 9, "2026-07-05", 36)]
        [InlineData("Phoenix_Indoor_range_2026-05-05_14-45-28.csv", 1228.0, 41.8, 257.2, 31, "2026-05-05", 48)]
        [InlineData("Phoenix_Indoor_range_2026-05-05_15-14-49.csv", 1075.4, 17.8, 97.3, 32, "2026-05-05", 40)]
        [InlineData("Tikka_T3_CTR_178gr__2026-09-01_10-44-40.csv", 2617.8, 16.4, 78.5, 20, "2026-09-01", 178)]
        public async Task A_shotview_file_has_the_statistics_that_shotview_reported(
            string fileName, double average, double standardDeviation, double extremeSpread, int shots, string date,
            int projectileWeight)
        {
            LoadDataFile file = await ReadSampleAsync(fileName);

            MeasuredShots measured = file.Measured.ShouldNotBeNull();
            measured.Average.ShouldBe(new Measurement<VelocityUnit>((decimal)average, VelocityUnit.FeetPerSecond));
            measured.StandardDeviation.ShouldBe((decimal)standardDeviation);
            measured.ExtremeSpread.ShouldBe((decimal)extremeSpread);
            measured.ShotCount.ShouldBe(shots);
            measured.Date.ShouldBe(DateOnly.Parse(date));
            file.ProjectileWeight.ShouldBe(Grains(projectileWeight));
            file.Unread.ShouldBeEmpty();
        }

        [Fact]
        public async Task Values_that_cannot_be_read_are_listed_and_not_guessed()
        {
            LoadDataFile report = await ReadChangedAsync(SampleFiles.QuickLoadReport, text => text
                                                            .Replace("(gr)= 25.5", "(gr)= 25,5 ")
                                                            .Replace("Length of barrel       (in)", "Length of barrel       (ft)")
                                                            .Replace("2819 fps", "**** fps"));
            report.Unread.ShouldBe(["Charge weight", "Barrel length", "Predicted velocity"]);
            report.ChargeWeight.ShouldBeNull();

            LoadDataFile input = await ReadChangedAsync(SampleFiles.QuickLoadInput, text => text
                                                           .Replace("powwht= 23.03", "powwht=").Replace("primer=CCI 500", "primer="));
            input.Unread.ShouldBe(["Charge weight"]);
            input.Primer.ShouldBeNull();

            LoadDataFile load = await ReadChangedAsync(SampleFiles.GrtLoad, text => text
                                                          .Replace("value=\"508\" unit=\"mm\"", "value=\"508\" unit=\"furlong\""));
            load.Unread.ShouldBe(["Barrel length"]);

            LoadDataFile shots = await ReadChangedAsync(SampleFiles.ShotView, text => text
                                                           .Replace("AVERAGE SPEED,\"1,370.6\"", "AVERAGE SPEED,fast")
                                                           .Replace("JULY", "JUILLET")
                                                           .Replace("All shots included", "8 of 9 shots included"));
            shots.Unread.ShouldBe(["Average velocity", "Shots", "Date"]);
            shots.Measured!.Average.ShouldBeNull();
            shots.Measured.StandardDeviation.ShouldBe(18.6m);
        }

        [Fact]
        public async Task A_shotview_file_can_use_metres_per_second()
        {
            LoadDataFile file = await ReadChangedAsync(SampleFiles.ShotView,
                                                       text => text.Replace("Speed (FPS)", "Speed (MPS)"));

            file.Measured!.Average.ShouldBe(new Measurement<VelocityUnit>(1370.6m, VelocityUnit.MetersPerSecond));
        }

        [Fact]
        public async Task Old_grt_files_have_latin_1_text()
        {
            LoadDataFile file = await ReadChangedAsync(SampleFiles.GrtLoad,
                                                       text => text.Replace("value=\"BL-C2\"", "value=\"N%FCrnberg%20%2B1\""));

            file.Powder.ShouldBe("Hodgdon Nürnberg +1");
        }

        [Fact]
        public async Task Other_and_damaged_files_are_refused()
        {
            (await ReadAsync("notes.csv", "one,two\n1,2"u8.ToArray())).Errors.ShouldHaveSingleItem().Message
               .ShouldBe("'notes.csv' is not a QuickLOAD, Gordon's Reloading Tool, or ShotView file.");

            byte[] half = SampleFiles.Read(SampleFiles.GrtLoad)[..4000];
            (await ReadAsync("half.grtload", half)).Errors.ShouldHaveSingleItem().Message
               .ShouldBe("'half.grtload' can't be read. It may be damaged.");
        }

        [Fact]
        public async Task Only_real_differences_from_a_revision_are_found()
        {
            LoadDataFile file = await ReadSampleAsync(SampleFiles.QuickLoadInput);
            RecipeValues same = new(
                new RecipeComponents(new ProjectileProduct("Barnes", "TTSX BT", Grains(80m)),
                                     new PowderProduct("Hodgdon", "8208XBR"), new PrimerProduct("CCI", "500")),
                new RecipeDetails(Grains(23m))
                {
                    Coal = new(57.66m, LengthUnit.Millimeter), CaseMake = "federal", CaseCapacity = GrainsOfWater(30.1m)
                });

            file.FindDifferences(same).ShouldBeEmpty();

            file.FindDifferences(same with
            {
                Components = same.Components with { Powder = new PowderProduct("IMR", "4895") },
                Details = same.Details with { ChargeWeight = Grains(23.2m), Coal = Inches(2.26m) }
            }).ShouldBe(
            [
                new LoadDataDifference("Powder", "IMR 8208 XBR", "IMR 4895"),
                new LoadDataDifference("Charge weight", "23.03 gr", "23.2 gr"),
                new LoadDataDifference("COAL", "2.27 in", "2.26 in")
            ]);
        }

        static Measurement<WeightUnit> Grains(decimal value) => new(value, WeightUnit.Grain);

        static Measurement<LengthUnit> Inches(decimal value) => new(value, LengthUnit.Inch);

        static Measurement<CaseCapacityUnit> GrainsOfWater(decimal value) => new(value, CaseCapacityUnit.GrainsOfWater);

        static Task<Result<LoadDataFile>> ReadAsync(string fileName, byte[] bytes) =>
            RecipeTestDatabase.LoadDataReader.ReadAsync(fileName, bytes, CancellationToken);

        static async Task<LoadDataFile> ReadSampleAsync(string fileName) =>
            (await ReadAsync(fileName, SampleFiles.Read(fileName))).Value;

        /// <summary>
        ///     Reads a sample after changing its text, which must make a difference.
        /// </summary>
        static async Task<LoadDataFile> ReadChangedAsync(string fileName, Func<string, string> change)
        {
            string text    = Encoding.Latin1.GetString(SampleFiles.Read(fileName));
            string changed = change(text);
            changed.ShouldNotBe(text);
            return (await ReadAsync(fileName, Encoding.Latin1.GetBytes(changed))).Value;
        }
    }
}
