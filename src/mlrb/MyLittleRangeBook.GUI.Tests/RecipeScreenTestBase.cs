using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Recipes;
using MyLittleRangeBook.Tests.Recipes;
using SharedControls.Controls;
using SharedControls.Themes;
using NSubstitute;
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

        /// <summary>
        ///     Stands in for the system's file dialogs, which a test can't use.
        /// </summary>
        protected IRecipeFileDialogs Files { get; } = Substitute.For<IRecipeFileDialogs>();

        protected static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

        public ValueTask InitializeAsync() => ValueTask.CompletedTask;

        public async ValueTask DisposeAsync() => await Database.DisposeAsync();

        protected async Task RunAsync(Func<Task> test)
        {
            Application.Current!.Styles.Add(_theme);
            Application.Current.Styles.Add(_sharedTheme);
            // The generic FuncDataTemplate also matches null, and would put a form in each empty ComboBox.
            Window.DataTemplates.Add(new FuncDataTemplate(data => data is RecipeFormViewModel,
                                                          (_, _) => new RecipeFormView()));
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
            ViewModel = new RecipesViewModel(scopes ?? Database.Scopes, participant => new DialogService(participant), Files);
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

        protected async Task OpenFormAsync(string button)
        {
            await ClickAsync(button);
            await WaitAsync(() => Dialogs().Length == 1);
        }

        /// <summary>
        ///     Saves the form, and waits until the screen shows the result.
        /// </summary>
        protected async Task SaveAsync()
        {
            RecipeFormViewModel form = Form();
            await ClickAsync("Save");
            form.ErrorMessage.ShouldBeNull();
            await WaitAsync(() => !Dialogs().Any() && ViewModel.Details?.Recipe.Id == form.SavedRecipeId &&
                                  ViewModel.DetailsTask.IsCompleted && Commands().All(command => !command.IsRunning));
        }

        protected IEnumerable<IAsyncRelayCommand> Commands() =>
        [
            ViewModel.CreateRecipeCommand, ViewModel.ReviseCommand, ViewModel.CorrectCommand,
            ViewModel.CreateVariantCommand, ViewModel.RenameCommand, ViewModel.AddNoteCommand,
            ViewModel.LinkFirearmCommand, ViewModel.AddPredictedVelocityCommand, ViewModel.AddActualVelocityCommand,
            ViewModel.AttachFilesCommand
        ];

        /// <summary>
        ///     Clicks a button in the topmost dialog, or on the screen if there is no dialog.
        /// </summary>
        protected async Task ClickAsync(string name)
        {
            Button button = Button(name);
            button.IsEffectivelyEnabled.ShouldBeTrue($"{name} is disabled");
            button.Command!.Execute(button.CommandParameter);
            if (name is "Save" or "Reload recipe")
            {
                IAsyncRelayCommand command = (IAsyncRelayCommand)button.Command;
                await WaitAsync(() => !command.IsRunning);
            }

            Dispatcher.UIThread.RunJobs();
        }

        protected Button Button(string name)
        {
            Dispatcher.UIThread.RunJobs();
            return Top().GetVisualDescendants().OfType<Button>()
                        .Single(button => button.IsEffectivelyVisible &&
                                          (button.Content as string == name || AutomationProperties.GetName(button) == name));
        }

        /// <summary>
        ///     The buttons for the selected recipe that can be used.
        /// </summary>
        protected IEnumerable<string> Buttons() =>
            Find<WrapPanel>("RecipeButtons").Children.OfType<Button>()
                                            .Where(button => button is { IsVisible: true, IsEffectivelyEnabled: true })
                                            .Select(button => (string)button.Content!);

        protected RecipeFormViewModel Form() => (RecipeFormViewModel)Dialogs()[0].Content!;

        protected OverlayDialog[] Dialogs()
        {
            Dispatcher.UIThread.RunJobs();
            return Window.GetVisualDescendants().OfType<OverlayDialog>().ToArray();
        }

        Avalonia.Visual Top() => Dialogs().LastOrDefault() ?? (Avalonia.Visual)Window;

        protected T Input<T>(string name) where T : Control
        {
            Dispatcher.UIThread.RunJobs();
            return Top().GetVisualDescendants().OfType<T>()
                        .Single(control => AutomationProperties.GetName(control) == name);
        }

        protected void Enter(string name, string text)
        {
            switch (Input<Control>(name))
            {
                case AutoCompleteBox box:
                    box.Text = text;
                    break;
                case TextBox box:
                    box.Text = text;
                    break;
            }

            Dispatcher.UIThread.RunJobs();
        }

        protected void Choose(string name, string item) => Input<ComboBox>(name).SelectedItem = item;

        protected IEnumerable<string> Suggestions(string name) => Input<AutoCompleteBox>(name).ItemsSource!.Cast<string>();

        protected static async Task WaitAsync(Func<bool> condition)
        {
            for (int attempt = 0; attempt < 1000; attempt++)
            {
                Dispatcher.UIThread.RunJobs();
                if (condition())
                {
                    return;
                }

                await Task.Delay(10, CancellationToken);
            }

            throw new TimeoutException("The screen did not reach the expected state.");
        }
    }
}
