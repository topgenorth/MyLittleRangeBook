using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using DynamicData;
using DynamicData.Kernel;
using Fisher;
using Fisher.Linq;
using FluentResults;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.GUI.Messages;
using MyLittleRangeBook.ImageAssets;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;
using SharedControls.Controls;
using SharedControls.Helper;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI
{
    [UnconditionalSuppressMessage("Trimming", "IL2112",
                                  Justification =
                                      "We have all needed members added via DynamicallyAccessedMembers-Attribute")]
    [UnconditionalSuppressMessage("Trimming", "IL2026",
                                  Justification =
                                      "We have all needed members added via DynamicallyAccessedMembers-Attribute")]
    public partial class ManageFirearmsViewModel : ViewModelBase, IDialogParticipant,
                                                   IRecipient<UpdateDataMessage<SimpleRangeSession>>
    {
        readonly IDialogService                           _dialogService;
        readonly Func<IDialogParticipant, IDialogService> _dialogServiceFactory;
        readonly IDocumentSession                         _session;
        readonly IFirearmRoundCountService                _firearmRoundCountService;
        readonly ICartridgeCatalogService                 _cartridgeCatalogService;
        readonly IImageAssetStore                         _imageAssetStore;
        readonly IFirearmEventWriter                      _firearmEventWriter;
        readonly SourceCache<FirearmViewModel, string>     _firearmViewModelCache = new(x => Firearm.NormalizeName(x.Name));
        readonly ReadOnlyObservableCollection<FirearmViewModel> _firearmViewModels = null!;

        readonly ILogger _logger;

        public ManageFirearmsViewModel(Func<IDialogParticipant, IDialogService> dialogServiceFactory,
                                       ILogger                                  logger,
                                       IDocumentSession                         session,
                                       IFirearmRoundCountService                firearmRoundCountService,
                                       ICartridgeCatalogService                 cartridgeCatalogService,
                                       IImageAssetStore                         imageAssetStore,
                                       IFirearmEventWriter                      firearmEventWriter)
        {
            _dialogServiceFactory          = dialogServiceFactory;
            _dialogService                 = dialogServiceFactory(this);
            _logger                        = logger;
            _session                       = session;
            _firearmRoundCountService      = firearmRoundCountService;
            _cartridgeCatalogService       = cartridgeCatalogService;
            _imageAssetStore               = imageAssetStore;
            _firearmEventWriter            = firearmEventWriter;

            WeakReferenceMessenger.Default.Register<UpdateDataMessage<SimpleRangeSession>>(this);

            SynchronizationContext syncContext = SynchronizationContext.Current ??
                                                 throw new InvalidOperationException(
                                                  "No SynchronizationContext provided.");

            IObservable<Func<FirearmViewModel, bool>> statusFilter =
                this.ObserveValue(nameof(ShowInactive), () => ShowInactive)
                    .StartWith(ShowInactive)
                    .DistinctUntilChanged()
                    .Select(showInactive =>
                                (Func<FirearmViewModel, bool>)(firearm => IsVisible(firearm, showInactive)));

            _firearmViewModelCache.Connect()
                                  .AutoRefresh(firearm => firearm.Status)
                                  .Filter(statusFilter)
                                  .ObserveOn(syncContext)
                                  .SortBy(x => Firearm.NormalizeName(x.Name), resetThreshold: 500)
                                  .Bind(out _firearmViewModels)
                                  .Subscribe();

            InitialLoadTask = LoadDataAsync();
        }

        public Task InitialLoadTask { get; }

        public ReadOnlyObservableCollection<FirearmViewModel> FirearmViewModels => _firearmViewModels;

        /// <summary>
        ///     The string used to filter the list of firearms.
        /// </summary>
        [ObservableProperty]
        public partial string? FilterString { get; set; }

        /// <summary>
        ///     Whether inactive firearms are listed too.
        /// </summary>
        [ObservableProperty]
        public partial bool ShowInactive { get; set; }

        [ObservableProperty]
        public partial FirearmsSortExpression SortExpression1 { get; set; } =
            FirearmsSortExpression.SortByName;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(ManageFirearmsViewModel.ChangeFirearmStatusCommand), nameof(ManageFirearmsViewModel.EditFirearmCommand))]
        public partial FirearmViewModel? SelectedFirearm { get; set; }

        public void Receive(UpdateDataMessage<SimpleRangeSession> message) => _ = RefreshAsync();

        [RelayCommand]
        async Task LoadDataAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                IReadOnlyList<Firearm> firearms = await _session.Query<Firearm>()
                                                               .ToListAsync(cancellationToken);
                Result<IReadOnlyList<FirearmRoundCount>> roundCountsResult =
                    await _firearmRoundCountService.GetRoundCountsAsync(cancellationToken);
                if (roundCountsResult.IsFailed)
                {
                    _logger.Error("Failed to load firearm round counts: {Errors}",
                                  string.Join("; ", roundCountsResult.Errors.Select(error => error.Message)));
                    return;
                }

                Dictionary<string, int> roundCounts = roundCountsResult.Value
                    .GroupBy(roundCount => Firearm.NormalizeName(roundCount.Name))
                    .ToDictionary(group => group.Key, group => group.Sum(roundCount => roundCount.RoundCount));

                Result<IReadOnlyList<CartridgeCatalogItem>> cartridgesResult =
                    await _cartridgeCatalogService.GetAllAsync(cancellationToken: cancellationToken);
                Dictionary<MlrbId, string> cartridgeNames = [];
                if (cartridgesResult.IsSuccess)
                {
                    cartridgeNames = cartridgesResult.Value
                        .Where(cartridge => cartridge.IsActive)
                        .ToDictionary(cartridge => cartridge.Id, cartridge => cartridge.Name);
                }
                else
                {
                    _logger.Error("Failed to load cartridges for firearms: {Errors}",
                                  string.Join("; ", cartridgesResult.Errors.Select(error => error.Message)));
                }

                _firearmViewModelCache.Clear();
                _firearmViewModelCache.AddOrUpdate(firearms.Select(firearm =>
                    new FirearmViewModel(firearm,
                        roundCounts.GetValueOrDefault(Firearm.NormalizeName(firearm.Name)),
                        cartridgeNames.GetValueOrDefault(firearm.CartridgeId, "Not assigned"))));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to load firearms.");
            }
        }

        [RelayCommand]
        Task AddNewFirearmAsync(CancellationToken cancellationToken = default) =>
            EditFirearmAsync(new FirearmViewModel(), cancellationToken);

        [RelayCommand(CanExecute = nameof(HasFirearm))]
        async Task AddRangeSessionForFirearmAsync(FirearmViewModel? firearm)
        {
            //     if (firearm is null)
            //     {
            //         return;
            //     }
            //
            //     SimpleRangeSession rangeSession = new()
            //                                   {
            //                                       FirearmName = firearm.Name,
            //                                       Created     = DateTimeOffset.UtcNow,
            //                                       Modified    = DateTimeOffset.UtcNow,
            //                                       EventDate   = DateTime.UtcNow,
            //                                   };
            //
            //     EditSimpleRangeSessionViewModel vm = new(new SimpleRangeSessionViewModel(rangeSession),
            //                                            _logger,
            //                                            _dialogServiceFactory,
            //                                            _sqliteHelper,
            //                                            _simpleRangeSessionService,
            //                                            _firearmsDbService);
            //
            //     await this.ShowOverlayDialogAsync<SimpleRangeSessionViewModel>(
            //                                                                  "Add Range Session",
            //                                                                  vm);
        }

        bool HasFirearm(FirearmViewModel? firearm) => firearm != null;

        [RelayCommand(CanExecute = nameof(HasFirearm))]
        async Task ChangeFirearmStatusAsync(FirearmViewModel? firearm, CancellationToken cancellationToken = default)
        {
            if (firearm is null)
            {
                return;
            }

            FirearmStatus newStatus = firearm.IsActive ? FirearmStatus.Inactive : FirearmStatus.Active;
            string dialogTitle = firearm.ChangeStatusText;
            ChangeFirearmStatusViewModel content = new(firearm.Name, newStatus);
            DialogResult answer = await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                dialogTitle,
                content,
                DialogCommands.Cancel,
                new DialogCommand { Caption = dialogTitle, IsDefault = true, DialogResult = DialogResult.Ok });
            if (answer != DialogResult.Ok)
            {
                return;
            }

            Result<FirearmStatusChange> result = newStatus == FirearmStatus.Active
                ? await _firearmEventWriter.ActivateAsync(firearm.Name, content.Note, cancellationToken)
                : await _firearmEventWriter.DeactivateAsync(firearm.Name, content.Note, cancellationToken);
            if (result.IsFailed)
            {
                await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                    "Error",
                    string.Join(Environment.NewLine, result.Errors.Select(error => error.Message)),
                    DialogCommands.Ok);
                return;
            }

            firearm.Modified = result.Value.ModifiedUtc;
            firearm.Status   = newStatus;
            if (!IsVisible(firearm, ShowInactive))
            {
                SelectedFirearm = null;
            }
        }

        [RelayCommand(CanExecute = nameof(HasFirearm))]
        async Task EditFirearmAsync(FirearmViewModel? firearm, CancellationToken cancellationToken = default)
        {
            if (firearm is null)
            {
                return;
            }

            EditFirearmViewModel viewModel = new(firearm,
                                                  _dialogServiceFactory,
                                                  _session,
                                                  _imageAssetStore,
                                                  _firearmEventWriter,
                                                  _cartridgeCatalogService,
                                                  _logger);
            await viewModel.InitialLoadTask.WaitAsync(cancellationToken);
            string dialogTitle = firearm.Id == Guid.Empty ? "Add Firearm" : "Edit Firearm";
            FirearmViewModel? result = await this.ShowOverlayDialogAsync<FirearmViewModel>(dialogTitle, viewModel);
            if (result is not null)
            {
                _firearmViewModelCache.AddOrUpdate(result);
                SelectedFirearm = IsVisible(result, ShowInactive) ? result : null;
            }
        }

        [RelayCommand]
        async Task RecalculateRoundCountsAsync()
        {
            const string dialogTitle = "Recalculate All Round Counts";
            string message;
            try
            {
                Result<IReadOnlyList<FirearmRoundCountCorrection>> result =
                    await _dialogService.RunWithBusyDialogAsync(
                        dialogTitle,
                        "Recalculating the round counts of all firearms…",
                        () => _firearmRoundCountService.RecalculateRoundCountsAsync());
                if (result.IsSuccess)
                {
                    await RefreshAsync();
                    message = DescribeCorrections(result.Value);
                }
                else
                {
                    message = FailureMessage(string.Join("; ", result.Errors.Select(error => error.Message)));
                }
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to recalculate the round counts.");
                message = FailureMessage(exception.Message);
            }

            await _dialogService.ShowOverlayDialogAsync<DialogResult>(dialogTitle, message, DialogCommands.Ok);

            static string FailureMessage(string reason) =>
                $"The round counts could not be recalculated, and were not changed. {reason}";
        }

        static string DescribeCorrections(IReadOnlyList<FirearmRoundCountCorrection> corrections)
        {
            // Keeps the dialog's OK button on the screen.
            const int maximumListed = 10;
            if (corrections.Count == 0)
            {
                return "All round counts are already correct.";
            }

            List<string> lines = ["Corrected round counts:"];
            lines.AddRange(corrections.Take(maximumListed)
                                      .Select(c => $"{c.FirearmName}: {c.PreviousRoundCount} → {c.RoundCount}"));
            if (corrections.Count > maximumListed)
            {
                lines.Add($"…and {corrections.Count - maximumListed} more.");
            }

            return string.Join('\n', lines);
        }

        [RelayCommand]
        async Task RefreshAsync()
        {
            string? prevName = SelectedFirearm?.Name;
            await LoadDataAsync();
            Optional<FirearmViewModel> prevFirearm = prevName is null
                ? default
                : _firearmViewModelCache.Lookup(Firearm.NormalizeName(prevName));

            Dispatcher.UIThread.Post(() =>
                                         SelectedFirearm =
                                             prevFirearm.HasValue && IsVisible(prevFirearm.Value, ShowInactive)
                                                 ? prevFirearm.Value
                                                 : null);
        }

        static bool IsVisible(FirearmViewModel firearm, bool showInactive) => showInactive || firearm.IsActive;

        /// <summary>
        ///     Creates a filter function for text-based filtering of SimpleRangeSessions.
        ///     Searches in both title and description fields using case-insensitive comparison.
        /// </summary>
        /// <param name="filterText">The text to search for (null/empty shows all items)</param>
        /// <returns>Filter function for use with DynamicData</returns>
        static Func<FirearmViewModel, bool> FilterByNameObservable(string? filterText) =>
            item =>
            {
                // No filter text means this item should be visible
                if (string.IsNullOrWhiteSpace(filterText))
                {
                    return true;
                }

                // Search filter text in title and description (case-insensitive)
                return item.Name?.Contains(filterText, StringComparison.OrdinalIgnoreCase) ?? false;
            };
    }
}