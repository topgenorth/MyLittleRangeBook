using FluentResults;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.Tests.Recipes
{
    public sealed class LoadDataMatchTests : IAsyncDisposable
    {
        readonly RecipeTestDatabase _database = new();

        static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

        public ValueTask DisposeAsync() => _database.DisposeAsync();

        [Theory]
        [InlineData("6 x 45 (6-223)", "6×45mm")]
        [InlineData("6x45 (6-223)", "6×45mm")]
        [InlineData(".308 Win. (308 Winchester, 7,62 x 51)", ".308 Winchester")]
        [InlineData("Something else (308 Winchester)", ".308 Winchester")]
        [InlineData("8 x 57 IS (8 x 57 JS)", "8×57mm Mauser")]
        [InlineData("8x57mm mauser", "8×57mm Mauser")]
        // Two cartridges have this name.
        [InlineData("Wildcat", null)]
        // The name outside the brackets is another cartridge than the one inside.
        [InlineData("6x45 (308 Win)", null)]
        [InlineData("()", null)]
        [InlineData("9 mm Luger", null)]
        public async Task The_cartridge_is_found_only_if_exactly_one_matches(string name, string? expected)
        {
            UseCatalog(("6×45mm", "6x45"), (".308 Winchester", ".308 Win"), ("8×57mm Mauser", "8x57 IS"), ("A", "Wildcat"),
                       ("B", "Wildcat"));

            LoadDataMatch match = await MatchAsync(Empty with { Cartridge = name });

            match.Cartridge?.Name.ShouldBe(expected);
            (match.Cartridge is null).ShouldBe(expected is null);
        }

        [Theory]
        [InlineData(SampleFiles.QuickLoadReport, "Hornady", "V-MAX 22420", "IMR", "8208 XBR")]
        [InlineData(SampleFiles.QuickLoadInput, "Barnes", "'TTSX' BT 30208", "IMR", "8208 XBR")]
        [InlineData("178grHornady-IMR3031-OBT.grtload", "Hornady", "BTHP Match 30631", "IMR", "3031")]
        [InlineData(SampleFiles.GrtLoad, "Hornady", "V-MAX 22420", "Hodgdon", "BL-C2")]
        public async Task A_new_product_is_separated_into_make_and_model(
            string fileName, string projectileMake, string projectileModel, string powderMake, string powderType)
        {
            LoadDataMatch match = await MatchAsync(await ReadAsync(fileName));

            match.Projectile.ShouldBe(new ProjectileProduct(projectileMake, projectileModel, match.File.ProjectileWeight!));
            match.Powder.ShouldBe(new PowderProduct(powderMake, powderType));
        }

        [Fact]
        public async Task A_make_of_several_words_is_kept_if_the_file_has_it()
        {
            LoadDataMatch match = await MatchAsync(Empty with { Powder = "Reload Swiss RS 52", PowderMake = "Reload Swiss", Primer = "500" });

            match.Powder.ShouldBe(new PowderProduct("Reload Swiss", "RS 52"));
            match.Primer.ShouldBe(new PrimerProduct("", "500"));
            match.Projectile.ShouldBeNull();
        }

        [Fact]
        public async Task Products_are_written_as_in_other_recipes()
        {
            ProjectileProduct projectile = new("Hornady", "V-Max #22420", new(75m, WeightUnit.Grain));
            await CreateAsync("One", new(projectile, new("Hodgdon", "BL-C(2)"), new("CCI", "BR-4")));
            await CreateAsync("Two", new(projectile, new("HODGDON", "BL-C(2)"), new("CCI", "BR-4")));
            await CreateAsync("Three", new(projectile with { Model = "V-MAX" }, new("Hodgdon", "BL-C(2)"), new("CCI", "BR-4")));

            LoadDataMatch match = await MatchAsync(await ReadAsync(SampleFiles.GrtLoad));
            match.Projectile.ShouldBe(projectile);
            match.Powder.ShouldBe(new PowderProduct("Hodgdon", "BL-C(2)"));

            // A product that only starts the same is another one, and so is a projectile of another weight.
            match = await MatchAsync(Empty with { Powder = "Hodgdon BL-C2 SC" });
            match.Powder.ShouldBe(new PowderProduct("Hodgdon", "BL-C2 SC"));
            match = await MatchAsync(Empty with { Projectile = "Hornady V-MAX 22420", ProjectileWeight = new(60m, WeightUnit.Grain) });
            match.Projectile.ShouldBe(new ProjectileProduct("Hornady", "V-MAX 22420", new(60m, WeightUnit.Grain)));
        }

        [Fact]
        public async Task Details_that_are_the_same_apart_from_rounding_stay_as_recorded()
        {
            LoadDataFile file = await ReadAsync(SampleFiles.QuickLoadInput);
            RecipeDetails recorded = new(new(23m, WeightUnit.Grain))
            {
                UniqueTekSetting = 40, Coal = new(57.66m, LengthUnit.Millimeter), Cbto = new(1.8m, LengthUnit.Inch),
                CaseMake = "federal", CaseLength = new(1.75m, LengthUnit.Inch)
            };

            file.UpdateDetails(recorded).ShouldBe(recorded with
            {
                ProjectileLength = new(1.081m, LengthUnit.Inch), CaseCapacity = new(30.06m, CaseCapacityUnit.GrainsOfWater),
                CaseLength = new(1.742m, LengthUnit.Inch)
            });
        }

        [Fact]
        public async Task A_recipe_is_saved_with_its_file_and_velocity_or_not_at_all()
        {
            NewRecipeAttachment file     = new("load.lod", RecipeAttachmentKind.QuickLoad, "text"u8.ToArray());
            PredictedVelocity   velocity = new(new(2800m, VelocityUnit.FeetPerSecond), "QuickLOAD", new(24m, LengthUnit.Inch));

            // Without the table for the contents of files, the last step fails.
            (await CreateAsync("Recipe", RecipeTestDatabase.Values.Components, velocity, file)).IsFailed.ShouldBeTrue();
            (await ListAsync()).ShouldBeEmpty();

            await _database.CreateMediaAssetsTableAsync();
            (await CreateAsync("Recipe", RecipeTestDatabase.Values.Components, velocity with { Source = " " },
                               file with { Bytes = [] })).Errors.Select(error => error.Message)
               .ShouldBe(["A source is required.", "The file is empty."]);
            (await ListAsync()).ShouldBeEmpty();

            Result<MlrbId> created = await CreateAsync("Recipe", RecipeTestDatabase.Values.Components, velocity, file);
            Recipe recipe = await _database.LoadAsync(created.Value);
            recipe.Velocities.ShouldHaveSingleItem().Predicted.ShouldBe(velocity with { AttachmentNumber = 1 });
            (await _database.ReadAsync(reader => reader.FindAttachmentFileAsync(recipe, 1, CancellationToken))).Value.Bytes
               .ShouldBe(file.Bytes);
        }

        [Fact]
        public async Task A_revision_is_refused_if_its_velocity_is()
        {
            Recipe       recipe = await _database.CreateAsync();
            RecipeValues faster = RecipeTestDatabase.Values with { Details = new(new(25m, WeightUnit.Grain)) };
            PredictedVelocity velocity = new(new(2800m, VelocityUnit.FeetPerSecond), "GRT", new(24m, LengthUnit.Inch));

            (await ReviseAsync(faster, velocity with { AttachmentNumber = 4 })).Errors.ShouldHaveSingleItem().Message
               .ShouldBe("Recipe '75gr V-MAX' has no attachment 4.");
            (await ReviseAsync(RecipeTestDatabase.Values, velocity)).IsFailed.ShouldBeTrue();
            (await _database.LoadAsync(recipe.Id)).Version.ShouldBe(recipe.Version);

            (await ReviseAsync(faster, velocity)).Value.ShouldBe(new RecipeChange(true, 2));
            (await _database.LoadAsync(recipe.Id)).Velocities.ShouldHaveSingleItem().RevisionNumber.ShouldBe(2);

            Task<Result<RecipeChange>> ReviseAsync(RecipeValues values, PredictedVelocity predicted) =>
                _database.WriteAsync(writer => writer.ReviseAsync(recipe.Id, recipe.Version, values, null, predicted,
                                                                  CancellationToken));
        }

        static LoadDataFile Empty { get; } = new(RecipeAttachmentKind.QuickLoad, "QuickLOAD");

        void UseCatalog(params (string Name, string Alias)[] cartridges)
        {
            _database.Cartridges.Clear();
            _database.Cartridges.AddRange(cartridges.Select(item => RecipeTestDatabase.TwoTwoThree with
            {
                Id = new MlrbId(), Name = item.Name, CommonName = item.Alias
            }));
        }

        static async Task<LoadDataFile> ReadAsync(string fileName) =>
            (await RecipeTestDatabase.LoadDataReader.ReadAsync(fileName, SampleFiles.Read(fileName), CancellationToken)).Value;

        async Task<LoadDataMatch> MatchAsync(LoadDataFile file) =>
            (await _database.ReadAsync(reader => reader.MatchAsync(file, CancellationToken))).Value;

        async Task<IReadOnlyList<RecipeWithCartridge>> ListAsync() =>
            (await _database.ReadAsync(reader => reader.ListAsync(true, CancellationToken))).Value;

        Task<Result<MlrbId>> CreateAsync(string name, RecipeComponents components, PredictedVelocity? velocity = null,
                                         NewRecipeAttachment? file = null) =>
            _database.WriteAsync(writer => writer.CreateAsync(
                name, RecipeTestDatabase.SixByFortyFive.Id, RecipeTestDatabase.Values with { Components = components }, null,
                velocity, file, CancellationToken));
    }
}
