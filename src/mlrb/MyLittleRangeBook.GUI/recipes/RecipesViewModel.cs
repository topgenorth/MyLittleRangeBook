using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.GUI
{
    /// <param name="Id">Null for all cartridges.</param>
    public sealed record RecipeCartridgeFilter(MlrbId? Id, string Name);

    /// <summary>
    ///     Lists the recipes, and shows the selected one.
    /// </summary>
    /// <remarks>
    ///     Each load has its own scope, and so its own database session. The session that the other screens share keeps
    ///     the events of a failed save.
    /// </remarks>
    public partial class RecipesViewModel(IServiceScopeFactory scopes) : ViewModelBase
    {
        static readonly RecipeCartridgeFilter AllCartridges = new(null, "All cartridges");

        RecipeRow[] _recipes = [];
        bool        _isUpdatingRows;
        bool        _isLoaded;
        int         _detailsRequest;

        [ObservableProperty]
        public partial string? FilterString { get; set; }

        [ObservableProperty]
        public partial bool ShowArchived { get; set; }

        /// <summary>
        ///     All cartridges, and then each cartridge that has a recipe, archived or not.
        /// </summary>
        [ObservableProperty]
        public partial IReadOnlyList<RecipeCartridgeFilter> Cartridges { get; private set; } = [AllCartridges];

        [ObservableProperty]
        public partial RecipeCartridgeFilter? SelectedCartridge { get; set; } = AllCartridges;

        [ObservableProperty]
        public partial IReadOnlyList<RecipeListRow> Rows { get; private set; } = [];

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsListVisible), nameof(IsDetailsVisible))]
        public partial RecipeListRow? SelectedRow { get; set; }

        [ObservableProperty]
        public partial RecipeDetailsViewModel? Details { get; private set; }

        /// <summary>
        ///     Why the list is empty, or null if it isn't.
        /// </summary>
        [ObservableProperty]
        public partial string? EmptyMessage { get; private set; }

        [ObservableProperty]
        public partial string? ErrorMessage { get; private set; }

        /// <summary>
        ///     Whether there is only room for the list or the selected recipe, not both.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsListVisible), nameof(IsDetailsVisible))]
        public partial bool IsNarrow { get; set; }

        public bool IsListVisible => !IsNarrow || SelectedRow is null;
        public bool IsDetailsVisible => !IsNarrow || SelectedRow is not null;

        /// <summary>
        ///     Completes when the selected recipe is shown.
        /// </summary>
        public Task DetailsTask { get; private set; } = Task.CompletedTask;

        partial void OnFilterStringChanged(string? value) => UpdateRows();

        partial void OnShowArchivedChanged(bool value) => UpdateRows();

        partial void OnSelectedCartridgeChanged(RecipeCartridgeFilter? value) => UpdateRows();

        partial void OnSelectedRowChanged(RecipeListRow? value)
        {
            if (!_isUpdatingRows)
            {
                DetailsTask = LoadDetailsAsync();
            }
        }

        [RelayCommand]
        async Task RefreshAsync()
        {
            await using AsyncServiceScope scope = scopes.CreateAsyncScope();
            Result<IReadOnlyList<RecipeWithCartridge>> recipes =
                await scope.ServiceProvider.GetRequiredService<IRecipeReader>().ListAsync(true);
            if (recipes.IsFailed)
            {
                ErrorMessage = $"The recipes could not be loaded. {Describe(recipes.Errors)}";
                return;
            }

            ErrorMessage = null;
            _isLoaded    = true;
            _recipes     = recipes.Value.Select(recipe => new RecipeRow(recipe)).ToArray();
            UpdateCartridges();
            UpdateRows(true);
            await DetailsTask;
        }

        [RelayCommand]
        void Back() => SelectedRow = null;

        void UpdateCartridges()
        {
            RecipeCartridgeFilter[] cartridges =
            [
                AllCartridges,
                .. _recipes.Select(row => new RecipeCartridgeFilter(row.Recipe.CartridgeId, row.Item.CartridgeName))
                           .Distinct()
            ];
            if (cartridges.SequenceEqual(Cartridges))
            {
                return;
            }

            MlrbId? selected = SelectedCartridge?.Id;
            _isUpdatingRows = true;
            try
            {
                // The view clears the selection when the cartridges are replaced.
                Cartridges        = cartridges;
                SelectedCartridge = cartridges.FirstOrDefault(cartridge => cartridge.Id == selected) ?? AllCartridges;
            }
            finally
            {
                _isUpdatingRows = false;
            }
        }

        void UpdateRows(bool reloadDetails = false)
        {
            if (_isUpdatingRows)
            {
                return;
            }

            MlrbId?             selected = (SelectedRow as RecipeRow)?.Recipe.Id;
            List<RecipeListRow> rows     = [];
            foreach (IGrouping<MlrbId, RecipeRow> cartridge in
                     _recipes.Where(IsVisible).GroupBy(row => row.Recipe.CartridgeId))
            {
                rows.Add(new RecipeCartridgeRow(cartridge.First().Item.CartridgeName));
                rows.AddRange(cartridge);
            }

            _isUpdatingRows = true;
            try
            {
                // The view clears the selection when the rows are replaced.
                Rows        = rows;
                SelectedRow = rows.OfType<RecipeRow>().FirstOrDefault(row => row.Recipe.Id == selected);
            }
            finally
            {
                _isUpdatingRows = false;
            }

            EmptyMessage = rows.Count > 0 || !_isLoaded ? null
                : _recipes.Length == 0                  ? "There are no recipes yet."
                                                          : "No recipes match.";
            if (reloadDetails || (selected is not null && SelectedRow is null))
            {
                DetailsTask = LoadDetailsAsync();
            }
        }

        bool IsVisible(RecipeRow row) =>
            (ShowArchived || !row.IsArchived) &&
            (SelectedCartridge?.Id is not { } cartridgeId || row.Recipe.CartridgeId == cartridgeId) &&
            row.Matches(FilterString);

        async Task LoadDetailsAsync()
        {
            int request = ++_detailsRequest;
            if (SelectedRow is not RecipeRow { Item: { } item })
            {
                Details = null;
                return;
            }

            // A refresh keeps an older revision selected, but moves from the current one to a newer one.
            int? revisionNumber = Details?.Recipe.Id == item.Recipe.Id &&
                                  Details.SelectedRevision is { IsCurrent: false } older
                ? older.Number
                : null;
            await using AsyncServiceScope scope  = scopes.CreateAsyncScope();
            IRecipeReader                 reader = scope.ServiceProvider.GetRequiredService<IRecipeReader>();

            Result<RelatedRecipes>                 related      = await reader.FindRelatedAsync(item.Recipe);
            Result<IReadOnlyList<FirearmLink>>     firearmLinks = await reader.FindFirearmLinksAsync(item.Recipe);
            Result<IReadOnlyList<VelocityDetails>> velocities   = await reader.FindVelocitiesAsync(item.Recipe);
            if (request != _detailsRequest)
            {
                return;
            }

            Result loaded = Result.Merge(related.ToResult(), firearmLinks.ToResult(), velocities.ToResult());
            ErrorMessage = loaded.IsFailed
                ? $"Recipe '{item.Recipe.Name}' could not be loaded. {Describe(loaded.Errors)}"
                : null;
            Details = loaded.IsFailed
                ? null
                : new RecipeDetailsViewModel(item, related.Value, firearmLinks.Value, velocities.Value, revisionNumber);
        }

        static string Describe(IEnumerable<IError> errors) => string.Join(" ", errors.Select(error => error.Message));
    }
}
