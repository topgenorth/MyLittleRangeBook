using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MyLittleRangeBook.GUI
{
    // ReSharper disable once PartialTypeWithSinglePart
    public partial class SettingsView : UserControl
    {
        public SettingsView()
        {
            InitializeComponent();
        }

        protected override void OnLoaded(RoutedEventArgs e)
        {
            base.OnLoaded(e);
            (DataContext as SettingsViewModel)?.RefreshGoogleSheetsStatusCommand.Execute(null);
        }
    }
}
