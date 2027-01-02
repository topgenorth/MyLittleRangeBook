using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.Recipes;
using MyLittleRangeBook.Tests.Recipes;
using NSubstitute;
using Shouldly;

namespace MyLittleRangeBook.GUI.Tests
{
    /// <summary>
    ///     Drives the recipe screen through its view, with recipes from a real database.
    /// </summary>
    public sealed class RecipesViewTests : TestBase, IAsyncLifetime
    {
        readonly RecipeTestDatabase _database = new();
        readonly FluentTheme        _theme    = new();
        readonly Window             _window   = new() { Width = 1000, Height = 800 };
        RecipesViewModel            _viewModel = null!;

        static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

        public ValueTask InitializeAsync() => ValueTask.CompletedTask;

        public async ValueTask DisposeAsync() => await _database.DisposeAsync();

        [AvaloniaFact]
        public Task Recipes_are_listed_by_cartridge_and_then_name() => RunAsync(async () =>
        {
            await _database.CreateAsync("Varmint");
            await _database.CreateAsync("match");
            await _database.CreateAsync("Zero", RecipeTestDatabase.TwoTwoThree.Id);
            await ArchiveAsync(await _database.CreateAsync("Old"));

            await OpenAsync();

            Rows().ShouldBe(["[223 Remington]", "Zero", "[6x45mm]", "match", "Varmint"]);
            Texts().ShouldContain("Hornady V-MAX 75 gr");
            Texts().ShouldContain("IMR 8208 XBR, 24.3 gr");
            Texts().ShouldContain("Rev. 1");

            Find<CheckBox>().IsChecked = true;
            Rows().ShouldBe(["[223 Remington]", "Zero", "[6x45mm]", "match", "Old", "Varmint"]);
        });

        [AvaloniaFact]
        public Task Search_and_cartridge_narrow_the_list_together() => RunAsync(async () =>
        {
            await _database.CreateAsync("Varmint");
            await _database.CreateAsync("Match");
            await _database.CreateAsync("Varmint", RecipeTestDatabase.TwoTwoThree.Id);
            await OpenAsync();
            TextBox search = Find<TextBox>("SearchBox");

            foreach (string text in new[] { "varmint", "VARM v-max", "ccI br-4 varmint", " 8208  varmint " })
            {
                search.Text = text;
                Rows().ShouldBe(["[223 Remington]", "Varmint", "[6x45mm]", "Varmint"], text);
            }

            ComboBox cartridges = Find<ComboBox>("CartridgeBox");
            cartridges.Items.Cast<RecipeCartridgeFilter>().Select(cartridge => cartridge.Name)
                      .ShouldBe(["All cartridges", "223 Remington", "6x45mm"]);
            cartridges.SelectedIndex = 2;
            Rows().ShouldBe(["[6x45mm]", "Varmint"]);

            await _viewModel.RefreshCommand.ExecuteAsync(null);
            Rows().ShouldBe(["[6x45mm]", "Varmint"]);

            search.Text = "subsonic";
            Rows().ShouldBeEmpty();
            Texts().ShouldContain("No recipes match.");
        });

        [AvaloniaFact]
        public Task An_empty_database_says_that_there_are_no_recipes() => RunAsync(async () =>
        {
            await OpenAsync();

            Texts().ShouldContain("There are no recipes yet.");
            Texts().ShouldContain("Select a recipe to see it here.");
        });

        [AvaloniaFact]
        public Task The_selected_recipe_shows_everything_recorded_about_it() => RunAsync(async () =>
        {
            Recipe parent = await _database.CreateAsync("Parent");
            RecipeValues values = RecipeTestDatabase.Values with
            {
                Components = RecipeTestDatabase.Values.Components with { Primer = new PrimerProduct("CCI", "400") }
            };
            (await _database.WriteAsync(writer => writer.CreateVariantAsync(
                parent.Id, parent.Version, 1, "Child", values, "Seated long", CancellationToken))).IsSuccess.ShouldBeTrue();
            Recipe child = await FindAsync("Child");
            Guid   tikka = await _database.CreateFirearmAsync();
            Guid   other = await _database.CreateFirearmAsync("Other");
            await ChangeAsync(writer => writer.LinkFirearmAsync(child.Id, child.Version, other, CancellationToken));
            await _database.ChangeCartridgeAsync(other, RecipeTestDatabase.TwoTwoThree.Id);
            Guid session = await _database.CreateRangeSessionAsync(new DateOnly(2026, 6, 1));
            child = await FindAsync("Child");
            await ChangeAsync(writer => writer.AddActualVelocityAsync(
                child.Id, child.Version,
                new ActualVelocity(new(2700m, VelocityUnit.FeetPerSecond), tikka) { RangeSessionId = session, ShotCount = 5 },
                cancellationToken: CancellationToken));
            await _database.WriteRangeSessionAsync(writer => writer.DeleteAsync(session, CancellationToken));

            await OpenAsync();
            await SelectAsync("Child");

            string[] texts = Texts();
            foreach (string text in new[]
                     {
                         "Child", "Variant of Parent, revision 1", "CCI 400", "2.260 in", "Actual", "2700 ft/s",
                         "2026-06-01", "Firearm: Tikka", "Shots: 5", $"Range session: {session} - DELETED", "Tikka",
                         "Other - MISMATCHED: now chambered in 223 Remington", "Seated long", $"ID: {child.Id}"
                     })
            {
                texts.ShouldContain(text);
            }

            await SelectAsync("Parent");
            Texts().ShouldContain("Child, from revision 1");
            Texts().ShouldContain("This revision has no velocities.");
            Texts().ShouldNotContain("Seated long");
        });

