using CommunityToolkit.Mvvm.ComponentModel;
using MyLittleRangeBook.Firearms;

namespace MyLittleRangeBook.GUI
{
    /// <summary>
    ///     Asks the user to confirm that a firearm's status should change, and why.
    /// </summary>
    public partial class ChangeFirearmStatusViewModel(string firearmName, FirearmStatus newStatus) : ViewModelBase
    {
        public string Message { get; } = newStatus == FirearmStatus.Active
            ? $"Mark '{firearmName}' as active? It is being used again."
            : $"Mark '{firearmName}' as inactive? Its range sessions and round count are kept, and you can mark it active again.";

        [ObservableProperty]
        public partial string? Note { get; set; }
    }
}
