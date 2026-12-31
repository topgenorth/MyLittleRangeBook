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

        Task<int> AddAsync(string name, string cartridge = "6x45mm") =>
            RunAsync(commands => commands.Add(name, cartridge, "Hornady", "V-MAX", 75m, "IMR", "8208 XBR", 24.3m, "CCI",
                                              "BR-4", coal: 2.260m, cancellationToken: CancellationToken));

        Task<int> RunAsync(Func<RecipeCommands, Task<int>> run) =>
            _database.ReadAsync(reader => _database.WriteAsync(
                writer => run(new RecipeCommands(Substitute.For<ILogger>(), _display, reader, writer))));
    }
}
