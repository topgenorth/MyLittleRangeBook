using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;
using SharedControls.Controls;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI
{
    /// <summary>
    ///     A dialog that creates or changes a recipe. It stays open until the change is saved or the user cancels.
    /// </summary>
    /// <remarks>
    ///     Each save has its own scope, and so its own database session, which doesn't outlive a failed save.
    /// </remarks>
    public abstract partial class RecipeFormViewModel : ViewModelBase, IDialogParticipant
    {
        readonly IDialogService       _dialogService;
        readonly IServiceScopeFactory _scopes;
        string[]                      _initialEntries = [];

        /// <param name="item">The recipe to change, or null for a new one.</param>
        protected RecipeFormViewModel(RecipeWithCartridge?                     item,
                                      IServiceScopeFactory                     scopes,
                                      Func<IDialogParticipant, IDialogService> dialogServiceFactory)
        {
            Item           = item;
            _scopes        = scopes;
            _dialogService = dialogServiceFactory(this);
        }

        public abstract string Title { get; }

        /// <summary>
        ///     What saving the form does, or null if the title says enough.
        /// </summary>
        public virtual string? Explanation => null;

        /// <summary>
        ///     The recipe that the form changes, or null for a new one.
        /// </summary>
        public string? RecipeName => Item is null ? null : $"{Item.Recipe.Name}, {Item.CartridgeName}";

        /// <summary>
        ///     The cartridges to choose from, or null if the form can't change the cartridge.
        /// </summary>
        public virtual RecipeCartridgePicker? Cartridge => null;

        public IReadOnlyList<RecipeInputGroup> Groups { get; protected init; } = [];

        /// <summary>
        ///     The label of the box for longer text, or null if the form has none.
        /// </summary>
        public virtual string? CommentLabel => null;

        [ObservableProperty]
        public partial string? Comment { get; set; }

        /// <summary>
        ///     Why the last save was refused, one reason on each line.
        /// </summary>
        [ObservableProperty]
        public partial string? ErrorMessage { get; private set; }

        /// <summary>
        ///     Whether the recipe was changed elsewhere, so that the form can't be saved until it is reloaded.
        /// </summary>
        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
        public partial bool IsStale { get; private set; }

        /// <summary>
        ///     The recipe that was saved, or null if nothing was.
        /// </summary>
        public MlrbId? SavedRecipeId { get; private set; }

        public bool HasChanges => !Entries().SequenceEqual(_initialEntries);

        protected RecipeWithCartridge? Item { get; private set; }

        protected Recipe Recipe => Item!.Recipe;

        /// <summary>
        ///     Saves what was entered, and returns the ID of the recipe.
        /// </summary>
        protected abstract Task<Result<MlrbId>> SaveAsync(IRecipeEventWriter writer);

        /// <summary>
        ///     Puts the values of the recipe in the form.
        /// </summary>
        protected abstract void Fill();

        /// <summary>
        ///     Loads again what the form needs besides the recipe.
        /// </summary>
        protected virtual Task<Result> ReloadAsync(IRecipeReader reader, Recipe recipe) => Task.FromResult(Result.Ok());

        /// <summary>
        ///     Fills the form, and remembers what it started with.
        /// </summary>
        protected void Start()
        {
            Comment = null;
            Fill();
            _initialEntries = Entries();
        }

        /// <summary>
        ///     Fails if a change altered nothing, so that the form doesn't close as if it had saved something.
        /// </summary>
        protected Result<MlrbId> RequireChange(Result<RecipeChange> change)
        {
            if (change.IsFailed)
            {
                return change.ToResult();
            }

            return change.Value.Changed ? Recipe.Id : Result.Fail<MlrbId>("Nothing was changed, so there is nothing to save.");
        }

        bool CanSave => !IsStale;

        [RelayCommand(CanExecute = nameof(CanSave))]
        async Task SaveAsync()
        {
            ErrorMessage = null;
            await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
            Result<MlrbId> saved = await SaveAsync(scope.ServiceProvider.GetRequiredService<IRecipeEventWriter>());
            if (saved.IsSuccess)
            {
                SavedRecipeId = saved.Value;
                _dialogService.ReturnResultFromOverlayDialog(null);
                return;
            }

            IsStale = saved.HasError<StaleRecipeError>();
            ErrorMessage = IsStale
                ? "The recipe was changed after you opened this form, so nothing was saved. Reload the recipe to " +
                  "continue. That discards what you entered here."
                : Describe(saved.Errors);
        }

        /// <summary>
        ///     Starts again from the recipe as it is now.
        /// </summary>
        [RelayCommand]
        async Task ReloadAsync()
        {
            await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
            IRecipeReader               reader = scope.ServiceProvider.GetRequiredService<IRecipeReader>();
            Result<RecipeWithCartridge> found  = await reader.FindAsync(Recipe.Id.ToString());
            Result reloaded = found.IsFailed ? found.ToResult() : await ReloadAsync(reader, found.Value.Recipe);
            if (reloaded.IsFailed)
            {
                ErrorMessage = $"The recipe could not be reloaded. {Describe(reloaded.Errors)}";
                return;
            }

            Item = found.Value;
            Start();
            ErrorMessage = null;
            IsStale      = false;
            OnPropertyChanged(nameof(RecipeName));
            OnPropertyChanged(nameof(Explanation));
        }

        [RelayCommand]
        async Task CancelAsync()
        {
            if (SaveCommand.IsRunning)
            {
                return;
            }

            if (HasChanges)
            {
                DialogResult answer = await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                    "Discard changes?",
                    "What you entered has not been saved.",
                    new DialogCommand { Caption = "Keep editing", IsCancel = true, DialogResult = DialogResult.Cancel },
                    new DialogCommand { Caption = "Discard", DialogResult = DialogResult.Ok });
                if (answer != DialogResult.Ok)
                {
                    return;
                }
            }

            _dialogService.ReturnResultFromOverlayDialog(null);
        }

        string[] Entries() =>
        [
            Cartridge?.Text ?? string.Empty,
            .. Groups.SelectMany(group => group.Inputs).Select(input => input.Entry),
            Comment ?? string.Empty
        ];

        static string Describe(IEnumerable<IError> errors) =>
            string.Join(Environment.NewLine, errors.Select(error => error.Message));
    }
}
