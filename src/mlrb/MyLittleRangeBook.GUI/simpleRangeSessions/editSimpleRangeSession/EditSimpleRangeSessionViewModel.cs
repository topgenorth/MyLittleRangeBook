using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fisher;
using Fisher.Linq;
using FluentResults;
using MyLittleRangeBook.Firearms;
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
        [ObservableProperty] IEnumerable<string> _ammoDescription = [];
        string?                                  _firearmNameSearchText;
        [ObservableProperty] IEnumerable<string> _firearmNames = [];
        [ObservableProperty] IEnumerable<string> _rangeNames   = [];

        public EditSimpleRangeSessionViewModel(Func<IDialogParticipant, IDialogService> dialogServiceFactory,
                                               ILogger                                  logger,
                                               IDocumentSession                         session,
                                               IRangeSessionEventWriter                 rangeSessionEventWriter,
                                               SimpleRangeSessionViewModel              simpleRangeSession)
        {
            Item = simpleRangeSession;

            _dialogService         = dialogServiceFactory(this);
            _logger                = logger;
            _session               = session;
            _rangeSessionEventWriter = rangeSessionEventWriter;
            _firearmNameSearchText = simpleRangeSession.FirearmName;

            InitialLoadTask = Task.WhenAll(
                LoadFirearmNamesAsync(),
                LoadAmmoDescriptionsAsync(simpleRangeSession.FirearmName),
                LoadRangeNamesAsync());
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
                IReadOnlyList<string> firearmRecordNames = await _session.Query<Firearm>()
                                                                          .Select(f => f.Name)
                                                                          .ToListAsync();
                IReadOnlyList<string> sessionFirearmNames = await _session.Query<SimpleRangeSession>()
                                                                          .Select(s => s.FirearmName)
                                                                          .ToListAsync();

                FirearmNames = firearmRecordNames.Concat(sessionFirearmNames)
                                                 .Where(name => !string.IsNullOrWhiteSpace(name))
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

                        _dialogService.ReturnResultFromOverlayDialog(Item);
                    }
                }
                else
                {
                    _logger.Verbose("Nothing was done with the simple range session {Id}", Item.Id);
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