        [AvaloniaFact]
        public Task An_older_revision_shows_its_own_values_changes_and_velocities() => RunAsync(async () =>
        {
            Recipe recipe = await _database.CreateAsync("Varmint");
            await ChangeAsync(writer => writer.AddPredictedVelocityAsync(
                recipe.Id, recipe.Version,
                new PredictedVelocity(new(2750m, VelocityUnit.FeetPerSecond), "QuickLOAD", new(24m, LengthUnit.Inch)),
                cancellationToken: CancellationToken));
            await ReviseAsync(new(new(24.6m, WeightUnit.Grain)) { Headstamp = "LC" }, "Ladder test");

            await OpenAsync();
            await SelectAsync("Varmint");

            Texts().ShouldContain("Reason: Ladder test");
            Values().ShouldContain("Charge weight: 24.6 gr, was 24.3 gr");
            Values().ShouldContain("COAL: none, was 2.260 in");
            Values().ShouldContain("Headstamp: LC, was none");
            Values().ShouldContain("Powder: IMR 8208 XBR, ");
            Texts().ShouldNotContain("2750 ft/s");

            ComboBox revisions = Find<ComboBox>("RevisionBox");
            revisions.SelectedIndex.ShouldBe(0);
            revisions.SelectedIndex = 1;
            Values().ShouldContain("Charge weight: 24.3 gr, ");
            Values().ShouldContain("COAL: 2.260 in, ");
            Texts().ShouldContain("2750 ft/s");

            // A refresh stays on an older revision, but follows the current one.
            await _viewModel.RefreshCommand.ExecuteAsync(null);
            _viewModel.Details!.SelectedRevision!.Number.ShouldBe(1);
            Find<ComboBox>("RevisionBox").SelectedIndex = 0;
            await ReviseAsync(new(new(24.9m, WeightUnit.Grain)));
            await _viewModel.RefreshCommand.ExecuteAsync(null);
            _viewModel.Details.SelectedRevision!.Number.ShouldBe(3);
            Texts().ShouldContain("Rev. 3");
        });

        [AvaloniaFact]
        public Task Opening_the_screen_again_reloads_it_and_keeps_the_selection() => RunAsync(async () =>
        {
            await _database.CreateAsync("Varmint");
            await OpenAsync();
            await SelectAsync("Varmint");

            _window.Content = null;
            Dispatcher.UIThread.RunJobs();
            await _database.CreateAsync("Match");
            await ShowAsync();

            Rows().ShouldBe(["[6x45mm]", "Match", "Varmint"]);
            _viewModel.Details?.Name.ShouldBe("Varmint");
            Find<ListBox>("RecipeList").SelectedItem.ShouldBeOfType<RecipeRow>().Name.ShouldBe("Varmint");
        });

        [AvaloniaFact]
        public Task A_recipe_that_the_search_hides_is_no_longer_shown() => RunAsync(async () =>
        {
            await _database.CreateAsync("Varmint");
            await _database.CreateAsync("Match");
            await OpenAsync();
            await SelectAsync("Varmint");

            _viewModel.FilterString = "var";
            await _viewModel.DetailsTask;
            _viewModel.Details?.Name.ShouldBe("Varmint");

            _viewModel.FilterString = "match";
            await _viewModel.DetailsTask;
            _viewModel.Details.ShouldBeNull();
        });

