using FluentResults;
using JasperFx.Events;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.Tests.Recipes
{
    public sealed class RecipeEventWriterTests : IAsyncDisposable
    {
        readonly RecipeTestDatabase _database = new();

        static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

        public ValueTask DisposeAsync() => _database.DisposeAsync();

        [Fact]
        public async Task Create_stores_revision_1_exactly_as_entered()
        {
            RecipeValues values = RecipeTestDatabase.Values with
            {
                Details = new RecipeDetails(new(24.30m, WeightUnit.Grain))
                {
                    UniqueTekSetting = 42,
                    Coal             = new(57.40m, LengthUnit.Millimeter),
                    Cbto             = new(1.800m, LengthUnit.Inch),
                    ProjectileLength = new(0.935m, LengthUnit.Inch),
                    CaseMake         = " Federal ",
                    Headstamp        = " FC ",
                    CaseCapacity     = new(31.50m, CaseCapacityUnit.GrainsOfWater),
                    CaseLength       = new(1.759m, LengthUnit.Inch)
                }
            };

            Result<MlrbId> created = await _database.WriteAsync(writer => writer.CreateAsync(
                " 75gr V-MAX ", RecipeTestDatabase.SixByFortyFive.Id, values, " For gophers ", CancellationToken));

            Recipe recipe = await _database.LoadAsync(created.Value);
            recipe.Id.ShouldBe(created.Value);
            recipe.Name.ShouldBe("75gr V-MAX");
            recipe.CartridgeId.ShouldBe(RecipeTestDatabase.SixByFortyFive.Id);
            recipe.Notes.ShouldHaveSingleItem().Content.ShouldBe("For gophers");
            RecipeRevision revision = recipe.Revisions.ShouldHaveSingleItem();
            revision.Number.ShouldBe(1);
            revision.Values.ShouldBe(values with
            {
                Details = values.Details with { CaseMake = "Federal", Headstamp = "FC" }
            });
            revision.Values.Details.Coal!.ToString().ShouldBe("57.40 mm");
        }

        [Fact]
        public async Task Create_works_when_the_old_recipe_table_exists()
        {
            // The layout that Fisher made for the directly stored Recipe document, before recipes were event-sourced.
            await ExecuteAsync("""
                               CREATE TABLE fi_doc_recipe (
                                   id                  TEXT       NOT NULL PRIMARY KEY,
                                   data                TEXT       NOT NULL,
                                   guid_version        TEXT       NOT NULL,
                                   dotnet_type         TEXT       ,
                                   last_modified       TEXT       NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
                                   is_deleted          INTEGER    NOT NULL DEFAULT 0,
                                   deleted_at          TEXT       ,
                                   created_at          TEXT       NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
                                   correlation_id      TEXT       ,
                                   causation_id        TEXT       ,
                                   last_modified_by    TEXT       ,
                                   headers             TEXT
                               );
                               CREATE INDEX idx_fi_doc_recipe_cartridge_name
                                   ON fi_doc_recipe (json_extract(data, '$.cartridge.name'));
                               """);

            Recipe recipe = await _database.CreateAsync();
            (await ReviseAsync(recipe, ChargeOf(24.6m))).IsSuccess.ShouldBeTrue();

            (await _database.LoadAsync(recipe.Id)).CurrentRevision.Number.ShouldBe(2);
        }

        [Fact]
        public async Task Create_refuses_missing_and_impossible_values()
        {
            RecipeValues values = new(
                new RecipeComponents(new ProjectileProduct("", " ", new(0m, WeightUnit.Grain)),
                                     new PowderProduct("", ""),
                                     new PrimerProduct("", "")),
                new RecipeDetails(new(-1m, WeightUnit.Grain))
                {
                    UniqueTekSetting = -1,
                    Coal             = new(0m, LengthUnit.Inch),
                    Cbto             = new(-1m, LengthUnit.Inch),
                    ProjectileLength = new(0m, LengthUnit.Inch),
                    CaseCapacity     = new(0m, CaseCapacityUnit.CubicCentimeter),
                    CaseLength       = new(0m, LengthUnit.Millimeter)
                });

            Result<MlrbId> result = await _database.WriteAsync(writer => writer.CreateAsync(
                " ", RecipeTestDatabase.SixByFortyFive.Id, values, cancellationToken: CancellationToken));

            result.Errors.Select(error => error.Message).ShouldBe(
            [
                "A recipe name is required.",
                "A projectile make is required.",
                "A projectile model is required.",
                "A powder make is required.",
                "A powder type is required.",
                "A primer make is required.",
                "A primer type is required.",
                "The projectile weight must be greater than zero.",
                "The charge weight must be greater than zero.",
                "The COAL must be greater than zero.",
                "The CBTO must be greater than zero.",
                "The projectile length must be greater than zero.",
                "The case capacity must be greater than zero.",
                "The case length must be greater than zero.",
                "The UniqueTek setting can't be negative."
            ]);
            (await _database.ReadAsync(reader => reader.ListAsync(true, CancellationToken))).Value.ShouldBeEmpty();
        }

        [Theory]
        [InlineData(2.260, LengthUnit.Inch, 57.0, LengthUnit.Millimeter, true)]
        [InlineData(2.260, LengthUnit.Inch, 57.5, LengthUnit.Millimeter, false)]
        [InlineData(25.4, LengthUnit.Millimeter, 1.0, LengthUnit.Inch, false)]
        public async Task Cbto_must_be_shorter_than_coal_after_converting_units(
            double coal, LengthUnit coalUnit, double cbto, LengthUnit cbtoUnit, bool isValid)
        {
            RecipeValues values = With(details => details with
            {
                Coal = new((decimal)coal, coalUnit), Cbto = new((decimal)cbto, cbtoUnit)
            });

            Result<MlrbId> result = await _database.WriteAsync(writer => writer.CreateAsync(
                "Recipe", RecipeTestDatabase.SixByFortyFive.Id, values, cancellationToken: CancellationToken));

            result.IsSuccess.ShouldBe(isValid);
        }

        [Fact]
        public async Task Create_refuses_an_unknown_or_retired_cartridge()
        {
            foreach (MlrbId cartridgeId in new[] { new MlrbId(), RecipeTestDatabase.Retired.Id })
            {
                Result<MlrbId> result = await _database.WriteAsync(writer => writer.CreateAsync(
                    "Recipe", cartridgeId, RecipeTestDatabase.Values, cancellationToken: CancellationToken));

                result.IsFailed.ShouldBeTrue();
            }
        }

        [Fact]
        public async Task A_recipe_keeps_working_after_its_cartridge_is_retired()
        {
            Recipe recipe = await _database.CreateAsync();
            _database.Cartridges[0] = RecipeTestDatabase.SixByFortyFive with { IsActive = false };

            (await ReviseAsync(recipe, ChargeOf(24.6m))).IsSuccess.ShouldBeTrue();
        }

        [Fact]
        public async Task A_name_is_unique_within_its_cartridge_even_when_archived()
        {
            Recipe recipe = await _database.CreateAsync("Varmint");
            await _database.CreateAsync("Varmint", RecipeTestDatabase.TwoTwoThree.Id);

            (await CreateVarmintAsync()).Errors.ShouldHaveSingleItem().Message.ShouldContain("already named 'Varmint'");
            (await ArchiveAsync(recipe)).IsSuccess.ShouldBeTrue();
            (await CreateVarmintAsync()).Errors.ShouldHaveSingleItem().Message.ShouldContain("archived recipe");

            Task<Result<MlrbId>> CreateVarmintAsync() => _database.WriteAsync(writer => writer.CreateAsync(
                " VARMINT ", RecipeTestDatabase.SixByFortyFive.Id, RecipeTestDatabase.Values,
                cancellationToken: CancellationToken));
        }

        [Fact]
        public async Task The_database_refuses_a_duplicate_name_that_the_check_missed()
        {
            Recipe recipe = await _database.CreateAsync();

            SqliteException exception = await Should.ThrowAsync<SqliteException>(() => ExecuteAsync(
                $"""
                 INSERT INTO fi_doc_recipe (id, data)
                 SELECT '{Guid.CreateVersion7()}', data FROM fi_doc_recipe;
                 """));

            exception.Message.ShouldContain("UNIQUE");
            (await _database.LoadAsync(recipe.Id)).Name.ShouldBe(recipe.Name);
        }

        [Fact]
        public async Task Revise_adds_a_revision_and_keeps_the_earlier_ones()
        {
            Recipe recipe = await _database.CreateAsync();

            Result<RecipeChange> second = await ReviseAsync(recipe, ChargeOf(24.6m), " Faster ");
            second.Value.ShouldBe(new RecipeChange(true, 2));
            Result<RecipeChange> third = await ReviseAsync(await _database.LoadAsync(recipe.Id),
                                                           RecipeTestDatabase.Values);
            third.Value.ShouldBe(new RecipeChange(true, 3));

            recipe = await _database.LoadAsync(recipe.Id);
            recipe.Revisions.Select(revision => (revision.Number, revision.Values.Details.ChargeWeight.Value,
                                                 revision.Reason))
                  .ShouldBe([(1, 24.3m, null), (2, 24.6m, "Faster"), (3, 24.3m, null)]);
        }

        [Fact]
        public async Task Revise_refuses_a_different_component_product()
        {
            Recipe recipe = await _database.CreateAsync();
            RecipeComponents components = RecipeTestDatabase.Values.Components;
            RecipeComponents[] changed =
            [
                components with { Projectile = components.Projectile with { Weight = new(58m, WeightUnit.Grain) } },
                components with { Powder = new PowderProduct("Hodgdon", "Varget") },
                components with { Primer = new PrimerProduct("CCI", "400") }
            ];

            foreach (RecipeComponents different in changed)
            {
                Result<RecipeChange> result =
                    await ReviseAsync(recipe, RecipeTestDatabase.Values with { Components = different });

                string message = result.Errors.ShouldHaveSingleItem().Message;
                message.ShouldContain("variant");
                message.ShouldContain("correct");
            }

            (await EventTypesAsync(recipe)).ShouldBe([typeof(RecipeCreated)]);
        }

        [Fact]
        public async Task Correct_fixes_the_current_revision_without_adding_one()
        {
            Recipe recipe = await _database.CreateAsync();
            await ReviseAsync(recipe, ChargeOf(24.6m), "Faster");
            RecipeValues corrected = ChargeOf(24.5m) with
            {
                Components = RecipeTestDatabase.Values.Components with { Powder = new PowderProduct("Hodgdon", "8208") }
            };

            Result<RecipeChange> result = await CorrectAsync(await _database.LoadAsync(recipe.Id), corrected);

            result.Value.ShouldBe(new RecipeChange(true, 2));
            recipe = await _database.LoadAsync(recipe.Id);
            recipe.Revisions[0].Values.ShouldBe(RecipeTestDatabase.Values);
            recipe.Revisions[0].CorrectedUtc.ShouldBeNull();
            recipe.CurrentRevision.Values.ShouldBe(corrected);
            recipe.CurrentRevision.Reason.ShouldBe("Faster");
            recipe.CurrentRevision.CorrectedUtc.ShouldNotBeNull();
        }

        [Fact]
        public async Task Revise_and_correct_refuse_impossible_values()
        {
            Recipe recipe = await _database.CreateAsync();

            (await ReviseAsync(recipe, ChargeOf(0m))).IsFailed.ShouldBeTrue();
            (await CorrectAsync(recipe, ChargeOf(0m))).IsFailed.ShouldBeTrue();

            (await EventTypesAsync(recipe)).ShouldBe([typeof(RecipeCreated)]);
        }

        [Fact]
        public async Task A_change_that_alters_nothing_records_nothing()
        {
            Recipe recipe = await _database.CreateAsync();
            RecipeChange unchanged = new(false, 1);

            (await ReviseAsync(recipe, RecipeTestDatabase.Values, "No reason")).Value.ShouldBe(unchanged);
            (await CorrectAsync(recipe, RecipeTestDatabase.Values)).Value.ShouldBe(unchanged);
            (await RenameAsync(recipe, $" {recipe.Name} ")).Value.ShouldBe(unchanged);
            (await RestoreAsync(recipe)).Value.ShouldBe(unchanged);

            (await EventTypesAsync(recipe)).ShouldBe([typeof(RecipeCreated)]);
        }

        [Fact]
        public async Task Rename_changes_the_name_and_frees_the_old_one()
        {
            Recipe recipe = await _database.CreateAsync("Old");

            (await RenameAsync(recipe, " New ")).Value.ShouldBe(new RecipeChange(true, 1));
            (await RenameAsync(await _database.LoadAsync(recipe.Id), "NEW")).Value.Changed.ShouldBeTrue();

            (await _database.LoadAsync(recipe.Id)).Name.ShouldBe("NEW");
            await _database.CreateAsync("Old");
        }

        [Fact]
        public async Task Rename_refuses_a_blank_or_taken_name()
        {
            Recipe recipe = await _database.CreateAsync("First");
            await _database.CreateAsync("Second");

            (await RenameAsync(recipe, " ")).IsFailed.ShouldBeTrue();
            (await RenameAsync(recipe, "SECOND")).IsFailed.ShouldBeTrue();
        }

        [Fact]
        public async Task AddNote_adds_a_note_without_a_revision_and_refuses_a_blank_one()
        {
            Recipe recipe = await _database.CreateAsync(note: "First");

            (await AddNoteAsync(recipe, " Second ")).Value.ShouldBe(new RecipeChange(true, 1));
            recipe = await _database.LoadAsync(recipe.Id);
            (await AddNoteAsync(recipe, " ")).IsFailed.ShouldBeTrue();

            recipe.Notes.Select(note => note.Content).ShouldBe(["First", "Second"]);
        }

        [Fact]
        public async Task An_archived_recipe_refuses_changes_until_it_is_restored()
        {
            Recipe recipe = await _database.CreateAsync();
            (await ArchiveAsync(recipe)).Value.Changed.ShouldBeTrue();
            recipe = await _database.LoadAsync(recipe.Id);
            recipe.IsArchived.ShouldBeTrue();

            Result<RecipeChange>[] refused =
            [
                await ReviseAsync(recipe, ChargeOf(24.6m)),
                await CorrectAsync(recipe, ChargeOf(24.6m)),
                await RenameAsync(recipe, "New"),
                await AddNoteAsync(recipe, "Note")
            ];
            refused.ShouldAllBe(result => result.IsFailed && result.Errors[0].Message.Contains("archived"));
            (await ArchiveAsync(recipe)).Value.Changed.ShouldBeFalse();

            (await RestoreAsync(recipe)).Value.Changed.ShouldBeTrue();
            (await ReviseAsync(await _database.LoadAsync(recipe.Id), ChargeOf(24.6m))).IsSuccess.ShouldBeTrue();
            (await EventTypesAsync(recipe)).ShouldBe(
                [typeof(RecipeCreated), typeof(RecipeArchived), typeof(RecipeRestored), typeof(RecipeRevised)]);
        }

        [Fact]
        public async Task A_change_is_refused_if_the_recipe_changed_after_it_was_read()
        {
            Recipe recipe = await _database.CreateAsync();
            (await AddNoteAsync(recipe, "Someone else's change")).IsSuccess.ShouldBeTrue();

            Result<RecipeChange>[] refused =
            [
                await ReviseAsync(recipe, ChargeOf(24.6m)),
                await CorrectAsync(recipe, ChargeOf(24.6m)),
                await RenameAsync(recipe, "New"),
                await AddNoteAsync(recipe, "Note"),
                await ArchiveAsync(recipe),
                await RestoreAsync(recipe)
            ];

            refused.ShouldAllBe(result => result.IsFailed && result.Errors[0].Message.Contains("Open it again"));
            (await EventTypesAsync(recipe)).ShouldBe([typeof(RecipeCreated), typeof(RecipeNoteAdded)]);
        }

        [Fact]
        public async Task Only_one_of_several_simultaneous_changes_is_saved()
        {
            Recipe recipe = await _database.CreateAsync();

            Result<RecipeChange>[] results = await Task.WhenAll(
                Enumerable.Range(1, 4).Select(i => Task.Run(() => ReviseAsync(recipe, ChargeOf(24m + i)))));

            results.Count(result => result.IsSuccess).ShouldBe(1);
            (await _database.LoadAsync(recipe.Id)).Revisions.Count.ShouldBe(2);
        }

        [Fact]
        public async Task A_change_to_an_unknown_recipe_is_refused()
        {
            Recipe unknown = new() { Id = new MlrbId(), Version = 1 };

            (await ArchiveAsync(unknown)).Errors.ShouldHaveSingleItem().Message.ShouldContain("was not found");
        }

        [Fact]
        public async Task Cancellation_is_not_turned_into_a_failure() =>
            await Should.ThrowAsync<OperationCanceledException>(() => _database.WriteAsync(writer => writer.CreateAsync(
                "Recipe", RecipeTestDatabase.SixByFortyFive.Id, RecipeTestDatabase.Values,
                cancellationToken: new CancellationToken(true))));

        static RecipeValues With(Func<RecipeDetails, RecipeDetails> change) =>
            RecipeTestDatabase.Values with { Details = change(RecipeTestDatabase.Values.Details) };

        static RecipeValues ChargeOf(decimal grains) =>
            With(details => details with { ChargeWeight = new(grains, WeightUnit.Grain) });

        Task<Result<RecipeChange>> ReviseAsync(Recipe recipe, RecipeValues values, string? reason = null) =>
            _database.WriteAsync(writer => writer.ReviseAsync(recipe.Id, recipe.Version, values, reason,
                                                              CancellationToken));

        Task<Result<RecipeChange>> CorrectAsync(Recipe recipe, RecipeValues values) =>
            _database.WriteAsync(writer => writer.CorrectAsync(recipe.Id, recipe.Version, values, CancellationToken));

        Task<Result<RecipeChange>> RenameAsync(Recipe recipe, string name) =>
            _database.WriteAsync(writer => writer.RenameAsync(recipe.Id, recipe.Version, name, CancellationToken));

        Task<Result<RecipeChange>> AddNoteAsync(Recipe recipe, string text) =>
            _database.WriteAsync(writer => writer.AddNoteAsync(recipe.Id, recipe.Version, text, CancellationToken));

        Task<Result<RecipeChange>> ArchiveAsync(Recipe recipe) =>
            _database.WriteAsync(writer => writer.ArchiveAsync(recipe.Id, recipe.Version, CancellationToken));

        Task<Result<RecipeChange>> RestoreAsync(Recipe recipe) =>
            _database.WriteAsync(writer => writer.RestoreAsync(recipe.Id, recipe.Version, CancellationToken));

        async Task<IEnumerable<Type>> EventTypesAsync(Recipe recipe)
        {
            IReadOnlyList<IEvent> events = await _database.QueryAsync(session => session.Events.FetchStreamAsync(
                recipe.Id.ToGuid(), token: CancellationToken));
            return events.Select(recipeEvent => recipeEvent.Data.GetType());
        }

        async Task ExecuteAsync(string sql)
        {
            await using SqliteConnection connection = new(_database.ConnectionString);
            await connection.OpenAsync(CancellationToken);
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(CancellationToken);
        }
    }
}
