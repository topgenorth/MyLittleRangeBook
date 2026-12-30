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
