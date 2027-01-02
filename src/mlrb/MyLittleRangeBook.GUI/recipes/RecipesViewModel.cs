using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;
using SharedControls.Controls;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI
{
    /// <param name="Id">Null for all cartridges.</param>
    public sealed record RecipeCartridgeFilter(MlrbId? Id, string Name);

    /// <summary>
    ///     Lists the recipes, shows the selected one, and opens the forms that change them.
    /// </summary>
    /// <remarks>
    ///     Each load has its own scope, and so its own database session. The session that the other screens share keeps
    ///     the events of a failed save.
    /// </remarks>
    public partial class RecipesViewModel : ViewModelBase, IDialogParticipant
    {
        static readonly RecipeCartridgeFilter AllCartridges = new(null, "All cartridges");

        readonly IDialogService                           _dialogService;
        readonly Func<IDialogParticipant, IDialogService> _dialogServiceFactory;
        readonly IRecipeFileDialogs                       _fileDialogs;
        readonly IServiceScopeFactory                     _scopes;

        RecipeRow[] _recipes = [];
        bool        _isUpdatingRows;
        bool        _isLoaded;
        int         _detailsRequest;

        /// <param name="fileDialogs">The dialogs for attached files, or null for the ones of the system.</param>
        public RecipesViewModel(IServiceScopeFactory                     scopes,
                                Func<IDialogParticipant, IDialogService> dialogServiceFactory,
                                IRecipeFileDialogs?                      fileDialogs = null)
        {
            _fileDialogs          = fileDialogs ?? new RecipeFileDialogs(this);
            _scopes               = scopes;
            _dialogServiceFactory = dialogServiceFactory;
            _dialogService        = dialogServiceFactory(this);
        }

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
        Task RefreshAsync() => LoadAsync();

        /// <param name="savedRecipeId">A recipe that was just saved, to select even if the filters would hide it.</param>
        async Task LoadAsync(MlrbId? savedRecipeId = null)
        {
            await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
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
            if (_recipes.FirstOrDefault(row => row.Recipe.Id == savedRecipeId) is { } saved)
            {
                ShowInList(saved);
            }

            UpdateRows(true, savedRecipeId);
            await DetailsTask;
        }

        /// <summary>
        ///     Clears the filters that hide a recipe.
        /// </summary>
        void ShowInList(RecipeRow row)
        {
            _isUpdatingRows = true;
            try
            {
                if (!row.Matches(FilterString))
                {
                    FilterString = null;
                }

                if (!IsSelectedCartridge(row))
                {
                    SelectedCartridge = AllCartridges;
                }

                ShowArchived |= row.IsArchived;
            }
            finally
            {
                _isUpdatingRows = false;
            }
        }

        [RelayCommand]
        void Back() => SelectedRow = null;

        [RelayCommand]
        async Task CreateRecipeAsync()
        {
            Result<IReadOnlyList<CartridgeCatalogItem>> cartridges;
            await using (AsyncServiceScope scope = _scopes.CreateAsyncScope())
            {
                cartridges = await scope.ServiceProvider.GetRequiredService<ICartridgeCatalogService>().GetAllAsync();
            }

            if (cartridges.IsFailed)
            {
                await ShowErrorAsync($"The cartridges could not be loaded. {Describe(cartridges.Errors)}");
                return;
            }

            await ShowFormAsync(new NewRecipeViewModel(cartridges.Value.Where(cartridge => cartridge.IsActive),
                                                       SelectedCartridge?.Id, CreateSuggestions(), _scopes,
                                                       _dialogServiceFactory));
        }

        [RelayCommand]
        Task ReviseAsync(RecipeDetailsViewModel details) =>
            ShowFormAsync(new ReviseRecipeViewModel(details.Item, CreateSuggestions(), _scopes, _dialogServiceFactory));

        [RelayCommand]
        Task CorrectAsync(RecipeDetailsViewModel details) =>
            ShowFormAsync(new CorrectRecipeViewModel(details.Item, CreateSuggestions(), _scopes, _dialogServiceFactory));

        [RelayCommand]
        Task CreateVariantAsync(RecipeDetailsViewModel details) =>
            ShowFormAsync(new RecipeVariantViewModel(
                              details.Item, SelectedRevisionNumber(details), CreateSuggestions(), _scopes,
                              _dialogServiceFactory));

        [RelayCommand]
        Task RenameAsync(RecipeDetailsViewModel details) =>
            ShowFormAsync(new RenameRecipeViewModel(details.Item, _scopes, _dialogServiceFactory));

        [RelayCommand]
        Task AddNoteAsync(RecipeDetailsViewModel details) =>
            ShowFormAsync(new AddRecipeNoteViewModel(details.Item, _scopes, _dialogServiceFactory));

        [RelayCommand]
        async Task ArchiveAsync(RecipeDetailsViewModel details)
        {
            Recipe recipe = details.Recipe;
            DialogResult answer = await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                "Archive recipe",
                $"Archive '{recipe.Name}'? It can't be changed until you restore it. To see archived recipes, check " +
                "'Show archived'.",
                DialogCommands.Cancel,
                new DialogCommand { Caption = "Archive", IsDefault = true, DialogResult = DialogResult.Ok });
            if (answer == DialogResult.Ok)
            {
                await ChangeAsync(writer => writer.ArchiveAsync(recipe.Id, recipe.Version));
            }
        }

        [RelayCommand]
        Task RestoreAsync(RecipeDetailsViewModel details) =>
            ChangeAsync(writer => writer.RestoreAsync(details.Recipe.Id, details.Recipe.Version));

        [RelayCommand]
        async Task LinkFirearmAsync(RecipeDetailsViewModel details)
        {
            if (await FindFirearmChoicesAsync(details) is not { } choices)
            {
                return;
            }

            if (choices.All(choice => choice.Link is not null))
            {
                await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                    "Link firearm",
                    (choices.Count == 0 ? "No firearm is" : "No other firearm is") +
                    $" chambered in exactly {details.CartridgeName}. Add a firearm, or change the cartridge of one, on " +
                    "the Firearms screen.",
                    DialogCommands.Ok);
                return;
            }

            await ShowFormAsync(new LinkFirearmViewModel(details.Item, choices, _scopes, _dialogServiceFactory));
        }

        [RelayCommand]
        async Task UnlinkFirearmAsync(RecipeFirearmViewModel firearm)
        {
            if (Details?.Recipe is { } recipe)
            {
                await ChangeAsync(writer => writer.UnlinkFirearmAsync(recipe.Id, recipe.Version, firearm.Id));
            }
        }

        [RelayCommand]
        Task AddPredictedVelocityAsync(RecipeDetailsViewModel details) =>
            ShowFormAsync(new AddPredictedVelocityViewModel(details.Item, SelectedRevisionNumber(details),
                                                            CreateSuggestions(), _scopes, _dialogServiceFactory));

        [RelayCommand]
        async Task AddActualVelocityAsync(RecipeDetailsViewModel details)
        {
            int revisionNumber = SelectedRevisionNumber(details);
            if (await FindFirearmChoicesAsync(details) is not { } choices)
            {
                return;
            }

            if (choices.Count == 0)
            {
                await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                    "Add actual velocity",
                    $"An actual velocity needs the firearm it was shot with, and no firearm is chambered in exactly " +
                    $"{details.CartridgeName}. Add a firearm, or change the cartridge of one, on the Firearms screen.",
                    DialogCommands.Ok);
                return;
            }

            await ShowFormAsync(new AddActualVelocityViewModel(details.Item, revisionNumber, choices, _scopes,
                                                               _dialogServiceFactory));
        }

        [RelayCommand]
        async Task RemoveVelocityAsync(VelocityText velocity)
        {
            if (Details?.Recipe is not { } recipe)
            {
                return;
            }

            DialogResult answer = await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                "Remove velocity",
                $"Remove velocity {velocity.Number} ({velocity.Kind.ToLowerInvariant()}, {velocity.Velocity}, " +
                $"{velocity.Date})? It can't be restored, only added again.",
                DialogCommands.Cancel,
                new DialogCommand { Caption = "Remove", IsDefault = true, DialogResult = DialogResult.Ok });
            if (answer == DialogResult.Ok)
            {
                await ChangeAsync(writer => writer.RemoveVelocityAsync(recipe.Id, recipe.Version, velocity.Number));
            }
        }

        [RelayCommand]
        async Task AttachFilesAsync(RecipeDetailsViewModel details)
        {
            int                       revisionNumber = SelectedRevisionNumber(details);
            List<NewRecipeAttachment> files          = [];
            List<string>              refused        = [];
            try
            {
                foreach (PickedFile picked in await _fileDialogs.PickAsync())
                {
                    Result<NewRecipeAttachment> file = await ReadAsync(picked);
                    if (file.IsSuccess)
                    {
                        files.Add(file.Value);
                    }
                    else
                    {
                        refused.Add($"{picked.Name}: {Describe(file.Errors)}");
                    }
                }
            }
            catch (Exception exception)
            {
                await ShowErrorAsync($"The files could not be opened. {exception.Message}");
                return;
            }

            if (refused.Count > 0)
            {
                await ShowErrorAsync($"Not attached:{Environment.NewLine}{string.Join(Environment.NewLine, refused)}");
            }

            if (files.Count > 0)
            {
                await ShowFormAsync(new AttachFilesViewModel(details.Item, revisionNumber, files, _scopes,
                                                             _dialogServiceFactory));
            }
        }

        /// <summary>
        ///     Reads a file, unless it can't be attached as any kind.
        /// </summary>
        static async Task<Result<NewRecipeAttachment>> ReadAsync(PickedFile picked)
        {
            if (picked.Length is { } length && RecipeValidator.ValidateAttachmentSize(length) is { IsFailed: true } size)
            {
                return size;
            }

            try
            {
                await using Stream source = await picked.OpenAsync();
                using MemoryStream buffer = new();
                await source.CopyToAsync(buffer);
                NewRecipeAttachment file   = new(picked.Name, RecipeAttachmentKind.Other, buffer.ToArray());
                Result              result = RecipeValidator.Validate(file);
                return result.IsFailed ? result : file with { Kind = RecipeAttachmentKinds.Suggest(picked.Name) };
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return Result.Fail<NewRecipeAttachment>(exception.Message);
            }
        }

        /// <summary>
        ///     Shows an attached image in its own window.
        /// </summary>
        [RelayCommand]
        async Task ViewAttachmentAsync(RecipeAttachmentViewModel attachment)
        {
            if (Details?.Recipe is not { } recipe)
            {
                return;
            }

            Result<RecipeAttachmentFile> file = await FindAttachmentFileAsync(recipe, attachment.Number);
            if (file.IsFailed)
            {
                await ShowErrorAsync(Describe(file.Errors));
                return;
            }

            if (Decode(file.Value.Bytes, stream => new Bitmap(stream)) is not { } bitmap)
            {
                await ShowErrorAsync($"'{attachment.FileName}' can't be shown. To see it in another program, save it.");
                return;
            }

            using (bitmap)
            {
                if (DialogManager.GetTopLevelForContext(this) is Window owner)
                {
                    await new Window
                    {
                        Title                 = attachment.FileName,
                        Width                 = 900,
                        Height                = 700,
                        WindowStartupLocation = WindowStartupLocation.CenterOwner,
                        Content               = new Image { Source = bitmap, Stretch = Stretch.Uniform }
                    }.ShowDialog(owner);
                }
            }
        }

        [RelayCommand]
        async Task SaveAttachmentAsync(RecipeAttachmentViewModel attachment)
        {
            if (Details?.Recipe is not { } recipe)
            {
                return;
            }

            Result<RecipeAttachmentFile> file = await FindAttachmentFileAsync(recipe, attachment.Number);
            if (file.IsFailed)
            {
                await ShowErrorAsync(Describe(file.Errors));
                return;
            }

            try
            {
                await _fileDialogs.SaveAsync(attachment.FileName, file.Value.Bytes);
            }
            catch (Exception exception)
            {
                await ShowErrorAsync($"'{attachment.FileName}' could not be saved. {exception.Message}");
            }
        }

        [RelayCommand]
        async Task RemoveAttachmentAsync(RecipeAttachmentViewModel attachment)
        {
            if (Details?.Recipe is not { } recipe)
            {
                return;
            }

            DialogResult answer = await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                "Remove attachment",
                $"Remove '{attachment.FileName}' from " +
                (attachment.IsForWholeRecipe ? "the whole recipe" : $"revision {attachment.Text.Revision}") +
                "? You can't undo this. If you may need the file again, save it first.",
                DialogCommands.Cancel,
                new DialogCommand { Caption = "Remove", IsDefault = true, DialogResult = DialogResult.Ok });
            if (answer == DialogResult.Ok)
            {
                await ChangeAsync(writer => writer.RemoveAttachmentAsync(recipe.Id, recipe.Version, attachment.Number));
            }
        }

        async Task<Result<RecipeAttachmentFile>> FindAttachmentFileAsync(Recipe recipe, int number)
        {
            await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IRecipeReader>().FindAttachmentFileAsync(recipe, number);
        }

        Task<Bitmap?> LoadThumbnailAsync(RecipeAttachment attachment)
        {
            Recipe? recipe = (SelectedRow as RecipeRow)?.Recipe;
            return recipe is null
                ? Task.FromResult<Bitmap?>(null)
                : Task.Run(async () =>
                {
                    Result<RecipeAttachmentFile> file = await FindAttachmentFileAsync(recipe, attachment.Number);
                    return file.IsSuccess ? Decode(file.Value.Bytes, stream => Bitmap.DecodeToWidth(stream, 240)) : null;
                });
        }

        /// <summary>
        ///     Returns null if the bytes are not an image that can be shown.
        /// </summary>
        static Bitmap? Decode(byte[] bytes, Func<Stream, Bitmap> decode)
        {
            try
            {
                using MemoryStream stream = new(bytes);
                return decode(stream);
            }
            catch (Exception)
            {
                return null;
            }
        }

        static int SelectedRevisionNumber(RecipeDetailsViewModel details) =>
            details.SelectedRevision?.Number ?? details.Recipe.CurrentRevision.Number;

        /// <summary>
        ///     Returns the firearms to choose from, or null after telling the user that they could not be loaded.
        /// </summary>
        async Task<IReadOnlyList<FirearmChoice>?> FindFirearmChoicesAsync(RecipeDetailsViewModel details)
        {
            Result<IReadOnlyList<FirearmChoice>> choices;
            await using (AsyncServiceScope scope = _scopes.CreateAsyncScope())
            {
                choices = await scope.ServiceProvider.GetRequiredService<IRecipeReader>()
                                     .FindFirearmChoicesAsync(details.Recipe);
            }

            if (choices.IsSuccess)
            {
                return choices.Value;
            }

            await ShowErrorAsync($"The firearms could not be loaded. {Describe(choices.Errors)}");
            return null;
        }

        async Task ShowFormAsync(RecipeFormViewModel form)
        {
            await _dialogService.ShowOverlayDialogAsync<object>(form.Title, form);
            if (form.SavedRecipeId is { } savedRecipeId)
            {
                await LoadAsync(savedRecipeId);
            }
        }

        async Task ChangeAsync(Func<IRecipeEventWriter, Task<Result<RecipeChange>>> change)
        {
            Result<RecipeChange> changed;
            await using (AsyncServiceScope scope = _scopes.CreateAsyncScope())
            {
                changed = await change(scope.ServiceProvider.GetRequiredService<IRecipeEventWriter>());
            }

            // Also after a failure, because the recipe may have been changed elsewhere.
            await LoadAsync();
            if (changed.IsFailed)
            {
                await ShowErrorAsync(Describe(changed.Errors));
            }
        }

        Task ShowErrorAsync(string message) =>
            _dialogService.ShowOverlayDialogAsync<DialogResult>("Error", message, DialogCommands.Ok);

        RecipeSuggestions CreateSuggestions() => new(_recipes.Select(row => row.Recipe));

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

        /// <param name="select">The recipe to select, or null to keep the selection.</param>
        void UpdateRows(bool reloadDetails = false, MlrbId? select = null)
        {
            if (_isUpdatingRows)
            {
                return;
            }

            MlrbId?             selected = select ?? (SelectedRow as RecipeRow)?.Recipe.Id;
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
            IsSelectedCartridge(row) &&
            row.Matches(FilterString);

        bool IsSelectedCartridge(RecipeRow row) =>
            SelectedCartridge?.Id is not { } cartridgeId || row.Recipe.CartridgeId == cartridgeId;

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
            await using AsyncServiceScope scope  = _scopes.CreateAsyncScope();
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
                : new RecipeDetailsViewModel(item, related.Value, firearmLinks.Value, velocities.Value, LoadThumbnailAsync,
                                             revisionNumber);
        }

        static string Describe(IEnumerable<IError> errors) => string.Join(" ", errors.Select(error => error.Message));
    }
}
