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
                id, "tikka [t3x]", 838.5m, date: new DateOnly(2026, 6, 1), velocityUnit: "m/s", shots: 5,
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
                (await RunAsync(commands => commands.AddActualVelocity(id, "Tikka", 2700m, rangeSession: session,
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
            await RunAsync(commands => commands.AddActualVelocity(id, "Tikka", 2700m, cancellationToken: CancellationToken));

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
            (await RunAsync(commands => commands.AddActualVelocity(id, "Tikka", 2750m, altitudeUnit: "m",
                                                                   cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _display.Received(1).PrintFailure("--altitude-unit needs a value: also give --altitude.");
            (await RunAsync(commands => commands.AddActualVelocity(id, "Unknown", 2750m,
                                                                   cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _display.Received(1).PrintFailure("Firearm 'Unknown' was not found.");

            (await _database.LoadAsync(recipe.Id)).Version.ShouldBe(recipe.Version);
            await RunAsync(commands => commands.ListVelocities(id, cancellationToken: CancellationToken));
            _display.Received(1).PrintInfo("Recipe '75gr V-MAX' has no velocities to list.");
        }

        [Fact]
        public async Task A_predicted_velocity_is_read_from_an_attachment_and_saved_only_on_request()
        {
            Recipe recipe = await CreateWithAttachmentAsync(SampleFiles.QuickLoadReport);
            string id     = recipe.Id.ToString();

            (await RunAsync(commands => commands.AddPredictedVelocity(id, attachment: 1, cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);
            _console.Output.ShouldContain("2819 ft/s");
            _console.Output.ShouldContain("25.5 gr");
            _console.Output.ShouldContain("24.3 gr");
            _display.Received(1).PrintWarning("The file doesn't match revision 1 of the recipe. Check that it is the right " +
                                              "file and revision.");
            _display.Received(1).PrintInfo("Nothing was saved. Check the values, and then add --yes to save the velocity.");
            (await _database.LoadAsync(recipe.Id)).Version.ShouldBe(recipe.Version);

            // The attachment belongs to revision 1, so the velocity does too.
            await RunAsync(commands => commands.Revise(id, chargeWeight: 24.6m, cancellationToken: CancellationToken));
            (await RunAsync(commands => commands.AddPredictedVelocity(id, barrelLength: 22m, attachment: 1, yes: true,
                                                                      cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintSuccess("Predicted velocity 1 added to revision 1 of recipe '75gr V-MAX'.");
            (await _database.LoadAsync(recipe.Id)).Velocities.ShouldHaveSingleItem().Predicted.ShouldBe(
                new PredictedVelocity(new(2819m, VelocityUnit.FeetPerSecond), "QuickLOAD", new(22m, LengthUnit.Inch))
                {
                    AttachmentNumber = 1
                });

            await RunAsync(commands => commands.AddPredictedVelocity(id, attachment: 1, cancellationToken: CancellationToken));
            _display.Received(1).PrintWarning("This attachment was already used for these velocities: 1.");
            await RunAsync(commands => commands.ListVelocities(id, cancellationToken: CancellationToken));
            _console.Output.ShouldContain("Read from: attachment 1 (6x45-75Hornady-8208XBR.lod)");
        }

        [Fact]
        public async Task An_actual_velocity_is_read_from_an_attachment()
        {
            Recipe recipe = await CreateWithAttachmentAsync(SampleFiles.ShotView);
            string id     = recipe.Id.ToString();
            Guid firearm  = await _database.CreateFirearmAsync();

            (await RunAsync(commands => commands.AddActualVelocity(id, "Tikka", attachment: 1, yes: true,
                                                                   cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);

            (await _database.LoadAsync(recipe.Id)).Velocities.ShouldHaveSingleItem().Actual.ShouldBe(
                new ActualVelocity(new(1370.6m, VelocityUnit.FeetPerSecond), firearm)
                {
                    ShotDate = new DateOnly(2026, 7, 5), ShotCount = 9, StandardDeviation = 18.6m, ExtremeSpread = 69.8m,
                    Note = "CZ457 - Patched on MQT with a 218. Had mag problems and only fired 38 / 40 rounds",
                    AttachmentNumber = 1
                });
            _console.Output.ShouldContain("36 gr");
            _console.Output.ShouldContain("18.6 ft/s");

            await RunAsync(commands => commands.RemoveAttachment(id, 1, cancellationToken: CancellationToken));
            await RunAsync(commands => commands.ListVelocities(id, cancellationToken: CancellationToken));
            _console.Output.ShouldContain("Read from: attachment 1, which was removed");
        }

        [Fact]
        public async Task A_velocity_that_an_attachment_does_not_have_must_be_given()
        {
            Recipe recipe = await CreateWithAttachmentAsync(SampleFiles.GrtLoad, SampleFiles.ShotView, "notes.txt");
            string id     = recipe.Id.ToString();
            await _database.CreateFirearmAsync();

            await RefuseAsync(commands => commands.AddPredictedVelocity(id, attachment: 1, yes: true,
                                                                        cancellationToken: CancellationToken),
                              "The file has no value for --velocity, so give it yourself.");
            await RefuseAsync(commands => commands.AddPredictedVelocity(id, attachment: 2, yes: true,
                                                                        cancellationToken: CancellationToken),
                              "Attachment 2 has measured velocities. Use velocity-add-actual.");
            await RefuseAsync(commands => commands.AddActualVelocity(id, "Tikka", attachment: 1, yes: true,
                                                                     cancellationToken: CancellationToken),
                              "Attachment 1 has no measured velocities. Use velocity-add-predicted.");
            await RefuseAsync(commands => commands.AddActualVelocity(id, "Tikka", 838m, velocityUnit: "m/s", attachment: 2,
                                                                     yes: true, cancellationToken: CancellationToken),
                              "The file uses another --velocity-unit. Also give --standard-deviation and --extreme-spread in " +
                              "the new unit.");
            await RefuseAsync(commands => commands.AddPredictedVelocity(id, attachment: 3, yes: true,
                                                                        cancellationToken: CancellationToken),
                              "'notes.txt' is not a QuickLOAD, Gordon's Reloading Tool, or ShotView file.");
            await RefuseAsync(commands => commands.AddPredictedVelocity(id, attachment: 9, yes: true,
                                                                        cancellationToken: CancellationToken),
                              "Recipe '75gr V-MAX' has no attachment 9.");
            await RefuseAsync(commands => commands.AddPredictedVelocity(id, source: "GRT", barrelLength: 24m,
                                                                        cancellationToken: CancellationToken),
                              "--velocity is required, unless you give an --attachment that has it.");
            (await _database.LoadAsync(recipe.Id)).Version.ShouldBe(recipe.Version);

            (await RunAsync(commands => commands.AddPredictedVelocity(id, 2700m, attachment: 1, yes: true,
                                                                      cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);
            (await _database.LoadAsync(recipe.Id)).Velocities.ShouldHaveSingleItem().Predicted.ShouldBe(
                new PredictedVelocity(new(2700m, VelocityUnit.FeetPerSecond), "Gordon's Reloading Tool",
                                      new(20m, LengthUnit.Inch)) { AttachmentNumber = 1 });

            async Task RefuseAsync(Func<RecipeCommands, Task<int>> run, string message)
            {
                _display.ClearReceivedCalls();
                (await RunAsync(run)).ShouldBe(ReturnCodes.RECIPE_FAILURE);
                _display.Received(1).PrintFailure(message);
                _display.Received(1).PrintFailure(Arg.Any<string>());
            }
        }

        [Fact]
        public async Task A_recipe_is_read_from_a_file_and_saved_with_it_only_on_request()
        {
            await PrepareForFilesAsync();

            (await AddFromFileAsync("From file", SampleFiles.QuickLoadReport, primerMake: "CCI", primerType: "BR-4"))
               .ShouldBe(ReturnCodes.SUCCESS);
            _console.Output.ShouldContain("Projectile: Hornady V-MAX 22420 75 gr");
            _console.Output.ShouldContain("Powder: IMR 8208 XBR");
            _console.Output.ShouldContain("Predicted velocity: 2819 ft/s (QuickLOAD, 20 in barrel)");
            _display.Received(1).PrintInfo("Nothing was saved. Check the values, and then add --yes to save the recipe.");
            _display.DidNotReceive().PrintWarning(Arg.Any<string>());
            (await ListAsync()).ShouldBeEmpty();

            (await AddFromFileAsync("From file", SampleFiles.QuickLoadReport, primerMake: "CCI", primerType: "BR-4", yes: true))
               .ShouldBe(ReturnCodes.SUCCESS);
            Recipe recipe = (await ListAsync()).ShouldHaveSingleItem();
            recipe.CartridgeId.ShouldBe(RecipeTestDatabase.SixByFortyFive.Id);
            recipe.CurrentRevision.Values.Details.ShouldBe(new RecipeDetails(new(25.5m, WeightUnit.Grain))
            {
                Coal = new(2.26m, LengthUnit.Inch), ProjectileLength = new(0.935m, LengthUnit.Inch),
                CaseCapacity = new(31.5m, CaseCapacityUnit.GrainsOfWater), CaseLength = new(1.759m, LengthUnit.Inch)
            });
            RecipeAttachment attachment = recipe.Attachments.ShouldHaveSingleItem();
            (attachment.Number, attachment.RevisionNumber, attachment.Kind, attachment.FileName)
               .ShouldBe((1, 1, RecipeAttachmentKind.QuickLoad, SampleFiles.QuickLoadReport));
            RecipeVelocity velocity = recipe.Velocities.ShouldHaveSingleItem();
            (velocity.RevisionNumber, velocity.AttachmentNumber).ShouldBe((1, 1));
            velocity.Predicted!.Velocity.ShouldBe(new(2819m, VelocityUnit.FeetPerSecond));
        }

        [Fact]
        public async Task Typed_options_replace_what_is_in_the_file()
        {
            await PrepareForFilesAsync();

            (await RunAsync(commands => commands.Add(
                "Lighter", "223 Remington", chargeWeight: 25m, primerMake: "CCI", primerType: "BR-4",
                file: SampleFiles.Path(SampleFiles.QuickLoadReport), yes: true, cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);

            Recipe recipe = (await ListAsync()).ShouldHaveSingleItem();
            recipe.CartridgeId.ShouldBe(RecipeTestDatabase.TwoTwoThree.Id);
            recipe.CurrentRevision.Values.Details.ChargeWeight.ShouldBe(new(25m, WeightUnit.Grain));
            _display.Received(1).PrintWarning("The recipe won't have the same values as the file.");
            _display.Received(1).PrintWarning("The predicted velocity was calculated for the values in the file. To leave it " +
                                              "out, add --no-velocity.");
            _display.DidNotReceive().PrintWarning(Arg.Is<string>(message => message.Contains("unsafe")));
            _console.Output.ShouldContain("6 x 45 (6-223)");

            await RunAsync(commands => commands.Add(
                "Other powder", powderType: "4895", primerMake: "CCI", primerType: "BR-4",
                file: SampleFiles.Path(SampleFiles.QuickLoadReport), cancellationToken: CancellationToken));
            _display.Received(1).PrintWarning("The charge weight of 25.5 gr is for a different powder. It may be unsafe for " +
                                              "this recipe.");
        }

        [Fact]
        public async Task A_recipe_from_a_file_without_a_velocity_can_be_given_one()
        {
            await PrepareForFilesAsync();

            (await AddFromFileAsync("None", SampleFiles.GrtLoad, primerMake: "CCI", primerType: "BR-4", yes: true))
               .ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintInfo("The file has no predicted velocity. To record one, add --predicted-velocity.");
            (await AddFromFileAsync("Typed", SampleFiles.GrtLoad, primerMake: "CCI", primerType: "BR-4", yes: true,
                                    predictedVelocity: 2700m)).ShouldBe(ReturnCodes.SUCCESS);
            (await AddFromFileAsync("Left out", SampleFiles.QuickLoadReport, primerMake: "CCI", primerType: "BR-4", yes: true,
                                    noVelocity: true)).ShouldBe(ReturnCodes.SUCCESS);

            IReadOnlyList<Recipe> recipes = await ListAsync();
            recipes.Single(recipe => recipe.Name == "None").Velocities.ShouldBeEmpty();
            recipes.Single(recipe => recipe.Name == "Left out").Velocities.ShouldBeEmpty();
            recipes.Single(recipe => recipe.Name == "Typed").Velocities.ShouldHaveSingleItem().Predicted.ShouldBe(
                new PredictedVelocity(new(2700m, VelocityUnit.FeetPerSecond), "Gordon's Reloading Tool",
                                      new(20m, LengthUnit.Inch)) { AttachmentNumber = 1 });
        }

        [Fact]
        public async Task A_recipe_that_can_not_be_made_from_a_file_is_refused()
        {
            await PrepareForFilesAsync();

            (await AddFromFileAsync("No primer", SampleFiles.QuickLoadReport, yes: true)).ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _display.Received(1).PrintFailure("A primer make is required.");
            _display.Received(1).PrintFailure("A primer type is required.");
            (await AddFromFileAsync("Shots", SampleFiles.ShotView, yes: true)).ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _display.Received(1).PrintFailure($"'{SampleFiles.ShotView}' has measured velocities, not a load. Attach it to a " +
                                              "recipe, and then use velocity-add-actual.");
            (await AddFromFileAsync("Unknown cartridge", "195grInterlock-OBT.grtload", primerMake: "CCI", primerType: "200",
                                    yes: true)).ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _display.Received(1).PrintWarning("The file's cartridge, '8 x 57 IS (8 x 57 JS)', doesn't match exactly one " +
                                              "cartridge in the catalog. Check it yourself.");
            _display.Received(1).PrintFailure("A cartridge is required.");

            (await ListAsync()).ShouldBeEmpty();
        }

        [Fact]
        public async Task A_predicted_velocity_can_be_typed_with_a_recipe_or_revision()
        {
            (await RunAsync(commands => commands.Add(
                "Typed", "6x45mm", "Hornady", "V-MAX", 75m, "IMR", "8208 XBR", 24.3m, "CCI", "BR-4", predictedVelocity: 2750m,
                velocitySource: "QuickLOAD", barrelLength: 24m, cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);
            Recipe recipe = (await ListAsync()).ShouldHaveSingleItem();
            string id     = recipe.Id.ToString();
            recipe.Velocities.ShouldHaveSingleItem().AttachmentNumber.ShouldBeNull();

            (await RunAsync(commands => commands.Revise(id, chargeWeight: 24.6m, predictedVelocity: 2780m,
                                                        cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _display.Received(1).PrintFailure("--velocity-source is required for a predicted velocity.");
            _display.Received(1).PrintFailure("--barrel-length is required for a predicted velocity.");
            (await RunAsync(commands => commands.Revise(id, chargeWeight: 24.6m, barrelLength: 24m,
                                                        cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _display.Received(1).PrintFailure("--predicted-velocity is required if you give its source or barrel length.");
            (await _database.LoadAsync(recipe.Id)).Revisions.Count.ShouldBe(1);

            (await RunAsync(commands => commands.Revise(id, chargeWeight: 24.6m, predictedVelocity: 850m,
                                                        predictedVelocityUnit: "m/s", velocitySource: "GRT", barrelLength: 24m,
                                                        cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);
            (await _database.LoadAsync(recipe.Id)).Velocities[1].RevisionNumber.ShouldBe(2);
        }

        [Fact]
        public async Task A_revision_is_read_from_an_attachment_and_keeps_the_products()
        {
            Recipe recipe = await CreateWithAttachmentAsync(SampleFiles.QuickLoadInput, SampleFiles.QuickLoadReport,
                                                            SampleFiles.ShotView);
            string id = recipe.Id.ToString();

            // This file has another projectile, so its charge weight is refused even with --yes.
            (await RunAsync(commands => commands.Revise(id, attachment: 1, yes: true, cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _console.Output.ShouldContain("Charge weight: 24.3 gr → 23.03 gr");
            _display.Received(1).PrintFailure("The charge weight of 23.03 gr is for a different projectile, projectile weight, " +
                                              "primer. It may be unsafe for this recipe. Give the --charge-weight yourself.");
            (await _database.LoadAsync(recipe.Id)).Version.ShouldBe(recipe.Version);
            _display.ClearReceivedCalls();

            (await RunAsync(commands => commands.Revise(id, chargeWeight: 24.3m, attachment: 1,
                                                        cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);
            _console.Output.ShouldContain("Case make: none → Federal");
            _console.Output.ShouldContain("Hornady V-MAX 75 gr");
            _display.Received(1).PrintWarning(Arg.Is<string>(message => message.Contains("create a variant instead")));
            _display.Received(1).PrintInfo("Nothing was saved. Check the values, and then add --yes to save the revision.");
            (await _database.LoadAsync(recipe.Id)).Version.ShouldBe(recipe.Version);

            (await RunAsync(commands => commands.Revise(id, attachment: 3, yes: true, cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);

            (await RunAsync(commands => commands.Revise(id, reason: "Faster", coal: 2.25m, clear: ["case-length"],
                                                        attachment: 2, yes: true, cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintSuccess("Recipe '75gr V-MAX' is saved at revision 2.");
            Recipe revised = await _database.LoadAsync(recipe.Id);
            revised.CurrentRevision.Values.Components.ShouldBe(RecipeTestDatabase.Values.Components);
            revised.CurrentRevision.Values.Details.ShouldBe(new RecipeDetails(new(25.5m, WeightUnit.Grain))
            {
                Coal = new(2.25m, LengthUnit.Inch), ProjectileLength = new(0.935m, LengthUnit.Inch),
                CaseCapacity = new(31.5m, CaseCapacityUnit.GrainsOfWater)
            });
            RecipeVelocity velocity = revised.Velocities.ShouldHaveSingleItem();
            (velocity.RevisionNumber, velocity.AttachmentNumber).ShouldBe((2, 2));
        }

        [Fact]
        public async Task A_file_with_the_same_load_makes_no_revision()
        {
            Recipe recipe = await CreateWithAttachmentAsync(SampleFiles.QuickLoadReport);
            string id     = recipe.Id.ToString();
            await RunAsync(commands => commands.Revise(id, attachment: 1, noVelocity: true, yes: true,
                                                       cancellationToken: CancellationToken));
            int version = (await _database.LoadAsync(recipe.Id)).Version;
            _display.ClearReceivedCalls();

            (await RunAsync(commands => commands.Revise(id, attachment: 1, noVelocity: true,
                                                        cancellationToken: CancellationToken))).ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintSuccess("There was nothing to change, so nothing was saved.");
            (await RunAsync(commands => commands.Revise(id, attachment: 1, yes: true, cancellationToken: CancellationToken)))
               .ShouldBe(ReturnCodes.RECIPE_FAILURE);
            _display.Received(1).PrintFailure("The load is the same as revision 2, so there is no new revision for the " +
                                              "velocity. Add the velocity to revision 2 instead.");
            (await _database.LoadAsync(recipe.Id)).Version.ShouldBe(version);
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

        /// <summary>
        ///     Creates a recipe with sample files attached to its revision. A file that isn't a sample has only some text.
        /// </summary>
        async Task<Recipe> CreateWithAttachmentAsync(params string[] fileNames)
        {
            await _database.CreateMediaAssetsTableAsync();
            Recipe recipe = await _database.CreateAsync();
            NewRecipeAttachment[] files = fileNames.Select(fileName => new NewRecipeAttachment(
                                                               fileName, RecipeAttachmentKind.Other,
                                                               fileName == "notes.txt"
                                                                   ? "text"u8.ToArray()
                                                                   : SampleFiles.Read(fileName))).ToArray();
            (await _database.WriteAsync(writer => writer.AddAttachmentsAsync(recipe.Id, recipe.Version, files, 1,
                                                                             CancellationToken))).IsSuccess.ShouldBeTrue();
            return await _database.LoadAsync(recipe.Id);
        }

        /// <summary>
        ///     Gives the catalog a name that the sample files use, and creates the table for attached files.
        /// </summary>
        async Task PrepareForFilesAsync()
        {
            await _database.CreateMediaAssetsTableAsync();
            _database.Cartridges[0] = RecipeTestDatabase.SixByFortyFive with { CommonName = "6x45" };
        }

        Task<int> AddFromFileAsync(string name, string fileName, string? primerMake = null, string? primerType = null,
                                   bool yes = false, decimal? predictedVelocity = null, bool noVelocity = false) =>
            RunAsync(commands => commands.Add(name, primerMake: primerMake, primerType: primerType,
                                              predictedVelocity: predictedVelocity, noVelocity: noVelocity,
                                              file: SampleFiles.Path(fileName), yes: yes, cancellationToken: CancellationToken));

        async Task<IReadOnlyList<Recipe>> ListAsync() =>
            (await _database.ReadAsync(reader => reader.ListAsync(true, CancellationToken))).Value
           .Select(item => item.Recipe).ToArray();

        Task<int> AddPredictedAsync(string id) =>
            RunAsync(commands => commands.AddPredictedVelocity(id, 2750m, "GRT", 24m, cancellationToken: CancellationToken));

        Task<int> AddAsync(string name, string cartridge = "6x45mm") =>
            RunAsync(commands => commands.Add(name, cartridge, "Hornady", "V-MAX", 75m, "IMR", "8208 XBR", 24.3m, "CCI",
                                              "BR-4", coal: 2.260m, cancellationToken: CancellationToken));

        Task<int> RunAsync(Func<RecipeCommands, Task<int>> run) =>
            _database.ReadAsync(reader => _database.WriteAsync(
                writer => run(new RecipeCommands(Substitute.For<ILogger>(), _display, reader, writer,
                                                 RecipeTestDatabase.LoadDataReader))));
    }
}
