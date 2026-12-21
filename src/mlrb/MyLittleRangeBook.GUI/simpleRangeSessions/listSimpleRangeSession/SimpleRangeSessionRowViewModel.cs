using CommunityToolkit.Mvvm.ComponentModel;

namespace MyLittleRangeBook.GUI.listSimpleRangeSession
{
    public partial class SimpleRangeSessionRowViewModel : ObservableObject
    {
        [ObservableProperty]
        public partial SimpleRangeSessionViewModel? LeftSession { get; set; }

        [ObservableProperty]
        public partial SimpleRangeSessionViewModel? RightSession { get; set; }
    }
}