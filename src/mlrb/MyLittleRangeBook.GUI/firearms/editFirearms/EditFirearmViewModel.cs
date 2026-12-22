using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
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

        public EditFirearmViewModel(FirearmViewModel firearm,
                                    Func<IDialogParticipant, IDialogService> dialogServiceFactory,
                                    IDocumentSession session,
                                    IImageAssetStore imageAssetStore,
                                    ILogger logger)
        {
            Item = firearm;
            _dialogService = dialogServiceFactory(this);
            _session = session;
            _imageAssetStore = imageAssetStore;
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

        async Task LoadImagesAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                IReadOnlyList<SimpleRangeSession> sessions = await _session.Query<SimpleRangeSession>()
                    .ToListAsync(cancellationToken);
                string firearmNameKey = Firearm.NormalizeName(Item.Name);
                IEnumerable<SimpleRangeSessionImage> images = sessions
                    .Where(session => Firearm.NormalizeName(session.FirearmName) == firearmNameKey)
                    .SelectMany(session => session.Images)
                    .DistinctBy(image => image.ImageId);

                foreach (SimpleRangeSessionImage image in images)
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