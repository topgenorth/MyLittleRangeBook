using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fisher;
using Fisher.Linq;
using FluentResults;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.ImageAssets;
using MyLittleRangeBook.RangeSessions;
using SharedControls.Controls;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI
{
    /// <summary>
    ///     ViewModel responsible for editing a simple range session.
    ///     This class provides functionality for handling user inputs and interactions
    ///     related to editing range sessions, as well as integrating with services for logging and persistence.
    /// </summary>
    public partial class EditSimpleRangeSessionViewModel : ViewModelBase, IDialogParticipant
    {
        readonly             IDialogService      _dialogService;
        readonly             ILogger             _logger;
        readonly             IDocumentSession    _session;
        readonly             IRangeSessionEventWriter _rangeSessionEventWriter;
        readonly             IImageAssetStore    _imageAssetStore;
        readonly HashSet<Guid> _originalImageIds;
        readonly List<SimpleRangeSessionImageViewModel> _pendingImages = [];
        [ObservableProperty] IEnumerable<string> _ammoDescription = [];
        string?                                  _firearmNameSearchText;
        [ObservableProperty] IEnumerable<string> _firearmNames = [];
        [ObservableProperty] ObservableCollection<SimpleRangeSessionImageViewModel> _images = [];
        [ObservableProperty] IEnumerable<string> _rangeNames   = [];

        public EditSimpleRangeSessionViewModel(Func<IDialogParticipant, IDialogService> dialogServiceFactory,
                                               ILogger                                  logger,
                                               IDocumentSession                         session,
                                               IRangeSessionEventWriter                 rangeSessionEventWriter,
                                               IImageAssetStore                         imageAssetStore,
                                               SimpleRangeSessionViewModel              simpleRangeSession)
        {
            Item = simpleRangeSession;
            _originalImageIds = simpleRangeSession.Images.Select(image => image.ImageId).ToHashSet();

            _dialogService         = dialogServiceFactory(this);
            _logger                = logger;
            _session               = session;
            _rangeSessionEventWriter = rangeSessionEventWriter;
            _imageAssetStore       = imageAssetStore;
            _firearmNameSearchText = simpleRangeSession.FirearmName;

            InitialLoadTask = Task.WhenAll(
                LoadFirearmNamesAsync(),
                LoadAmmoDescriptionsAsync(simpleRangeSession.FirearmName),
                LoadRangeNamesAsync(),
                LoadImagesAsync());
        }

        public SimpleRangeSessionViewModel Item { get; }

        public Task InitialLoadTask { get; }


        public string? FirearmNameSearchText
        {
            get => _firearmNameSearchText;
            set
            {
                if (SetProperty(ref _firearmNameSearchText, value))
                {
                    Item.FirearmName = value ?? string.Empty;
                    _                = UpdateAmmoDescriptions(value);
                }
            }
        }

        async Task UpdateAmmoDescriptions(string? searchText, CancellationToken cancellationToken = default) =>
            await LoadAmmoDescriptionsAsync(searchText?.Trim(), cancellationToken);

        async Task LoadRangeNamesAsync()
        {
            try
            {
                IReadOnlyList<string> rangeNames = await _session.Query<SimpleRangeSession>()
                                                                 .Select(s => s.RangeName)
                                                                 .ToListAsync();

                RangeNames = rangeNames.Where(name => !string.IsNullOrWhiteSpace(name))
                                       .Select(name => name.Trim())
                                       .Distinct(StringComparer.OrdinalIgnoreCase)
                                       .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                                       .ToList();
            }
            catch (Exception e)
            {
                RangeNames = ["Error loading range names"];
                _logger.Error(e, "Could not load range names.");
            }
        }

        /// <summary>
        ///     Asynchronously retrieves ammunition descriptions for a specified firearm.
        /// </summary>
        /// <param name="firearmName">
        ///     The name of the firearm for which to retrieve ammunition descriptions.
        /// </param>
        /// <param name="cancellationToken">
        ///     A token to monitor for cancellation requests.
        /// </param>
        /// <returns>
        ///     A task that represents the asynchronous operation of retrieving ammunition descriptions.
        /// </returns>
        async Task<IReadOnlyList<string>> GetAmmoDescriptionsForFirearm(
            string? firearmName, CancellationToken cancellationToken)
        {
            const string SQL =
                "SELECT DISTINCT ammo_description FROM firearm_ammo_descriptions ORDER BY ammo_description;";
            const string SQL_FIREARM =
                "SELECT DISTINCT ammo_description FROM firearm_ammo_descriptions WHERE firearm_name = ? COLLATE NOCASE ORDER BY ammo_description;";

            IReadOnlyList<string> descriptions;
            if (string.IsNullOrWhiteSpace(firearmName))
            {
                descriptions = await _session.AdvancedSql.QueryAsync<string>(SQL, cancellationToken);
            }
            else
            {
                object[] p = [firearmName.Trim()];
                descriptions = await _session.AdvancedSql.QueryAsync<string>(SQL_FIREARM, cancellationToken, p);
            }

            return descriptions;
        }

        /// <summary>
        ///     Asynchronously loads ammunition descriptions based on the optionally provided firearm name.
        ///     If no firearm name is specified, retrieves a general list of ammunition descriptions.
        ///     Handles any errors that occur during the loading process and logs appropriate error messages.
        /// </summary>
        /// <param name="firearmName">
        ///     The name of the firearm for which ammunition descriptions should be loaded.
        ///     If null, ammunition descriptions for all firearms are loaded.
        /// </param>
        /// <param name="cancellationToken">
        ///     A token to monitor for cancellation requests.
        /// </param>
        /// <returns>
        ///     A task that represents the asynchronous operation of loading ammunition descriptions.
        /// </returns>
        async Task LoadAmmoDescriptionsAsync(string? firearmName = null, CancellationToken cancellationToken = default)
        {
            try
            {
                IReadOnlyList<string> descriptions =
                    await GetAmmoDescriptionsForFirearm(firearmName, cancellationToken);
                AmmoDescription = descriptions;
                _logger.Verbose("Loaded {Count} ammo descriptions for {FirearmName}",
                                descriptions.Count,
                                firearmName ?? "NULL");
            }
            catch (Exception e)
            {
                AmmoDescription = ["Error loading ammo descriptions"];
                _logger.Error(e, "Could not load ammo descriptions");
            }
        }

        async Task LoadFirearmNamesAsync()
        {
            try
            {
                IReadOnlyList<string> activeFirearmNames = await _session.Query<Firearm>()
                                                                          .Where(f => f.IsActive)
                                                                          .Select(f => f.Name)
                                                                          .ToListAsync();
                IReadOnlyList<string> inactiveFirearmNames = await _session.Query<Firearm>()
                                                                            .Where(f => !f.IsActive)
                                                                            .Select(f => f.Name)
                                                                            .ToListAsync();
                IReadOnlyList<string> sessionFirearmNames = await _session.Query<SimpleRangeSession>()
                                                                          .Select(s => s.FirearmName)
                                                                          .ToListAsync();

                // Only suggestions: the name of an inactive firearm can still be typed.
                HashSet<string> inactive = inactiveFirearmNames.Select(Firearm.NormalizeName).ToHashSet();
                FirearmNames = activeFirearmNames.Concat(sessionFirearmNames)
                                                 .Where(name => !string.IsNullOrWhiteSpace(name))
                                                 .Where(name => !inactive.Contains(Firearm.NormalizeName(name)))
                                                 .Select(name => name.Trim())
                                                 .Distinct(StringComparer.OrdinalIgnoreCase)
                                                 .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                                                 .ToList();
            }
            catch (Exception e)
            {
                FirearmNames = ["Error loading firearms"];
                _logger.Error(e, "Could not load firearm names");
            }
        }

        async Task LoadImagesAsync()
        {
            foreach (SimpleRangeSessionImage image in Item.Images)
            {
                Result<byte[]> result = await _imageAssetStore.GetAsync(image.ImageId);
                if (result.IsFailed)
                {
                    _logger.Error("Could not load range-session image {ImageId}: {Errors}", image.ImageId, result.Errors);
                    continue;
                }

                try
                {
                    using MemoryStream imageStream = new(result.Value);
                    using Bitmap imageBitmap = new(imageStream);
                    Images.Add(new SimpleRangeSessionImageViewModel(image.ImageId,
                                                                      image.OriginalFileName,
                                                                      imageBitmap.CreateScaledBitmap(new PixelSize(120, 90))));
                }
                catch (Exception e)
                {
                    _logger.Error(e, "Could not decode range-session image {ImageId}.", image.ImageId);
                }
            }
        }

        [RelayCommand]
        async Task AddImageAsync(CancellationToken cancellationToken = default)
        {
            IEnumerable<IStorageFile>? files = await this.OpenFileDialogAsync(
                "Select an image",
                [new FilePickerFileType("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif"] }]);
            if (files is null)
            {
                return;
            }

            foreach (IStorageFile file in files)
            {
                try
                {
                    await using Stream source = await file.OpenReadAsync();
                    using MemoryStream buffer = new();
                    await source.CopyToAsync(buffer, cancellationToken);
                    byte[] imageBytes = buffer.ToArray();

                    using MemoryStream imageStream = new(imageBytes);
                    using Bitmap bitmap = new(imageStream);
                    string mediaType = GetMediaType(file.Name);
                    if (Item.IsNew)
                    {
                        SimpleRangeSessionImageViewModel pendingImage = new(Guid.CreateVersion7(),
                                                                            file.Name,
                                                                            bitmap.CreateScaledBitmap(new PixelSize(120, 90)),
                                                                            mediaType,
                                                                            imageBytes);
                        _pendingImages.Add(pendingImage);
                        Images.Add(pendingImage);
                        continue;
                    }

                    Result<SimpleRangeSessionImageAdded> result = await _rangeSessionEventWriter.AddImageAsync(
                        Item.Id,
                        file.Name,
                        mediaType,
                        imageBytes,
                        cancellationToken);
                    if (result.IsFailed)
                    {
                        await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                            "Error",
                            string.Join(Environment.NewLine, result.Errors.Select(error => error.Message)),
                            DialogCommands.Ok);
                        continue;
                    }

                    SimpleRangeSessionImageAdded imageEvent = result.Value;
                    Item.Images.Add(new SimpleRangeSessionImage(imageEvent.ImageId,
                                                                 imageEvent.OriginalFileName,
                                                                 imageEvent.MediaType,
                                                                 imageEvent.ByteLength,
                                                                 imageEvent.ContentHash));
                    Images.Add(new SimpleRangeSessionImageViewModel(imageEvent.ImageId,
                                                                      imageEvent.OriginalFileName,
                                                                      bitmap.CreateScaledBitmap(new PixelSize(120, 90)),
                                                                      imageEvent.MediaType));
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    _logger.Error(e, "Could not add image {FileName} to range session {RangeSessionId}.",
                                  file.Name, Item.Id);
                    await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                        "Error",
                        $"Could not add image '{file.Name}': {e.Message}",
                        DialogCommands.Ok);
                }
            }
        }

        public async Task<Bitmap?> LoadImageForDisplayAsync(SimpleRangeSessionImageViewModel image,
                                                            CancellationToken cancellationToken = default)
        {
            if (image.ImageBytes is not null)
            {
                try
                {
                    using MemoryStream pendingImageStream = new(image.ImageBytes);
                    return new Bitmap(pendingImageStream);
                }
                catch (Exception e)
                {
                    _logger.Error(e, "Could not decode pending range-session image {ImageId}.", image.ImageId);
                    return null;
                }
            }

            Result<byte[]> result = await _imageAssetStore.GetAsync(image.ImageId, cancellationToken);
            if (result.IsFailed)
            {
                _logger.Error("Could not load range-session image {ImageId}: {Errors}", image.ImageId, result.Errors);
                return null;
            }

            try
            {
                using MemoryStream imageStream = new(result.Value);
                return new Bitmap(imageStream);
            }
            catch (Exception e)
            {
                _logger.Error(e, "Could not decode range-session image {ImageId}.", image.ImageId);
                return null;
            }
        }

        static string GetMediaType(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".png"  => "image/png",
            ".jpg"  => "image/jpeg",
            ".jpeg" => "image/jpeg",
            ".bmp"  => "image/bmp",
            ".gif"  => "image/gif",
            _       => "application/octet-stream"
        };

        async Task<List<string>> StorePendingImagesAsync(CancellationToken cancellationToken)
        {
            List<string> errors = [];
            foreach (SimpleRangeSessionImageViewModel pendingImage in _pendingImages.ToList())
            {
                if (pendingImage.MediaType is not { } mediaType || pendingImage.ImageBytes is not { } imageBytes)
                {
                    errors.Add($"Image '{pendingImage.OriginalFileName}' is missing its content or media type.");
                    continue;
                }

                Result<SimpleRangeSessionImageAdded> result = await _rangeSessionEventWriter.AddImageAsync(
                    Item.Id,
                    pendingImage.OriginalFileName,
                    mediaType,
                    imageBytes,
                    cancellationToken);
                if (result.IsFailed)
                {
                    errors.AddRange(result.Errors.Select(error => error.Message));
                    continue;
                }

                SimpleRangeSessionImageAdded imageEvent = result.Value;
                Item.Images.Add(new SimpleRangeSessionImage(imageEvent.ImageId,
                                                             imageEvent.OriginalFileName,
                                                             imageEvent.MediaType,
                                                             imageEvent.ByteLength,
                                                             imageEvent.ContentHash));
                pendingImage.MarkStored(imageEvent.ImageId);
                _pendingImages.Remove(pendingImage);
            }

            return errors;
        }

        [RelayCommand]
        async Task SaveAsync(CancellationToken cancellationToken = default)
        {
            Item.Validate();
            if (Item.HasErrors)
            {
                await _dialogService.ShowOverlayDialogAsync<DialogResult>("Validation Error",
                                                                          "Please correct the errors in the form before saving.",
                                                                          DialogCommands.Ok);
                return;
            }


            try
            {
                List<object> events = Item.GetEvents();
                if (events.Count > 0)
                {
                    if (Item.IsNew)
                    {
                        SimpleRangeSessionCreatedFromGui rangeSessionEvent =
                            (SimpleRangeSessionCreatedFromGui)events[0];
                        Result result = await _rangeSessionEventWriter
                            .CreateAsync(rangeSessionEvent, cancellationToken);
                        if (result.IsFailed)
                        {
                            _logger.Error("Could not create the simple range session: {Errors}", result.Errors);
                            await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                                "Error",
                                string.Join(Environment.NewLine, result.Errors.Select(error => error.Message)),
                                DialogCommands.Ok);
                            return;
                        }

                        Item.MarkAsPersisted();
                        List<string> imageErrors = await StorePendingImagesAsync(cancellationToken);
                        if (imageErrors.Count > 0)
                        {
                            await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                                "Image Error",
                                string.Join(Environment.NewLine, imageErrors),
                                DialogCommands.Ok);
                        }

                        Item.Modified = rangeSessionEvent.OccurredUtc;
                        _dialogService.ReturnResultFromOverlayDialog(Item);
                    }
                    else
                    {
                        SimpleRangeSessionModifiedFromGui rangeSessionEvent =
                            (SimpleRangeSessionModifiedFromGui)events[0];
                        Result result = await _rangeSessionEventWriter
                            .UpdateAsync(rangeSessionEvent, cancellationToken);
                        if (result.IsFailed)
                        {
                            _logger.Error("Could not update the simple range session: {Errors}", result.Errors);
                            await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                                "Error",
                                string.Join(Environment.NewLine, result.Errors.Select(error => error.Message)),
                                DialogCommands.Ok);
                            return;
                        }

                        Item.Modified = rangeSessionEvent.OccurredUtc;
                        Item.MarkAsPersisted();
                        _dialogService.ReturnResultFromOverlayDialog(Item);
                    }
                }
                else
                {
                    if (!Item.Images.Any(image => !_originalImageIds.Contains(image.ImageId)))
                    {
                        _logger.Verbose("Nothing was done with the simple range session {Id}", Item.Id);
                    }

                    _dialogService.ReturnResultFromOverlayDialog(Item);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                _logger.Error(e, "Failed to save simple range session {Id}", Item.Id);
                await _dialogService.ShowOverlayDialogAsync<bool>(
                    "Error",
                    $"An error occurred while saving the range session: {e.Message}",
                    DialogCommands.Ok);
            }
        }

        [RelayCommand]
        async Task CancelAsync()
        {
            if (!Item.HasChanges && _pendingImages.Count == 0)
            {
                _dialogService.ReturnResultFromOverlayDialog(null);
                return;
            }

            DialogCommand[] commands = [DialogCommands.No, DialogCommands.Yes];
            DialogResult userResponse = await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                                             "Cancel editing?",
                                             "Do you want to discard your changes?",
                                             commands);

            switch (userResponse)
            {
                case DialogResult.Yes:
                    _dialogService.ReturnResultFromOverlayDialog(null);

                    break;
                case DialogResult.No:
                    break;
                case DialogResult.None:
                case DialogResult.Ok:
                case DialogResult.Cancel:
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
    }
}