        [AvaloniaFact]
        public Task A_narrow_window_shows_the_list_or_the_recipe() => RunAsync(async () =>
        {
            await _database.CreateAsync("Varmint");
            _window.Width = 500;
            await OpenAsync();
            Find<ListBox>("RecipeList").IsEffectivelyVisible.ShouldBeTrue();
            Find<DockPanel>("DetailsPane").IsEffectivelyVisible.ShouldBeFalse();

            await SelectAsync("Varmint");
            Find<ListBox>("RecipeList").IsEffectivelyVisible.ShouldBeFalse();
            DockPanel details = Find<DockPanel>("DetailsPane");
            details.IsEffectivelyVisible.ShouldBeTrue();
            details.Bounds.Width.ShouldBe(500);

            Find<Button>("BackButton").Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Find<ListBox>("RecipeList").IsEffectivelyVisible.ShouldBeTrue();
            _viewModel.Details.ShouldBeNull();
        });

        [AvaloniaFact]
        public Task A_failed_load_is_reported() => RunAsync(async () =>
        {
            IRecipeReader reader = Substitute.For<IRecipeReader>();
            reader.ListAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                  .Returns(Result.Fail<IReadOnlyList<RecipeWithCartridge>>("Database is locked."));
            await using ServiceProvider services = new ServiceCollection().AddSingleton(reader).BuildServiceProvider();

            await OpenAsync(services.GetRequiredService<IServiceScopeFactory>());

            Texts().ShouldContain("The recipes could not be loaded. Database is locked.");
            Texts().ShouldNotContain("There are no recipes yet.");
        });

        async Task RunAsync(Func<Task> test)
        {
            Application.Current!.Styles.Add(_theme);
            try
            {
                await test();
            }
            finally
            {
                _window.Close();
                Application.Current.Styles.Remove(_theme);
            }
        }

        Task OpenAsync(IServiceScopeFactory? scopes = null)
        {
            _viewModel = new RecipesViewModel(scopes ?? _database.Scopes);
            _window.Show();
            return ShowAsync();
        }

        async Task ShowAsync()
        {
            _window.Content = new RecipesView { DataContext = _viewModel };
            Dispatcher.UIThread.RunJobs();
            await (_viewModel.RefreshCommand.ExecutionTask ?? Task.CompletedTask);
            Dispatcher.UIThread.RunJobs();
        }

        async Task SelectAsync(string name)
        {
            ListBox list = Find<ListBox>("RecipeList");
            list.SelectedItem = list.Items.OfType<RecipeRow>().Single(row => row.Name == name);
            await _viewModel.DetailsTask;
            Dispatcher.UIThread.RunJobs();
        }

        async Task<Recipe> FindAsync(string name)
        {
            Result<RecipeWithCartridge> found = await _database.ReadAsync(reader => reader.FindAsync(
                name, RecipeTestDatabase.SixByFortyFive.Name, CancellationToken));
            found.IsSuccess.ShouldBeTrue();
            return found.Value.Recipe;
        }

        async Task ReviseAsync(RecipeDetails details, string? reason = null)
        {
            Recipe recipe = await FindAsync("Varmint");
            await ChangeAsync(writer => writer.ReviseAsync(
                recipe.Id, recipe.Version, RecipeTestDatabase.Values with { Details = details }, reason, CancellationToken));
        }

        Task ArchiveAsync(Recipe recipe) =>
            ChangeAsync(writer => writer.ArchiveAsync(recipe.Id, recipe.Version, CancellationToken));

        async Task ChangeAsync(Func<IRecipeEventWriter, Task<Result<RecipeChange>>> change)
        {
            Result<RecipeChange> result = await _database.WriteAsync(change);
            result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors));
        }

        T Find<T>(string? name = null) where T : Control
        {
            Dispatcher.UIThread.RunJobs();
            return _window.GetVisualDescendants().OfType<T>()
                          .Single(control => name is null
                                      ? control.GetType() == typeof(T)
                                      : control.Name == name);
        }

        /// <summary>
        ///     The names of the listed recipes, with each cartridge in brackets.
        /// </summary>
        IEnumerable<string> Rows() => Find<ListBox>("RecipeList").Items.Select(
            row => row is RecipeCartridgeRow cartridge ? $"[{cartridge.CartridgeName}]" : ((RecipeRow)row!).Name);

        IEnumerable<string> Values() => _viewModel.Details!.SelectedRevision!.Values.Select(
            value => $"{value.Label}: {value.Value}, {value.Change}");

        string[] Texts()
        {
            Dispatcher.UIThread.RunJobs();
            return _window.GetVisualDescendants().OfType<TextBlock>()
                          .Where(text => text.IsEffectivelyVisible)
                          .Select(text => text.Text ?? string.Empty)
                          .ToArray();
        }
    }
}
