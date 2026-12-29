using System.Collections.ObjectModel;
using System.Collections.Generic;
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
using JasperFx.Events;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;
using SharedControls.Controls;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI
{
    public partial class EditFirearmViewModel : ViewModelBase, IDialogParticipant
    {
        private readonly IDialogService _dialogService;
        private readonly ILogger _logger;
        private readonly IDocumentSession _session;
        private readonly IImageAssetStore _imageAssetStore;
        private readonly IFirearmEventWriter _firearmEventWriter;
        private readonly ICartridgeCatalogService _cartridgeCatalogService;
        private IReadOnlyList<CartridgeCatalogItem> _allCartridges = [];

        public EditFirearmViewModel(FirearmViewModel firearm,
                                    Func<IDialogParticipant, IDialogService> dialogServiceFactory,
                                    IDocumentSession session,
                                    IImageAssetStore imageAssetStore,
                                    IFirearmEventWriter firearmEventWriter,
                                    ICartridgeCatalogService cartridgeCatalogService,
                                    ILogger logger)
        {
            Item = firearm;
            IsActive = firearm.IsActive;
            _dialogService = dialogServiceFactory(this);
            _session = session;
            _imageAssetStore = imageAssetStore;
            _firearmEventWriter = firearmEventWriter;
            _cartridgeCatalogService = cartridgeCatalogService;
            _logger = logger;
            InitialLoadTask = LoadInitialDataAsync();
        }

        public FirearmViewModel Item { get; }
        public ObservableCollection<FirearmImageViewModel> Images { get; } = [];

        /// <summary>
        ///     The notes recorded about the firearm, newest first.
        /// </summary>
        public ObservableCollection<Note> Notes { get; } = [];
        public ObservableCollection<CartridgeCatalogItem> Cartridges { get; } = [];
        public IReadOnlyList<FirearmType> AvailableFirearmTypes { get; } =
            [FirearmType.Rifle, FirearmType.Pistol, FirearmType.Shotgun];
        public Task InitialLoadTask { get; }
        public bool IsNewFirearm => Item.Id == Guid.Empty;
        public bool IsExistingFirearm => !IsNewFirearm;

        [ObservableProperty]
        public partial CartridgeCatalogItem? SelectedCartridge { get; set; }

        [ObservableProperty]
        public partial FirearmType? SelectedType { get; set; }

        public bool IsRifleSelected
        {
            get => SelectedType == FirearmType.Rifle;
            set
            {
                if (value)
                {
                    SelectedType = FirearmType.Rifle;
                }
            }
        }

        public bool IsPistolSelected
        {
            get => SelectedType == FirearmType.Pistol;
            set
            {
                if (value)
                {
                    SelectedType = FirearmType.Pistol;
                }
            }
        }

        public bool IsShotgunSelected
        {
            get => SelectedType == FirearmType.Shotgun;
            set
            {
                if (value)
                {
                    SelectedType = FirearmType.Shotgun;
                }
            }
        }

        /// <summary>
        ///     Whether the firearm should be active. Nothing is recorded until the user saves.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsStatusChanged))]
        public partial bool IsActive { get; set; }

        public bool IsStatusChanged => IsExistingFirearm && IsActive != Item.IsActive;

        /// <summary>
        ///     Why the status changed; only used when it did.
        /// </summary>
        [ObservableProperty]
        public partial string? StatusNote { get; set; }

        [ObservableProperty]
        public partial string ModificationDescription { get; set; } = string.Empty;

        partial void OnSelectedTypeChanged(FirearmType? value)
        {
            OnPropertyChanged(nameof(IsRifleSelected));
            OnPropertyChanged(nameof(IsPistolSelected));
            OnPropertyChanged(nameof(IsShotgunSelected));
            UpdateAvailableCartridges();
        }

        [RelayCommand]
        void Cancel() => _dialogService.ReturnResultFromOverlayDialog(null);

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
                    Result<FirearmImageAddedToFirearm> result = await _firearmEventWriter.AddImageAsync(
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

                    FirearmImageAddedToFirearm imageEvent = result.Value;
                    Images.Add(new FirearmImageViewModel(imageEvent.ImageId,
                                                         imageEvent.OriginalFileName,
                                                         imageEvent.MediaType,
                                                         imageEvent.ByteLength,
                                                         bitmap.CreateScaledBitmap(new PixelSize(120, 90))));
                    Item.Modified = imageEvent.OccurredUtc;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    _logger.Error(exception, "Could not add image {FileName} to firearm {FirearmId}.",
                                  file.Name, Item.Id);
                    await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                        "Error",
                        $"Could not add image '{file.Name}': {exception.Message}",
                        DialogCommands.Ok);
                }
            }
        }

        [RelayCommand]
        async Task SaveAsync(CancellationToken cancellationToken = default)
        {
            string description = ModificationDescription.Trim();
            string firearmName = Item.Name.Trim();
            if (string.IsNullOrWhiteSpace(firearmName))
            {
                await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                    "Validation Error",
                    "A firearm name is required.",
                    DialogCommands.Ok);
                return;
            }

            if (SelectedCartridge is null)
            {
                await ShowValidationErrorAsync("Select a cartridge before saving.");
                return;
            }

            if (SelectedType is not FirearmType type || type == FirearmType.Unknown)
            {
                await ShowValidationErrorAsync("Select a firearm type before saving.");
                return;
            }

            try
            {
                DateTimeOffset occurredUtc = DateTimeOffset.UtcNow;
                DateTimeOffset modifiedUtc = occurredUtc;
                if (IsNewFirearm)
                {
                    Result<Guid> createResult = await _firearmEventWriter.CreateAsync(
                        firearmName,
                        SelectedCartridge.Id,
                        type,
                        cancellationToken);
                    if (createResult.IsFailed)
                    {
                        await ShowValidationErrorAsync(string.Join(Environment.NewLine,
                            createResult.Errors.Select(error => error.Message)));
                        return;
                    }

                    Item.SetId(createResult.Value);
                    Item.Name = firearmName;
                    Item.Created = occurredUtc;
                }
                else
                {
                    Result<DateTimeOffset> updateResult = await _firearmEventWriter.UpdateDetailsAsync(
                        Item.Id,
                        SelectedCartridge.Id,
                        type,
                        description,
                        cancellationToken);
                    if (updateResult.IsFailed)
                    {
                        await ShowValidationErrorAsync(string.Join(Environment.NewLine,
                            updateResult.Errors.Select(error => error.Message)));
                        return;
                    }

                    modifiedUtc = updateResult.Value;
                    if (IsStatusChanged)
                    {
                        Result<FirearmStatusChange> statusResult = IsActive
                            ? await _firearmEventWriter.ActivateAsync(Item.Name, StatusNote, cancellationToken)
                            : await _firearmEventWriter.DeactivateAsync(Item.Name, StatusNote, cancellationToken);
                        if (statusResult.IsFailed)
                        {
                            // The details are saved. Saving again only retries the status.
                            await ShowValidationErrorAsync(string.Join(Environment.NewLine,
                                statusResult.Errors.Select(error => error.Message)));
                            return;
                        }

                        modifiedUtc = statusResult.Value.ModifiedUtc;
                        Item.Status = IsActive ? FirearmStatus.Active : FirearmStatus.Inactive;
                    }
                }

                Item.CartridgeId = SelectedCartridge.Id;
                Item.CartridgeName = SelectedCartridge.Name;
                Item.Type = type;
                Item.Modified = modifiedUtc;
                _dialogService.ReturnResultFromOverlayDialog(Item);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Could not save changes to firearm {FirearmId}.", Item.Id);
                await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                    "Error",
                    $"An error occurred while saving the firearm: {exception.Message}",
                    DialogCommands.Ok);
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

        async Task LoadInitialDataAsync()
        {
            try
            {
                Result<IReadOnlyList<CartridgeCatalogItem>> result = await _cartridgeCatalogService.GetAllAsync(
                    includeRetired: true,
                    cancellationToken: CancellationToken.None);
                if (result.IsFailed)
                {
                    _logger.Error("Could not load cartridges for firearm editor: {Errors}",
                        string.Join("; ", result.Errors.Select(error => error.Message)));
                    return;
                }

                _allCartridges = result.Value.Where(cartridge =>
                    cartridge.IsActive || cartridge.Id == Item.CartridgeId).ToArray();
                SelectedType = Item.Type == FirearmType.Unknown ? null : Item.Type;
                UpdateAvailableCartridges();
                SelectedCartridge = Cartridges.SingleOrDefault(cartridge => cartridge.Id == Item.CartridgeId);
                if (IsExistingFirearm)
                {
                    await LoadNotesAndImagesAsync();
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Could not load data for firearm editor.");
            }
        }

        void UpdateAvailableCartridges()
        {
            CartridgeUseType? useType = SelectedType switch
            {
                FirearmType.Rifle => CartridgeUseType.Rifle,
                FirearmType.Pistol => CartridgeUseType.Handgun,
                FirearmType.Shotgun => CartridgeUseType.Shotgun,
                _ => null
            };
            IEnumerable<CartridgeCatalogItem> availableCartridges = useType is { } selectedUseType
                ? _allCartridges.Where(cartridge => cartridge.UseTags.Contains(selectedUseType))
                : _allCartridges;

            Cartridges.Clear();
            foreach (CartridgeCatalogItem cartridge in availableCartridges)
            {
                Cartridges.Add(cartridge);
            }

            if (SelectedCartridge is not null &&
                !Cartridges.Any(cartridge => cartridge.Id == SelectedCartridge.Id))
            {
                SelectedCartridge = null;
            }
        }

        Task ShowValidationErrorAsync(string message) =>
            _dialogService.ShowOverlayDialogAsync<DialogResult>("Validation Error", message, DialogCommands.Ok);

        async Task LoadNotesAndImagesAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                IReadOnlyList<Firearm> firearms = await _session.Query<Firearm>()
                    .Where(firearm => firearm.Id == Item.Id)
                    .ToListAsync(cancellationToken);
                Firearm? firearm = firearms.SingleOrDefault();
                if (firearm is null)
                {
                    return;
                }

                foreach (Note note in firearm.Notes.OrderByDescending(note => note.CreatedUtc))
                {
                    Notes.Add(note);
                }

                foreach (FirearmImage image in firearm.Images)
                {
                    Result<byte[]> imageBytesResult = await _imageAssetStore.GetAsync(image.ImageId,
                        cancellationToken);
                    if (imageBytesResult.IsFailed)
                    {
                        _logger.Error("Could not load firearm image {ImageId}: {Errors}", image.ImageId,
                                      imageBytesResult.Errors);
                        continue;
                    }

                    try
                    {
                        using MemoryStream imageStream = new(imageBytesResult.Value);
                        using Bitmap bitmap = new(imageStream);
                        Images.Add(new FirearmImageViewModel(image.ImageId,
                                                             image.OriginalFileName,
                                                             image.MediaType,
                                                             image.ByteLength,
                                                             bitmap.CreateScaledBitmap(new PixelSize(120, 90))));
                    }
                    catch (Exception exception)
                    {
                        _logger.Error(exception, "Could not decode firearm image {ImageId}.", image.ImageId);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Could not load images for firearm {FirearmName}.", Item.Name);
            }
        }

        public async Task<Bitmap?> LoadImageForDisplayAsync(FirearmImageViewModel image,
                                                            CancellationToken cancellationToken = default)
        {
            Result<byte[]> imageBytesResult = await _imageAssetStore.GetAsync(image.ImageId, cancellationToken);
            if (imageBytesResult.IsFailed)
            {
                _logger.Error("Could not load firearm image {ImageId}: {Errors}", image.ImageId,
                              imageBytesResult.Errors);
                return null;
            }

            try
            {
                using MemoryStream imageStream = new(imageBytesResult.Value);
                return new Bitmap(imageStream);
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Could not decode firearm image {ImageId}.", image.ImageId);
                return null;
            }
        }
    }
}