using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Recipes;
using MyLittleRangeBook.Tests.Recipes;
using SharedControls.Themes;
using Shouldly;

namespace MyLittleRangeBook.GUI.Tests
{
    /// <summary>
    ///     Opens the recipe screen in a window, with recipes from a real database.
    /// </summary>
    public abstract class RecipeScreenTestBase : TestBase, IAsyncLifetime
    {
        readonly SharedControlTheme _sharedTheme = new();
        readonly FluentTheme        _theme       = new();

        private protected RecipeTestDatabase Database { get; } = new();
        protected RecipesViewModel ViewModel { get; private set; } = null!;
        protected Window Window { get; } = new() { Width = 1000, Height = 800 };

        protected static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

        public ValueTask InitializeAsync() => ValueTask.CompletedTask;

        public async ValueTask DisposeAsync() => await Database.DisposeAsync();

        protected async Task RunAsync(Func<Task> test)
        {
            Application.Current!.Styles.Add(_theme);
            Application.Current.Styles.Add(_sharedTheme);
            Window.DataTemplates.Add(new FuncDataTemplate<RecipeFormViewModel>((_, _) => new RecipeFormView()));
            try
            {
                await test();
            }
            finally
            {
                Window.Close();
                Application.Current.Styles.Remove(_sharedTheme);
                Application.Current.Styles.Remove(_theme);
            }
        }

        protected Task OpenAsync(IServiceScopeFactory? scopes = null)
        {
            ViewModel = new RecipesViewModel(scopes ?? Database.Scopes, participant => new DialogService(participant));
            Window.Show();
            return ShowAsync();
        }

        protected async Task ShowAsync()
        {
            Window.Content = new RecipesView { DataContext = ViewModel };
            Dispatcher.UIThread.RunJobs();
            await (ViewModel.RefreshCommand.ExecutionTask ?? Task.CompletedTask);
            Dispatcher.UIThread.RunJobs();
        }

        protected async Task SelectAsync(string name)
        {
            ListBox list = Find<ListBox>("RecipeList");
            list.SelectedItem = list.Items.OfType<RecipeRow>().Single(row => row.Name == name);
            await ViewModel.DetailsTask;
            Dispatcher.UIThread.RunJobs();
        }

        protected async Task<Recipe> FindAsync(string name)
        {
            Result<RecipeWithCartridge> found = await Database.ReadAsync(reader => reader.FindAsync(
                name, RecipeTestDatabase.SixByFortyFive.Name, CancellationToken));
            found.IsSuccess.ShouldBeTrue();
            return found.Value.Recipe;
        }

        protected async Task ChangeAsync(Func<IRecipeEventWriter, Task<Result<RecipeChange>>> change)
        {
            Result<RecipeChange> result = await Database.WriteAsync(change);
            result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors));
        }

        protected T Find<T>(string? name = null) where T : Control
        {
            Dispatcher.UIThread.RunJobs();
            return Window.GetVisualDescendants().OfType<T>()
                          .Single(control => name is null
                                      ? control.GetType() == typeof(T)
                                      : control.Name == name);
        }

        /// <summary>
        ///     The names of the listed recipes, with each cartridge in brackets.
        /// </summary>
        protected IEnumerable<string> Rows() => Find<ListBox>("RecipeList").Items.Select(
            row => row is RecipeCartridgeRow cartridge ? $"[{cartridge.CartridgeName}]" : ((RecipeRow)row!).Name);

        protected string[] Texts()
        {
            Dispatcher.UIThread.RunJobs();
            return Window.GetVisualDescendants().OfType<TextBlock>()
                          .Where(text => text.IsEffectivelyVisible)
                          .Select(text => text.Text ?? string.Empty)
                          .ToArray();
        }
    }
}
