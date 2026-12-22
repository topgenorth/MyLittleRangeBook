using Avalonia.Controls;
using Avalonia.Input;

namespace MyLittleRangeBook.GUI
{
    public partial class ManageFirearmsView : UserControl
    {
        public ManageFirearmsView()
        {
            InitializeComponent();
        }

        async void Firearm_OnDoubleTapped(object? sender, TappedEventArgs e)
        {
            if (e.Source is Button
                || sender is not Control { DataContext: FirearmViewModel firearm }
                || DataContext is not ManageFirearmsViewModel viewModel)
            {
                return;
            }

            e.Handled = true;
            await viewModel.EditFirearmCommand.ExecuteAsync(firearm);
        }
    }
}
