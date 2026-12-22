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
using MyLittleRangeBook.Firearms;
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

        public EditFirearmViewModel(FirearmViewModel firearm,
                                    Func<IDialogParticipant, IDialogService> dialogServiceFactory,
                                    IDocumentSession session,
                                    IImageAssetStore imageAssetStore,
                                    IFirearmEventWriter firearmEventWriter,
                                    ILogger logger)
        {
            Item = firearm;
            _dialogService = dialogServiceFactory(this);
            _session = session;
            _imageAssetStore = imageAssetStore;
            _firearmEventWriter = firearmEventWriter;
            _logger = logger;
            InitialLoadTask = LoadImagesAsync();
        }

        public FirearmViewModel Item { get; }
        public ObservableCollection<FirearmImageViewModel> Images { get; } = [];
        public Task InitialLoadTask { get; }

        [ObservableProperty]
        public partial string ModificationDescription { get; set; } = string.Empty;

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
            if (string.IsNullOrWhiteSpace(description))
            {
                await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                    "Validation Error",
                    "Describe the changes before saving.",
                    DialogCommands.Ok);
                return;
            }

            if (Item.Id == Guid.Empty)
            {
                await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                    "Error",
                    "The firearm could not be saved because its event stream was not found.",
                    DialogCommands.Ok);
                return;
            }

            try
            {
                Guid commandId = Guid.CreateVersion7();
                DateTimeOffset occurredUtc = DateTimeOffset.UtcNow;
                FirearmModified firearmModified = new(Item.Name,
                                                       description,
                                                       occurredUtc,
                                                       commandId,
                                                       commandId);
                _session.Events.Append(Item.Id, firearmModified);
                await _session.SaveChangesAsync(cancellationToken);

                Item.Modified = occurredUtc;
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

        async Task LoadImagesAsync(CancellationToken cancellationToken = default)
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