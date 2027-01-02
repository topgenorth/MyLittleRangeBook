using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using MyLittleRangeBook.GUI.ViewModels;
using SharedControls.Controls;
using SharedControls.Services;
using ListSimpleRangeSessionsViewModel = MyLittleRangeBook.GUI.listSimpleRangeSession.ListSimpleRangeSessionsViewModel;

namespace MyLittleRangeBook.GUI
{
    /// <summary>
    ///     Main ViewModel that orchestrates the entire application's ViewModels.
    ///     Acts as the root container for all major application sections and coordinates navigation
    ///     between SimpleLogEvents and Settings. Implements IDialogParticipant to support
    ///     dialog interactions throughout the application.
    /// </summary>
    [SuppressMessage("ReSharper", "InconsistentNaming")]
    public class MainViewModel(
        ListSimpleRangeSessionsViewModel listSimpleRangeSessionsVm,
        ManageFirearmsViewModel manageFirearmsVm,
        RecipesViewModel recipesVm,
        SettingsViewModel settingsVm,
        Func<IDialogParticipant, IDialogService> dialogServiceFactory)
        : ViewModelBase, IDialogParticipant
    {
        /// <summary>
        ///     The ViewModel that manages the SimpleRangeSessions and CRUD operations.
        /// </summary>
        public ListSimpleRangeSessionsViewModel ListSimpleRangeSessionsVm { get; set; } = listSimpleRangeSessionsVm;

        public ManageFirearmsViewModel ManageFirearmsVM { get; set; } = manageFirearmsVm;

        public RecipesViewModel RecipesVM { get; } = recipesVm;

        /// <summary>
        ///     The ViewModel that manages application settings and configuration.
        /// </summary>
        public SettingsViewModel SettingsVM { get; set; } = settingsVm;

        /// <summary>
        ///     Tells the user that the last update wasn't installed.
        /// </summary>
        /// <param name="reason">Why the update failed.</param>
        public Task ShowUpdateFailureAsync(string reason) =>
            dialogServiceFactory(this).ShowOverlayDialogAsync<DialogResult>(
                "Update failed",
                "The update could not be installed, so this is still the previous version. " +
                "Close any other My Little Range Book windows, then try again." +
                Environment.NewLine + Environment.NewLine + reason,
                DialogCommands.Ok);
    }
}
