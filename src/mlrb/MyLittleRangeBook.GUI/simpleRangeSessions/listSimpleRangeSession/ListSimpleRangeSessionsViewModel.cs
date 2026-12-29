using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using DynamicData;
using DynamicData.Binding;
using DynamicData.Kernel;
using Fisher;
using Fisher.Linq;
using FluentResults;
using MyLittleRangeBook.GUI.Messages;
using MyLittleRangeBook.GUI.Helper;
using MyLittleRangeBook.ImageAssets;
using MyLittleRangeBook.RangeSessions;
using SharedControls.Controls;
using SharedControls.Helper;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI.listSimpleRangeSession
{
    /// <summary>
    ///     ViewModel for managing the display and manipulation of SimpleRangeSessions.
    ///     Handles filtering, sorting, CRUD operations, and real-time updates of SimpleRangeSessions.
    ///     Implements reactive data binding using DynamicData for efficient UI updates.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2112",
                                  Justification =
                                      "We have all needed members added via DynamicallyAccessedMembers-Attribute")]
    [UnconditionalSuppressMessage("Trimming", "IL2026",
                                  Justification =
                                      "We have all needed members added via DynamicallyAccessedMembers-Attribute")]
    public partial class ListSimpleRangeSessionsViewModel : ViewModelBase,
                                                            IDialogParticipant,
                                                            IRecipient<UpdateDataMessage<SimpleRangeSession>>
    {
        readonly IDialogService                           _dialogService;
        readonly Func<IDialogParticipant, IDialogService> _dialogServiceFactory;
        readonly ILogger                                  _logger;
        readonly IDocumentSession                         _session;
        readonly IRangeSessionEventWriter                 _rangeSessionEventWriter;
        readonly IImageAssetStore                         _imageAssetStore;

        /// <summary>
        ///     Source cache for managing ManageSimpleRangeSessionsVM instances with reactive updates.
        ///     Uses the SimpleRangeSession ID as the key for efficient lookups and updates.
        /// </summary>
        readonly SourceCache<SimpleRangeSessionViewModel, Guid> _simpleRangeSessionSourceCache = new(x => x.Id);
        readonly ObservableCollection<SimpleRangeSessionRowViewModel> _simpleRangeSessionRows = [];

        /// <summary>
        ///     Read-only collection bound to the UI for displaying filtered and sorted SimpleRangeSessions.
        ///     Automatically updated through the reactive pipeline.
        /// </summary>
        readonly ReadOnlyObservableCollection<SimpleRangeSessionViewModel> _simpleRangeSessions;


        public ListSimpleRangeSessionsViewModel(ILogger logger,
                                                Func<IDialogParticipant,
                                                    IDialogService> dialogServiceFactory,
                                                IDocumentSession session,
                                                IRangeSessionEventWriter rangeSessionEventWriter,
                                                IImageAssetStore imageAssetStore)
        {
            _dialogServiceFactory = dialogServiceFactory;
            _dialogService        = dialogServiceFactory(this);
            _logger               = logger;
            _session              = session;
            _rangeSessionEventWriter = rangeSessionEventWriter;
            _imageAssetStore       = imageAssetStore;

            // Register for message notifications from other ViewModels
            WeakReferenceMessenger.Default.Register(this);

            // Get the current synchronization context for UI thread operations
            SynchronizationContext syncContext = SynchronizationContext.Current ??
                                                 throw new InvalidOperationException(
                                                  "No SynchronizationContext provided.");

            // Create reactive observable for text filtering with 300ms throttle to reduce frequent updates
            IObservable<Func<SimpleRangeSessionViewModel, bool>> filterByFirearmOrRangeObservable = this.ObserveValue(
                 nameof(FilterString),
                 () => FilterString)
               .Throttle(TimeSpan.FromMilliseconds(300))
               .DistinctUntilChanged()
               .Select(FilterByFirearmOrRangeObservable)
               .StartWith(FilterByFirearmOrRangeObservable(FilterString));

            // Create a reactive observable for sorting with a three-level sort priority
            IObservable<SortExpressionComparer<SimpleRangeSessionViewModel>> sortObservable = this
               .ObserveValue(nameof(SortExpression1), () => SortExpression1)
               .CombineLatest(
                              this.ObserveValue(nameof(SortExpression2), () => SortExpression2),
                              this.ObserveValue(nameof(SortExpression3), () => SortExpression3),
                              (s1,
                               s2,
                               s3) =>
                              {
                                  SortExpressionComparer<SimpleRangeSessionViewModel> comparer = s1.IsDescending
                                      ? SortExpressionComparer<SimpleRangeSessionViewModel>
                                         .Descending(s1.SortExpression)
                                      : SortExpressionComparer<SimpleRangeSessionViewModel>
                                         .Ascending(s1.SortExpression);

                                  comparer = s2.IsDescending
                                                 ? comparer.ThenByDescending(s2.SortExpression)
                                                 : comparer.ThenByAscending(s2.SortExpression);

                                  return s3.IsDescending
                                             ? comparer.ThenByDescending(s3.SortExpression)
                                             : comparer.ThenByAscending(s3.SortExpression);
                              }
                             )
               .Select(x => x);

            // Set up a reactive data pipeline: auto-refresh firearm name changes, apply filters and sorting
            _simpleRangeSessionSourceCache.Connect()
                                        .AutoRefresh(
                                                     x => x.FirearmName,
                                                     propertyChangeThrottle: TimeSpan.FromMilliseconds(500))
                                        .Filter(filterByFirearmOrRangeObservable)
                                        .ObserveOn(syncContext)
                                        .SortAndBind(out _simpleRangeSessions, sortObservable)
                                        .Subscribe();

            SimpleRangeSessionRows = new ReadOnlyObservableCollection<SimpleRangeSessionRowViewModel>(
                _simpleRangeSessionRows);
            ((INotifyCollectionChanged)_simpleRangeSessions).CollectionChanged += SimpleRangeSessionsOnCollectionChanged;

            // Load initial data from database
            InitialLoadTask = LoadSimpleRangeSessions();
        }

        public Task InitialLoadTask { get; }

        /// <summary>
        ///     Public property exposing the filtered and sorted SimpleRangeSessions collection for UI binding.
        /// </summary>
        public ReadOnlyObservableCollection<SimpleRangeSessionViewModel> SimpleRangeSessions => _simpleRangeSessions;

        public ReadOnlyObservableCollection<SimpleRangeSessionRowViewModel> SimpleRangeSessionRows { get; }

        /// <summary>
        ///     Filter text for searching SimpleRangeSessions by firearm name or ange name.
        ///     Changes trigger reactive filtering with 300ms throttle.
        /// </summary>
        [ObservableProperty]
        public partial string? FilterString { get; set; }

        /// <summary>
        ///     Primary sort expression for SimpleRangeSessions (defaults to Event Date).
        ///     Changes trigger immediate re-sorting of the displayed items.
        /// </summary>
        [ObservableProperty]
        public partial SimpleRangeSessionsSortExpression SortExpression1 { get; set; } =
            SimpleRangeSessionsSortExpression.SortBySessionDateExpression;

        /// <summary>
        ///     Secondary sort expression for SimpleRangeSessions (defaults to Firearm Name).
        ///     Changes trigger immediate re-sorting of the displayed items.
        /// </summary>
        [ObservableProperty]
        public partial SimpleRangeSessionsSortExpression SortExpression2 { get; set; } =
            SimpleRangeSessionsSortExpression.SortByFirearmNameExpression;

        /// <summary>
        ///     Tertiary sort expression for SimpleRangeSessions (defaults to Range Name).
        ///     Changes trigger immediate re-sorting of the displayed items.
        /// </summary>
        [ObservableProperty]
        public partial SimpleRangeSessionsSortExpression SortExpression3 { get; set; } =
            SimpleRangeSessionsSortExpression.SortByRangeNameExpression;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(DeleteSimpleRangeSessionCommand), nameof(EditSimpleRangeSessionCommand))]
        public partial SimpleRangeSessionViewModel? SelectedSimpleRangeSession { get; set; }

        partial void OnSelectedSimpleRangeSessionChanged(SimpleRangeSessionViewModel? oldValue,
                                                         SimpleRangeSessionViewModel? newValue)
        {
            if (oldValue is not null)
            {
                oldValue.IsSelected = false;
            }

            if (newValue is not null)
            {
                newValue.IsSelected = true;
            }
        }

        void SimpleRangeSessionsOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            int rowCount = (SimpleRangeSessions.Count + 1) / 2;
            while (_simpleRangeSessionRows.Count > rowCount)
            {
                _simpleRangeSessionRows.RemoveAt(_simpleRangeSessionRows.Count - 1);
            }

            while (_simpleRangeSessionRows.Count < rowCount)
            {
                _simpleRangeSessionRows.Add(new SimpleRangeSessionRowViewModel());
            }

            int firstChangedIndex = e.Action switch
            {
                NotifyCollectionChangedAction.Add => e.NewStartingIndex,
                NotifyCollectionChangedAction.Remove => e.OldStartingIndex,
                NotifyCollectionChangedAction.Replace => Math.Min(e.NewStartingIndex, e.OldStartingIndex),
                NotifyCollectionChangedAction.Move => Math.Min(e.NewStartingIndex, e.OldStartingIndex),
                _ => 0
            };
            int firstChangedRow = Math.Max(firstChangedIndex, 0) / 2;

            for (int rowIndex = firstChangedRow; rowIndex < _simpleRangeSessionRows.Count; rowIndex++)
            {
                int firstSessionIndex = rowIndex * 2;
                _simpleRangeSessionRows[rowIndex].LeftSession = SimpleRangeSessions[firstSessionIndex];
                _simpleRangeSessionRows[rowIndex].RightSession = firstSessionIndex + 1 < SimpleRangeSessions.Count
                    ? SimpleRangeSessions[firstSessionIndex + 1]
                    : null;
            }
        }


        public void Receive(UpdateDataMessage<SimpleRangeSession> message)
        {
            SimpleRangeSession[] updatedEvents = message.ItemsAffected;
            switch (message.Action)
            {
                case UpdateAction.Added:
                case UpdateAction.Updated:
                    _simpleRangeSessionSourceCache.AddOrUpdate(
                                                             updatedEvents
                                                                .Select(x => new SimpleRangeSessionViewModel(x)));

                    break;
                case UpdateAction.Removed:
                    _simpleRangeSessionSourceCache.Remove(
                                                        updatedEvents.Select(x => new SimpleRangeSessionViewModel(x)));

                    break;
                case UpdateAction.Reset:
                    // [TO20260310] NOP.
                    break;
                case UpdateAction.Cancelled:
                    // [TO20261001] NOP
                    break;
                default:
                    throw new ArgumentException($"Unknown Update action: {message.Action}");
            }

            _ = RefreshSimpleRangeSessionsList();
        }

        /// <summary>
        ///     Loads SimpleRangeSessions from the database and populates the source cache.
        ///     Creates ManageSimpleRangeSessionsVM wrappers for each database item.
        /// </summary>
        async Task LoadSimpleRangeSessions(CancellationToken cancellationToken = default)
        {
            _simpleRangeSessionSourceCache.Clear();

            IReadOnlyList<SimpleRangeSession> rangeSessions = await _session.Query<SimpleRangeSession>()
                                                                           .Where(x => x.IsActive)
                                                                           .OrderByDescending(x => x.EventDate)
                                                                           .ToListAsync(cancellationToken);

            _simpleRangeSessionSourceCache.AddOrUpdate(
                                                        rangeSessions.Select(x =>
                                                            new SimpleRangeSessionViewModel(x)));
        }

        [RelayCommand]
        async Task AddNewSimpleRangeSessionAsync() => await EditSimpleRangeSessionAsync(new SimpleRangeSessionViewModel());

        bool CanEditOrDeleteSimpleRangeSession(SimpleRangeSessionViewModel? simpleRangeSession) =>
            simpleRangeSession is not null;


        [RelayCommand(CanExecute = nameof(CanEditOrDeleteSimpleRangeSession))]
        async Task DeleteSimpleRangeSessionAsync(SimpleRangeSessionViewModel? simpleRangeSession,
                                               CancellationToken            cancellationToken = default)
        {
            if (simpleRangeSession is null)
            {
                return;
            }

            DialogResult result = await this.ShowOverlayDialogAsync<DialogResult>("Delete the Range Session",
                                      "Are you sure you want to delete this range session?",
                                      DialogCommands.YesNo);


            if (result == DialogResult.Yes)
            {
                Result deleteResult = await _rangeSessionEventWriter.DeleteAsync(
                    simpleRangeSession.Id,
                    cancellationToken);
                if (deleteResult.IsFailed)
                {
                    string errorMessage = string.Join(
                        Environment.NewLine,
                        deleteResult.Errors.Select(error => error.Message));
                    _logger.Error("Could not delete range session {RangeSessionId}: {Errors}",
                                  simpleRangeSession.Id,
                                  errorMessage);
                    await this.ShowOverlayDialogAsync<DialogResult>(
                        "Error",
                        errorMessage,
                        DialogCommands.Ok);
                    return;
                }

                _simpleRangeSessionSourceCache.Remove(simpleRangeSession);
                if (SelectedSimpleRangeSession?.Id == simpleRangeSession.Id)
                {
                    SelectedSimpleRangeSession = null;
                }
            }
        }

        [RelayCommand(CanExecute = nameof(CanEditOrDeleteSimpleRangeSession))]
        async Task EditSimpleRangeSessionAsync(SimpleRangeSessionViewModel? simpleRangeSession)
        {
            if (simpleRangeSession is null)
            {
                return;
            }

            EditSimpleRangeSessionViewModel vm = new(
                _dialogServiceFactory,
                _logger,
                _session,
                _rangeSessionEventWriter,
                _imageAssetStore,
                simpleRangeSession);

            SimpleRangeSessionViewModel? result = await this.ShowOverlayDialogAsync<SimpleRangeSessionViewModel>(
                                                   simpleRangeSession.IsNew
                                                       ? "Add Range Session"
                                                       : "Edit the Range Session",
                                                   vm);

            if (result != null)
            {
                // Update the item in the cache
                _simpleRangeSessionSourceCache.AddOrUpdate(result);
            }
        }

        [RelayCommand]
        async Task ExportRangeSessionsToCsvAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var topLevel = DialogManager.GetTopLevelForContext(this)
                               ?? throw new InvalidOperationException(
                                   "No TopLevel was resolved for the range sessions view.");
                IStorageFile? file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Export range sessions to CSV",
                    DefaultExtension = "csv",
                    FileTypeChoices = [FileHelper.CsvFileType],
                    ShowOverwritePrompt = true,
                    SuggestedFileName = "range-sessions.csv"
                });
                if (file is null)
                {
                    return;
                }

                await using Stream outputStream = await file.OpenWriteAsync();
                int exportedCount = await SimpleRangeSessionCsvExporter.ExportAsync(_session,
                                                                                     outputStream,
                                                                                     cancellationToken);
                await this.ShowOverlayDialogAsync<DialogResult>(
                    "Export complete",
                    $"Exported {exportedCount} range sessions to '{file.Name}'.",
                    DialogCommands.Ok);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "An error occurred while exporting range sessions to CSV.");
                await this.ShowOverlayDialogAsync<DialogResult>(
                    "Export failed",
                    $"An error occurred while exporting range sessions: {ex.Message}",
                    DialogCommands.Ok);
            }
        }

        [RelayCommand]
        async Task RefreshSimpleRangeSessionsList()
        {
            Guid? previousSelectedId = SelectedSimpleRangeSession?.Id;
            _simpleRangeSessionSourceCache.Clear();
            await LoadSimpleRangeSessions();

            Optional<SimpleRangeSessionViewModel> previousEvent = previousSelectedId.HasValue
                ? _simpleRangeSessionSourceCache.Lookup(previousSelectedId.Value)
                : Optional<SimpleRangeSessionViewModel>.None;

            Dispatcher.UIThread.Post(() =>
                                         SelectedSimpleRangeSession =
                                             previousEvent.HasValue ? previousEvent.Value : null);
        }

        /// <summary>
        ///     Creates a filter function for text-based filtering of SimpleRangeSessions.
        ///     Searches in both title and description fields using case-insensitive comparison.
        /// </summary>
        /// <param name="filterText">The text to search for (null/empty shows all items)</param>
        /// <returns>Filter function for use with DynamicData</returns>
        static Func<SimpleRangeSessionViewModel, bool> FilterByFirearmOrRangeObservable(string? filterText) =>
            item =>
            {
                // No filter text means this item should be visible
                if (string.IsNullOrWhiteSpace(filterText))
                {
                    return true;
                }

                // Search filter text in title and description (case-insensitive)
                string firearmName = item.FirearmName ?? string.Empty;
                string rangeName   = item.RangeName   ?? string.Empty;
                return firearmName.Contains(filterText, StringComparison.OrdinalIgnoreCase)
                       || rangeName.Contains(filterText, StringComparison.OrdinalIgnoreCase);
            };
    }
}