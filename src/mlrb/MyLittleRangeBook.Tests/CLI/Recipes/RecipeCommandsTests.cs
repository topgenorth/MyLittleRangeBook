using MyLittleRangeBook.Console;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;
using MyLittleRangeBook.Tests.Recipes;
using Spectre.Console.Testing;

namespace MyLittleRangeBook.Tests.CLI.Recipes
{
    public sealed class RecipeCommandsTests : IAsyncDisposable
    {
        readonly TestConsole        _console  = new TestConsole().Width(200);
        readonly RecipeTestDatabase _database = new();
        readonly ICliDisplay        _display  = Substitute.For<ICliDisplay>();

        public RecipeCommandsTests() => _display.Console.Returns(_console);

        static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

        public async ValueTask DisposeAsync()
        {
            _console.Dispose();
            await _database.DisposeAsync();
        }

        [Fact]
        public async Task A_recipe_can_be_added_revised_corrected_and_shown_by_name()
        {
            (await AddAsync("Varmint [test]")).ShouldBe(ReturnCodes.SUCCESS);
            (await RunAsync(commands => commands.Revise("varmint [test]", "6x45mm", "Faster", chargeWeight: 24.6m,
                                                        cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintSuccess("Recipe 'Varmint [test]' is saved at revision 2.");
            (await RunAsync(commands => commands.Correct("varmint [test]", "6x45mm", powderMake: "Hodgdon",
                                                         clear: ["coal"], cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);

            await RunAsync(commands => commands.Show("Varmint [test]", "6x45mm", CancellationToken));
            _console.Output.ShouldContain("Varmint [test]");
            _console.Output.ShouldContain("Hodgdon 8208 XBR");
            _console.Output.ShouldContain("24.6 gr");
            _console.Output.ShouldContain("Faster");
            _console.Output.ShouldNotContain("COAL");
        }

        [Fact]
        public async Task History_shows_what_changed_in_each_revision()
        {
            Recipe recipe = await _database.CreateAsync();
            await RunAsync(commands => commands.Revise(recipe.Id.ToString(), reason: "Faster", chargeWeight: 24.6m,
                                                       headstamp: "FC", cancellationToken: CancellationToken));

            await RunAsync(commands => commands.History(recipe.Id.ToString(), cancellationToken: CancellationToken));

            _console.Output.ShouldContain("COAL: 2.260 in");
            _console.Output.ShouldContain("Charge weight: 24.3 gr → 24.6 gr");
            _console.Output.ShouldContain("Headstamp: none → FC");
        }

        [Fact]
        public async Task List_shows_archived_recipes_only_on_request()
        {
            Recipe recipe = await _database.CreateAsync("Shelved");
            (await RunAsync(commands => commands.Archive(recipe.Id.ToString(), cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);

            await RunAsync(commands => commands.List(cancellationToken: CancellationToken));
            _console.Output.ShouldNotContain("Shelved");
            _display.Received(1).PrintInfo(Arg.Any<string>());

            await RunAsync(commands => commands.List(true, CancellationToken));
            _console.Output.ShouldContain("Shelved");
            _console.Output.ShouldContain("Archived");
        }

        [Fact]
        public async Task Rename_note_and_restore_change_the_recipe()
        {
            Recipe recipe = await _database.CreateAsync();
            string id     = recipe.Id.ToString();

            await RunAsync(commands => commands.Rename(id, "New name", cancellationToken: CancellationToken));
            await RunAsync(commands => commands.AddNote(id, "A note", cancellationToken: CancellationToken));
            await RunAsync(commands => commands.Archive(id, cancellationToken: CancellationToken));
            await RunAsync(commands => commands.Restore(id, cancellationToken: CancellationToken));

            recipe = await _database.LoadAsync(recipe.Id);
            recipe.Name.ShouldBe("New name");
            recipe.Notes.ShouldHaveSingleItem().Content.ShouldBe("A note");
            recipe.IsArchived.ShouldBeFalse();
            recipe.Version.ShouldBe(5);
        }

        [Fact]
        public async Task A_variant_copies_the_chosen_revision_and_warns_about_copied_load_values()
        {
            string parentId = (await _database.CreateAsync("Parent")).Id.ToString();
            await RunAsync(commands => commands.Revise(parentId, chargeWeight: 24.6m, cbto: 1.8m,
                                                       cancellationToken: CancellationToken));

            (await RunAsync(commands => commands.AddVariant(parentId, "From 1", revision: 1, powderType: "4895",
                                                            cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintWarning(
                "Recheck the values copied from the parent: charge weight (24.3 gr), COAL (2.260 in). " +
                "They may be unsafe with a different component.");

            (await RunAsync(commands => commands.AddVariant("parent", "From 2", "6x45mm", powderType: "4895",
                                                            coal: 2.25m, cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintWarning(
                Arg.Is<string>(message => message.Contains(": charge weight (24.6 gr), CBTO (1.8 in).")));
        }

        [Fact]
        public async Task A_variant_with_no_copied_load_values_has_no_warning()
        {
            string parentId = (await _database.CreateAsync("Parent")).Id.ToString();

            (await RunAsync(commands => commands.AddVariant(parentId, "Variant", powderType: "4895", chargeWeight: 22m,
                                                            clear: ["coal"], cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);

            _display.DidNotReceive().PrintWarning(Arg.Any<string>());
        }

        [Fact]
        public async Task Show_lists_the_parent_and_the_variants()
        {
            string parentId = (await _database.CreateAsync("Parent")).Id.ToString();
            await RunAsync(commands => commands.AddVariant(parentId, "Child [test]", powderType: "4895",
                                                           cancellationToken: CancellationToken));

            await RunAsync(commands => commands.Show(parentId, cancellationToken: CancellationToken));
            _console.Output.ShouldContain("Child [test], from revision 1");
            _console.Output.ShouldNotContain("Variant of");

            await RunAsync(commands => commands.Archive(parentId, cancellationToken: CancellationToken));
            await RunAsync(commands => commands.Show("Child [test]", "6x45mm", CancellationToken));
            _console.Output.ShouldContain("Parent (archived), revision 1");
        }

        [Fact]
        public async Task A_refused_variant_is_shown_and_returned()
        {
            string parentId = (await _database.CreateAsync("Parent")).Id.ToString();

            (await RunAsync(commands => commands.AddVariant(parentId, "Variant", chargeWeight: 25m,
                                                            cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);
            (await RunAsync(commands => commands.AddVariant(parentId, "Variant", revision: 7, powderType: "4895",
                                                            cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);

            _display.Received(1).PrintFailure(Arg.Is<string>(message => message.Contains("needs a different")));
            _display.Received(1).PrintFailure("Recipe 'Parent' has no revision 7. Its current revision is 1.");
            _display.DidNotReceive().PrintWarning(Arg.Any<string>());
        }

        [Fact]
        public async Task A_firearm_can_be_linked_shown_as_mismatched_and_unlinked()
        {
            string id        = (await _database.CreateAsync("Varmint")).Id.ToString();
            Guid   firearmId = await _database.CreateFirearmAsync("Tikka [T3x]");

            (await RunAsync(commands => commands.LinkFirearm("varmint", " tikka [t3x] ", "6x45mm", CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintSuccess("Recipe 'Varmint' is linked to firearm 'Tikka [T3x]'.");
            await RunAsync(commands => commands.Show(id, cancellationToken: CancellationToken));
            _console.Output.ShouldContain("Tikka [T3x]");
            _console.Output.ShouldNotContain("MISMATCHED");

            await _database.ChangeCartridgeAsync(firearmId, RecipeTestDatabase.TwoTwoThree.Id);
            await _database.WriteFirearmAsync(writer => writer.DeactivateAsync("Tikka [T3x]", null, CancellationToken));
            await RunAsync(commands => commands.Show(id, cancellationToken: CancellationToken));
            _console.Output.ShouldContain("Tikka [T3x] (inactive) - MISMATCHED: now chambered in 223 Remington");

            (await RunAsync(commands => commands.UnlinkFirearm(id, firearmId.ToString(),
                                                               cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintSuccess("Recipe 'Varmint' is no longer linked to firearm 'Tikka [T3x]'.");
        }

        [Fact]
        public async Task Linking_by_id_links_that_firearm_even_if_another_is_named_after_the_id()
        {
            Recipe recipe = await _database.CreateAsync();
            Guid   a      = await _database.CreateFirearmAsync("A");
            await _database.CreateFirearmAsync(a.ToString());

            await RunAsync(commands => commands.LinkFirearm(recipe.Id.ToString(), a.ToString(),
                                                            cancellationToken: CancellationToken));

            (await _database.LoadAsync(recipe.Id)).FirearmIds.ShouldBe([a]);
        }

        [Fact]
        public async Task A_refused_firearm_link_is_shown_and_returned()
        {
            string id = (await _database.CreateAsync()).Id.ToString();
            await _database.CreateFirearmAsync("AR-15", RecipeTestDatabase.TwoTwoThree.Id);

            foreach (string firearm in new[] { "AR-15", "Unknown" })
            {
                (await RunAsync(commands => commands.LinkFirearm(id, firearm, cancellationToken: CancellationToken)))
                   .ShouldBe(ReturnCodes.RECIPE_FAILURE);
            }

            _display.Received(1).PrintFailure(
                "Firearm 'AR-15' is not chambered in exactly the same cartridge as the recipe.");
            _display.Received(1).PrintFailure("Firearm 'Unknown' was not found.");
        }

        [Fact]
        public async Task Failures_are_shown_and_returned()
        {
            Recipe recipe = await _database.CreateAsync();

            (await RunAsync(commands => commands.Revise(recipe.Id.ToString(), powderType: "Varget",
                                                        cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _display.Received(1).PrintFailure(Arg.Is<string>(message => message.Contains("create a variant")));

            (await RunAsync(commands => commands.Show("Unknown", cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);
            (await AddAsync("Recipe", "9mm")).ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _display.Received(1).PrintFailure("Cartridge '9mm' was not found.");
        }

        [Fact]
        public async Task Velocities_can_be_added_listed_shown_and_removed()
        {
            string id = (await _database.CreateAsync("Varmint")).Id.ToString();
            await _database.CreateFirearmAsync("Tikka [T3x]");

            (await RunAsync(commands => commands.AddPredictedVelocity(id, 2750m, "QuickLOAD", 24m, note: "Lot [12]",
                                                                      cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintSuccess("Predicted velocity 1 added to revision 1 of recipe 'Varmint'.");
            await RunAsync(commands => commands.Revise(id, chargeWeight: 24.6m, cancellationToken: CancellationToken));
            (await RunAsync(commands => commands.AddActualVelocity(
                id, 838.5m, "tikka [t3x]", date: new DateOnly(2026, 6, 1), velocityUnit: "m/s", shots: 5,
                standardDeviation: 3.1m, extremeSpread: 8m, altitude: 2150m, temperature: -5m, temperatureUnit: "C",
                humidity: 40m, cancellationToken: CancellationToken))).ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintSuccess("Actual velocity 2 added to revision 2 of recipe 'Varmint'. " +
                                              "Firearm 'Tikka [T3x]' is now linked to the recipe.");

            await RunAsync(commands => commands.Show(id, cancellationToken: CancellationToken));
            foreach (string text in new[]
                     {
                         "838.5 m/s", "2026-06-01", "Shots: 5", "Standard deviation: 3.1 m/s", "Extreme spread: 8 m/s",
                         "Altitude: 2150 ft", "Temperature: -5 °C", "Humidity: 40%", "Tikka [T3x]"
                     })
            {
                _console.Output.ShouldContain(text);
            }

            _console.Output.ShouldNotContain("2750 ft/s");

            await RunAsync(commands => commands.ListVelocities(id, cancellationToken: CancellationToken));
            _console.Output.ShouldContain("2750 ft/s");
            _console.Output.ShouldContain("QuickLOAD");
            _console.Output.ShouldContain("Lot [12]");

            (await RunAsync(commands => commands.RemoveVelocity(id, 1, cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);
            (await RunAsync(commands => commands.RemoveVelocity(id, 1, cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _display.Received(1).PrintFailure("Recipe 'Varmint' has no velocity 1.");
        }

        [Fact]
        public async Task A_deleted_or_changed_range_session_is_marked()
        {
            string id = (await _database.CreateAsync()).Id.ToString();
            await _database.CreateFirearmAsync();
            DateOnly date    = new(2026, 6, 1);
            Guid     deleted = await _database.CreateRangeSessionAsync(date);
            Guid     changed = await _database.CreateRangeSessionAsync(date);
            foreach (Guid session in new[] { deleted, changed })
            {
                (await RunAsync(commands => commands.AddActualVelocity(id, 2700m, "Tikka", rangeSession: session,
                                                                       cancellationToken: CancellationToken)))
                   .ShouldBe(ReturnCodes.SUCCESS);
            }

            await RunAsync(commands => commands.Show(id, cancellationToken: CancellationToken));
            _console.Output.ShouldContain(deleted.ToString());
            _console.Output.ShouldNotContain("DELETED");
            _console.Output.ShouldNotContain("MISMATCHED");

            await _database.WriteRangeSessionAsync(writer => writer.DeleteAsync(deleted, CancellationToken));
            await _database.WriteRangeSessionAsync(writer => writer.UpdateAsync(
                new SimpleRangeSessionModifiedFromGui(changed, changed, changed, date.AddDays(1), "Tikka", "", 5, "Tikka",
                                                      "", 5, null, null, DateTimeOffset.UtcNow), CancellationToken));

            await RunAsync(commands => commands.Show(id, cancellationToken: CancellationToken));
            _console.Output.ShouldContain("DELETED");
            _console.Output.ShouldContain("MISMATCHED");
        }

        [Fact]
        public async Task Correcting_a_revision_warns_about_its_predicted_velocities_only()
        {
            string id = (await _database.CreateAsync()).Id.ToString();
            await _database.CreateFirearmAsync();
            await AddPredictedAsync(id);
            await RunAsync(commands => commands.Revise(id, chargeWeight: 24.6m, cancellationToken: CancellationToken));
            await RunAsync(commands => commands.AddActualVelocity(id, 2700m, "Tikka", cancellationToken: CancellationToken));

            await RunAsync(commands => commands.Correct(id, chargeWeight: 24.5m, cancellationToken: CancellationToken));
            _display.DidNotReceive().PrintWarning(Arg.Any<string>());

            await AddPredictedAsync(id);
            await RunAsync(commands => commands.Correct(id, chargeWeight: 24.5m, cancellationToken: CancellationToken));
            _display.DidNotReceive().PrintWarning(Arg.Any<string>());

            await RunAsync(commands => commands.Correct(id, chargeWeight: 24.4m, cancellationToken: CancellationToken));
            _display.Received(1).PrintWarning("Recheck the predicted velocities of this revision: 3. " +
                                              "They may have been calculated from the values you corrected.");
            (await _database.LoadAsync(MlrbId.FromString(id))).Velocities.Count.ShouldBe(3);
        }

        [Fact]
        public async Task A_refused_velocity_is_shown_and_nothing_is_saved()
        {
            Recipe recipe = await _database.CreateAsync();
            string id     = recipe.Id.ToString();
            await _database.CreateFirearmAsync();

            (await RunAsync(commands => commands.AddPredictedVelocity(id, 2750m, "GRT", 24m, velocityUnit: "mph",
                                                                      cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _display.Received(1).PrintFailure("'mph' is not a unit for --velocity. Choose from: ft/s, m/s.");
            (await RunAsync(commands => commands.AddActualVelocity(id, 2750m, "Tikka", altitudeUnit: "m",
                                                                   cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _display.Received(1).PrintFailure("--altitude-unit needs a value: also give --altitude.");
            (await RunAsync(commands => commands.AddActualVelocity(id, 2750m, "Unknown",
                                                                   cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _display.Received(1).PrintFailure("Firearm 'Unknown' was not found.");

            (await _database.LoadAsync(recipe.Id)).Version.ShouldBe(recipe.Version);
            await RunAsync(commands => commands.ListVelocities(id, cancellationToken: CancellationToken));
            _display.Received(1).PrintInfo("Recipe '75gr V-MAX' has no velocities to list.");
        }

        [Fact]
        public async Task An_attachment_can_be_added_listed_saved_and_removed()
        {
            await _database.CreateMediaAssetsTableAsync();
            string    id     = (await _database.CreateAsync()).Id.ToString();
            string    folder = Directory.CreateTempSubdirectory("mlrb-").FullName;
            try
            {
                string file = Path.Combine(folder, "load [1].lod");
                await File.WriteAllTextAsync(file, "QuickLOAD", CancellationToken);

                (await RunAsync(commands => commands.AddAttachment(id, file, note: "Estimated",
                                                                   cancellationToken: CancellationToken)))
                   .ShouldBe(ReturnCodes.SUCCESS);
                _display.Received(1).PrintSuccess("Attachment 1 (load [1].lod) added to revision 1 of recipe '75gr V-MAX'.");
                (await RunAsync(commands => commands.AddAttachment(id, file, kind: "other", wholeRecipe: true,
                                                                   cancellationToken: CancellationToken)))
                   .ShouldBe(ReturnCodes.SUCCESS);
                _display.Received(1).PrintSuccess("Attachment 2 (load [1].lod) added to recipe '75gr V-MAX'.");

                await RunAsync(commands => commands.ListAttachments(id, cancellationToken: CancellationToken));
                _console.Output.ShouldContain("load [1].lod");
                _console.Output.ShouldContain("QuickLOAD file");
                _console.Output.ShouldContain("Whole recipe");
                _console.Output.ShouldContain("9 bytes");
                _console.Output.ShouldContain("Estimated");

                (await RunAsync(commands => commands.SaveAttachment(id, 1, folder, cancellationToken: CancellationToken)))
                   .ShouldBe(ReturnCodes.RECIPE_FAILURE);
                _display.Received(1).PrintFailure($"{file} already exists. Choose another --output.");
                string copy = Path.Combine(folder, "copy.lod");
                (await RunAsync(commands => commands.SaveAttachment(id, 1, copy, cancellationToken: CancellationToken)))
                   .ShouldBe(ReturnCodes.SUCCESS);
                (await File.ReadAllTextAsync(copy, CancellationToken)).ShouldBe("QuickLOAD");

                (await RunAsync(commands => commands.RemoveAttachment(id, 2, cancellationToken: CancellationToken)))
                   .ShouldBe(ReturnCodes.SUCCESS);
                (await _database.LoadAsync(MlrbId.FromString(id))).Attachments.ShouldHaveSingleItem().Number.ShouldBe(1);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public async Task A_refused_attachment_says_why()
        {
            Recipe recipe = await _database.CreateAsync();
            string id     = recipe.Id.ToString();
            string file   = Path.GetTempFileName();
            try
            {
                await RefuseAsync(commands => commands.AddAttachment(id, file, cancellationToken: CancellationToken),
                                  "The file is empty.");
                await File.WriteAllTextAsync(file, "text", CancellationToken);
                await RefuseAsync(commands => commands.AddAttachment(id, file, kind: "photo",
                                                                     cancellationToken: CancellationToken),
                                  "'photo' is not a kind of attachment. Choose from: group-image, quickload, grt, shotview, other.");
                await RefuseAsync(commands => commands.AddAttachment(id, file, revision: 1, wholeRecipe: true,
                                                                     cancellationToken: CancellationToken),
                                  "Give either --revision or --whole-recipe, not both.");
            }
            finally
            {
                File.Delete(file);
            }

            await RefuseAsync(commands => commands.AddAttachment(id, file, cancellationToken: CancellationToken),
                              $"File '{file}' was not found.");
            (await _database.LoadAsync(recipe.Id)).Version.ShouldBe(recipe.Version);

            async Task RefuseAsync(Func<RecipeCommands, Task<int>> run, string message)
            {
                (await RunAsync(run)).ShouldBe(ReturnCodes.RECIPE_FAILURE);
                _display.Received(1).PrintFailure(message);
            }
        }

        Task<int> AddPredictedAsync(string id) =>
            RunAsync(commands => commands.AddPredictedVelocity(id, 2750m, "GRT", 24m, cancellationToken: CancellationToken));

        Task<int> AddAsync(string name, string cartridge = "6x45mm") =>
            RunAsync(commands => commands.Add(name, cartridge, "Hornady", "V-MAX", 75m, "IMR", "8208 XBR", 24.3m, "CCI",
                                              "BR-4", coal: 2.260m, cancellationToken: CancellationToken));

        Task<int> RunAsync(Func<RecipeCommands, Task<int>> run) =>
            _database.ReadAsync(reader => _database.WriteAsync(
                writer => run(new RecipeCommands(Substitute.For<ILogger>(), _display, reader, writer))));
    }
}
