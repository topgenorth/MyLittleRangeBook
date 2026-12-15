using Avalonia.Controls;
using Avalonia.Input;
using MyLittleRangeBook.GUI;

namespace MyLittleRangeBook.GUI.listSimpleRangeSession
{
    // ReSharper disable once PartialTypeWithSinglePart
    public partial class ListSimpleRangeSessionView : UserControl
    {
        public ListSimpleRangeSessionView()
        {
            InitializeComponent();
        }

        void ToDoItemsListBox_OnDoubleTapped(object? sender, TappedEventArgs e)
        {
            if (DataContext is not ListSimpleRangeSessionsViewModel viewModel
                || e.Source is not Control { DataContext: SimpleRangeSessionViewModel rangeSession })
            {
                return;
            }

            if (viewModel.EditSimpleRangeSessionCommand.CanExecute(rangeSession))
            {
                viewModel.EditSimpleRangeSessionCommand.Execute(rangeSession);
            }
        }
    }
}
